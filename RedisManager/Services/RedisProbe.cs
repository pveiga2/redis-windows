using System.Globalization;

namespace RedisManager.Services;

/// <summary>
/// Asks a running Redis a few things: does it answer (PING, after AUTH if
/// redis.conf has a password), which databases hold data, how many keys it
/// has, and to save now. Nothing here throws for a Redis that doesn't answer.
/// </summary>
internal static class RedisProbe
{
    public static Health Check(string host, int port, string? password, TimeSpan timeout)
    {
        try
        {
            using var client = RedisClient.Connect(host, port, timeout);
            return client == null ? Health.NotResponding : Check(client, password);
        }
        catch (Exception)
        {
            return Health.NotResponding;
        }
    }

    /// <summary>PING (after AUTH) on an open connection.</summary>
    public static Health Check(RedisClient client, string? password)
    {
        try
        {
            if (!string.IsNullOrEmpty(password))
            {
                var auth = client.Execute("AUTH", password!);
                if (IsPasswordError(auth))
                    return Health.NeedsPassword;
            }
            var reply = client.Execute("PING");
            // Any other reply (+PONG, or an error such as a renamed PING)
            // means Redis is up and serving.
            return IsPasswordError(reply) ? Health.NeedsPassword : Health.Responding;
        }
        catch (Exception)
        {
            return Health.NotResponding;
        }
    }

    private static bool IsPasswordError(RedisReply reply) =>
        reply.IsError && reply.Text != null &&
        (reply.Text.StartsWith("NOAUTH", StringComparison.Ordinal) || reply.Text.StartsWith("WRONGPASS", StringComparison.Ordinal)
         || reply.Text.StartsWith("ERR invalid password", StringComparison.Ordinal));

    /// <summary>
    /// The numbers of the databases that hold keys now ("INFO keyspace"), or
    /// null when Redis doesn't answer or refuses the command.
    /// </summary>
    public static List<int>? UsedDatabases(string host, int port, string? password, TimeSpan timeout) =>
        Ask(host, port, password, timeout, UsedDatabases);

    public static List<int>? UsedDatabases(RedisClient client)
    {
        var info = client.Execute("INFO", "keyspace");
        return info.Kind == ReplyKind.Bulk ? ParseUsedDatabases(info.Text!) : null;
    }

    /// <summary>The databases in INFO keyspace lines such as "db5:keys=12,expires=3,avg_ttl=0".</summary>
    public static List<int> ParseUsedDatabases(string info)
    {
        var used = new List<int>();
        foreach (var pair in ParseInfo(info))
        {
            if (pair.Key.StartsWith("db", StringComparison.Ordinal)
                && int.TryParse(pair.Key.Substring(2), NumberStyles.None, CultureInfo.InvariantCulture, out var db))
                used.Add(db);
        }
        used.Sort();
        return used;
    }

    /// <summary>The "name:value" lines of an INFO reply; section headers and blank lines are skipped.</summary>
    public static Dictionary<string, string> ParseInfo(string info)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in info.Split('\n'))
        {
            var trimmed = line.Trim();
            var colon = trimmed.IndexOf(':');
            if (trimmed.Length == 0 || trimmed[0] == '#' || colon <= 0)
                continue;
            values[trimmed.Substring(0, colon)] = trimmed.Substring(colon + 1);
        }
        return values;
    }

    /// <summary>How many keys Redis holds in all databases ("INFO keyspace"), or null when it doesn't answer.</summary>
    public static long? KeyCount(string host, int port, string? password, TimeSpan timeout)
    {
        try
        {
            using var client = Open(host, port, password, timeout);
            var info = client?.Execute("INFO", "keyspace");
            return info?.Kind == ReplyKind.Bulk ? ParseKeyCount(info.Text!) : null;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>The sum of "keys=" in INFO keyspace lines such as "db0:keys=12,expires=3,avg_ttl=0".</summary>
    public static long ParseKeyCount(string info)
    {
        long total = 0;
        foreach (var pair in ParseInfo(info))
        {
            if (!pair.Key.StartsWith("db", StringComparison.Ordinal))
                continue;
            foreach (var part in pair.Value.Split(','))
            {
                if (part.StartsWith("keys=", StringComparison.Ordinal)
                    && long.TryParse(part.Substring(5), NumberStyles.None, CultureInfo.InvariantCulture, out var keys))
                    total += keys;
            }
        }
        return total;
    }

    /// <summary>
    /// SAVE: Redis writes dump.rdb now, in its own process (no background
    /// copy, which MSYS2's fork emulation can fail to make). Returns null when
    /// done, else why not.
    /// </summary>
    public static string? Save(string host, int port, string? password, TimeSpan timeout)
    {
        try
        {
            using var client = Open(host, port, password, TimeSpan.FromSeconds(5));
            if (client == null)
                return "Redis does not answer.";
            client.SetTimeout(timeout);
            var reply = client.Execute("SAVE");
            return reply.IsError ? reply.Text : null;
        }
        catch (Exception ex)
        {
            return ErrorText.Describe(ex);
        }
    }

    /// <summary>A connection that has logged in, or null.</summary>
    private static RedisClient? Open(string host, int port, string? password, TimeSpan timeout)
    {
        var client = RedisClient.Connect(host, port, timeout);
        if (client == null || string.IsNullOrEmpty(password))
            return client;
        try
        {
            var auth = client.Execute("AUTH", password!);
            // "ERR AUTH ... called without any password configured": fine.
            if (IsPasswordError(auth))
            {
                client.Dispose();
                return null;
            }
            return client;
        }
        catch (Exception)
        {
            client.Dispose();
            return null;
        }
    }

    private static T? Ask<T>(string host, int port, string? password, TimeSpan timeout, Func<RedisClient, T?> question) where T : class
    {
        try
        {
            using var client = Open(host, port, password, timeout);
            return client == null ? null : question(client);
        }
        catch (Exception)
        {
            return null;
        }
    }
}

using System.Globalization;

namespace RedisManager.Services;

/// <summary>
/// Asks a running Redis a few things: does it answer (PING, after AUTH if
/// redis.conf has a password), which databases hold data, and CONFIG for the
/// change log. Nothing here throws for a Redis that doesn't answer.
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

    /// <summary>
    /// A setting as Redis uses it now (CONFIG GET), or null when Redis doesn't
    /// answer or CONFIG is renamed or disabled (as in some production redis.conf files).
    /// </summary>
    public static string? ConfigGet(string host, int port, string? password, string name, TimeSpan timeout) =>
        Ask(host, port, password, timeout, client => ConfigGet(client, name));

    public static string? ConfigGet(RedisClient client, string name)
    {
        var reply = client.Execute("CONFIG", "GET", name);
        return reply.Kind == ReplyKind.Array && reply.Items.Count >= 2 ? reply.Items[1].Text : null;
    }

    /// <summary>
    /// Turns on the change log (append-only file) while Redis runs, the way
    /// Redis documents it: CONFIG SET appendonly yes makes Redis write all its
    /// data into a new log first; this waits until that is done. Only then may
    /// redis.conf say "appendonly yes": started with that and no log yet,
    /// Redis would ignore dump.rdb and start empty.
    /// </summary>
    public static void TurnOnAppendOnly(string host, int port, string? password, TimeSpan maxWait, IProgress<string> progress)
    {
        using var client = Open(host, port, password, TimeSpan.FromSeconds(5))
            ?? throw new OperationFailedException("Redis does not answer, so the change log can't be turned on without losing data.");
        TurnOnAppendOnly(client, maxWait, progress, TimeSpan.FromMilliseconds(500));
    }

    public static void TurnOnAppendOnly(RedisClient client, TimeSpan maxWait, IProgress<string> progress, TimeSpan pollInterval)
    {
        progress.Report("Turning on the change log: Redis writes all its data into it first...");
        var set = client.Execute("CONFIG", "SET", "appendonly", "yes");
        if (set.IsError)
            throw new OperationFailedException($"Redis refused to turn on the change log: {set.Text}");

        var started = DateTime.UtcNow;
        while (true)
        {
            var reply = client.Execute("INFO", "persistence");
            if (reply.Kind != ReplyKind.Bulk)
                throw new OperationFailedException($"Redis did not report its saving state: {reply}");
            var info = ParseInfo(reply.Text!);
            var busy = Value(info, "aof_rewrite_in_progress") == "1" || Value(info, "aof_rewrite_scheduled") == "1";
            if (!busy)
            {
                if (Value(info, "aof_last_bgrewrite_status") is { } status && status != "ok")
                    throw new OperationFailedException($"Redis could not write the change log (status: {status}). See the Redis log.");
                if (Value(info, "aof_enabled") != "1")
                    throw new OperationFailedException("Redis did not turn on the change log. See the Redis log.");
                return;
            }
            var elapsed = DateTime.UtcNow - started;
            if (elapsed > maxWait)
                throw new OperationFailedException($"Redis is still writing the change log after {(int)elapsed.TotalSeconds} s.");
            progress.Report($"Redis is writing all its data into the change log ({(int)elapsed.TotalSeconds} s)...");
            Thread.Sleep(pollInterval);
        }
    }

    /// <summary>Undoes <see cref="TurnOnAppendOnly(string,int,string?,TimeSpan,IProgress{string})"/>; true if Redis agreed.</summary>
    public static bool TurnOffAppendOnly(string host, int port, string? password) =>
        Ask(host, port, password, TimeSpan.FromSeconds(5), client => client.Execute("CONFIG", "SET", "appendonly", "no").IsError ? null : "ok") != null;

    private static string? Value(Dictionary<string, string> info, string name) => info.TryGetValue(name, out var value) ? value : null;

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

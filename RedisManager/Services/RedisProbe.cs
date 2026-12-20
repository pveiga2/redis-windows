using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RedisManager.Services;

/// <summary>
/// Checks that Redis answers: connects, sends PING (after AUTH if redis.conf
/// has a password) and waits briefly for any reply.
/// </summary>
internal static class RedisProbe
{
    public static Health Check(string host, int port, string? password, TimeSpan timeout)
    {
        try
        {
            var address = IPAddress.TryParse(host, out var parsed) ? parsed : null;
            using var client = address != null ? new TcpClient(address.AddressFamily) : new TcpClient();
            client.NoDelay = true;
            var connect = address != null ? client.ConnectAsync(address, port) : client.ConnectAsync(host, port);
            if (!connect.Wait(timeout) || !client.Connected)
                return Health.NotResponding;

            var stream = client.GetStream();
            stream.ReadTimeout = (int)timeout.TotalMilliseconds;
            stream.WriteTimeout = (int)timeout.TotalMilliseconds;

            var request = new StringBuilder();
            if (!string.IsNullOrEmpty(password))
                request.Append(Command("AUTH", password!));
            request.Append(Command("PING"));
            var bytes = Encoding.UTF8.GetBytes(request.ToString());
            stream.Write(bytes, 0, bytes.Length);

            var reply = ReadLine(stream);
            if (reply == null)
                return Health.NotResponding;
            if (reply.StartsWith("-NOAUTH", StringComparison.Ordinal) || reply.StartsWith("-WRONGPASS", StringComparison.Ordinal)
                || reply.StartsWith("-ERR invalid password", StringComparison.Ordinal))
                return Health.NeedsPassword;
            // Any other reply (+PONG, +OK, or an error such as a renamed PING)
            // means Redis is up and serving.
            return Health.Responding;
        }
        catch (Exception)
        {
            return Health.NotResponding;
        }
    }

    /// <summary>
    /// The numbers of the databases that hold keys now ("INFO keyspace"), or
    /// null when Redis doesn't answer or refuses the command.
    /// </summary>
    public static List<int>? UsedDatabases(string host, int port, string? password, TimeSpan timeout)
    {
        try
        {
            var address = IPAddress.TryParse(host, out var parsed) ? parsed : null;
            using var client = address != null ? new TcpClient(address.AddressFamily) : new TcpClient();
            var connect = address != null ? client.ConnectAsync(address, port) : client.ConnectAsync(host, port);
            if (!connect.Wait(timeout) || !client.Connected)
                return null;
            var stream = client.GetStream();
            stream.ReadTimeout = (int)timeout.TotalMilliseconds;
            stream.WriteTimeout = (int)timeout.TotalMilliseconds;

            var request = new StringBuilder();
            if (!string.IsNullOrEmpty(password))
                request.Append(Command("AUTH", password!));
            request.Append(Command("INFO", "keyspace"));
            var bytes = Encoding.UTF8.GetBytes(request.ToString());
            stream.Write(bytes, 0, bytes.Length);

            if (!string.IsNullOrEmpty(password))
            {
                var auth = ReadLine(stream);
                if (auth == null || auth.StartsWith("-", StringComparison.Ordinal))
                    return null;
            }
            var header = ReadLine(stream);
            if (header == null || !header.StartsWith("$", StringComparison.Ordinal) || !int.TryParse(header.Substring(1), out var length) || length < 0 || length > 1_000_000)
                return null;
            var body = new byte[length];
            for (var read = 0; read < length;)
            {
                var n = stream.Read(body, read, length - read);
                if (n <= 0)
                    return null;
                read += n;
            }
            // Lines such as "db5:keys=12,expires=3,avg_ttl=0".
            var used = new List<int>();
            foreach (var line in Encoding.UTF8.GetString(body).Split('\n'))
            {
                var trimmed = line.Trim();
                var colon = trimmed.IndexOf(':');
                if (trimmed.StartsWith("db", StringComparison.Ordinal) && colon > 2
                    && int.TryParse(trimmed.Substring(2, colon - 2), out var db))
                    used.Add(db);
            }
            used.Sort();
            return used;
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static string Command(params string[] parts)
    {
        var text = new StringBuilder($"*{parts.Length}\r\n");
        foreach (var part in parts)
            text.Append('$').Append(Encoding.UTF8.GetByteCount(part)).Append("\r\n").Append(part).Append("\r\n");
        return text.ToString();
    }

    private static string? ReadLine(Stream stream)
    {
        var line = new StringBuilder();
        while (line.Length < 512)
        {
            var b = stream.ReadByte();
            if (b < 0)
                return line.Length > 0 ? line.ToString() : null;
            if (b == '\n')
                return line.ToString().TrimEnd('\r');
            line.Append((char)b);
        }
        return line.ToString();
    }
}

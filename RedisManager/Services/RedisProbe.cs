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

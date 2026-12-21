using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RedisManager.Services;

internal enum ReplyKind { Status, Error, Integer, Bulk, Null, Array }

/// <summary>One reply from Redis (RESP2).</summary>
internal sealed class RedisReply(ReplyKind kind, string? text = null, List<RedisReply>? items = null)
{
    public ReplyKind Kind { get; } = kind;
    /// <summary>The text of a status, error, integer or bulk reply.</summary>
    public string? Text { get; } = text;
    /// <summary>The parts of an array reply.</summary>
    public List<RedisReply> Items { get; } = items ?? [];
    public bool IsError => Kind == ReplyKind.Error;
    public override string ToString() => Kind == ReplyKind.Array ? $"[{string.Join(", ", Items)}]" : Text ?? "(nil)";
}

/// <summary>
/// A small Redis client, enough to check that Redis answers and to ask it a
/// few things (INFO, CONFIG). Every read and write has a time limit; a broken
/// connection or a reply that isn't Redis's protocol throws IOException.
/// </summary>
internal sealed class RedisClient : IDisposable
{
    private const int MaxLineLength = 64 * 1024;
    private const int MaxBulkLength = 16 * 1024 * 1024;
    private const int MaxArrayLength = 100_000;

    private readonly TcpClient? _tcp;
    private readonly Stream _stream;

    /// <summary>Talks over any stream (used by the tests).</summary>
    public RedisClient(Stream stream) => _stream = stream;

    private RedisClient(TcpClient tcp, Stream stream)
    {
        _tcp = tcp;
        _stream = stream;
    }

    /// <summary>Connects; null if nothing accepts the connection in time.</summary>
    public static RedisClient? Connect(string host, int port, TimeSpan timeout)
    {
        var address = IPAddress.TryParse(host, out var parsed) ? parsed : null;
        var tcp = address != null ? new TcpClient(address.AddressFamily) : new TcpClient();
        try
        {
            tcp.NoDelay = true;
            var connect = address != null ? tcp.ConnectAsync(address, port) : tcp.ConnectAsync(host, port);
            if (!connect.Wait(timeout) || !tcp.Connected)
            {
                tcp.Dispose();
                return null;
            }
            var stream = tcp.GetStream();
            stream.ReadTimeout = (int)timeout.TotalMilliseconds;
            stream.WriteTimeout = (int)timeout.TotalMilliseconds;
            return new RedisClient(tcp, stream);
        }
        catch (Exception)
        {
            tcp.Dispose();
            return null;
        }
    }

    /// <summary>Changes the time limit of reads and writes (a SAVE of much data takes a while).</summary>
    public void SetTimeout(TimeSpan timeout)
    {
        _stream.ReadTimeout = (int)timeout.TotalMilliseconds;
        _stream.WriteTimeout = (int)timeout.TotalMilliseconds;
    }

    /// <summary>Sends one command and reads its reply.</summary>
    public RedisReply Execute(params string[] parts)
    {
        var bytes = Encode(parts);
        _stream.Write(bytes, 0, bytes.Length);
        _stream.Flush();
        return ReadReply();
    }

    /// <summary>The command in Redis's protocol: *2\r\n$4\r\nPING\r\n...</summary>
    public static byte[] Encode(params string[] parts)
    {
        var text = new StringBuilder($"*{parts.Length}\r\n");
        foreach (var part in parts)
            text.Append('$').Append(Encoding.UTF8.GetByteCount(part)).Append("\r\n").Append(part).Append("\r\n");
        return Encoding.UTF8.GetBytes(text.ToString());
    }

    public RedisReply ReadReply()
    {
        var line = ReadLine();
        if (line.Length == 0)
            throw new IOException("Empty reply line.");
        var rest = line.Substring(1);
        switch (line[0])
        {
            case '+':
                return new RedisReply(ReplyKind.Status, rest);
            case '-':
                return new RedisReply(ReplyKind.Error, rest);
            case ':':
                return new RedisReply(ReplyKind.Integer, rest);
            case '$':
            {
                var length = ParseLength(rest, MaxBulkLength);
                if (length < 0)
                    return new RedisReply(ReplyKind.Null);
                var body = ReadExactly(length + 2);
                if (body[length] != '\r' || body[length + 1] != '\n')
                    throw new IOException("Bulk reply without its line end.");
                return new RedisReply(ReplyKind.Bulk, Encoding.UTF8.GetString(body, 0, length));
            }
            case '*':
            {
                var count = ParseLength(rest, MaxArrayLength);
                if (count < 0)
                    return new RedisReply(ReplyKind.Null);
                var items = new List<RedisReply>(count);
                for (var i = 0; i < count; i++)
                    items.Add(ReadReply());
                return new RedisReply(ReplyKind.Array, null, items);
            }
            default:
                throw new IOException($"Not a Redis reply: {Shorten(line)}");
        }
    }

    private static int ParseLength(string text, int max)
    {
        if (text == "-1")
            return -1;
        if (!int.TryParse(text, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var length) || length > max)
            throw new IOException($"Bad length in a Redis reply: {Shorten(text)}");
        return length;
    }

    private string ReadLine()
    {
        var line = new StringBuilder();
        while (true)
        {
            var b = _stream.ReadByte();
            if (b < 0)
                throw new IOException("Redis closed the connection.");
            if (b == '\n')
                return line.ToString().TrimEnd('\r');
            if (line.Length >= MaxLineLength)
                throw new IOException("Reply line too long.");
            line.Append((char)b);
        }
    }

    private byte[] ReadExactly(int count)
    {
        var buffer = new byte[count];
        for (var read = 0; read < count;)
        {
            var n = _stream.Read(buffer, read, count - read);
            if (n <= 0)
                throw new IOException("Redis closed the connection.");
            read += n;
        }
        return buffer;
    }

    private static string Shorten(string text) => text.Length > 60 ? text.Substring(0, 60) + "..." : text;

    public void Dispose()
    {
        _stream.Dispose();
        _tcp?.Dispose();
    }
}

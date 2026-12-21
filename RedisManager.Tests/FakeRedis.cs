using System.Net;
using System.Net.Sockets;
using System.Text;

namespace RedisManager.Tests;

/// <summary>
/// A pretend Redis on a free loopback port: reads commands in Redis's
/// protocol and answers each with whatever <c>reply</c> returns (raw RESP).
/// </summary>
internal sealed class FakeRedis : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly Func<string[], string> _reply;
    private readonly List<string> _commands = [];

    public FakeRedis(Func<string[], string> reply)
    {
        _reply = reply;
        _listener.Start();
        Task.Run(AcceptLoop);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    /// <summary>The commands received, as "CONFIG SET appendonly yes".</summary>
    public List<string> Commands
    {
        get { lock (_commands) return [.. _commands]; }
    }

    public static string Status(string text) => $"+{text}\r\n";
    public static string Error(string text) => $"-{text}\r\n";
    public static string Bulk(string text) => $"${Encoding.UTF8.GetByteCount(text)}\r\n{text}\r\n";
    public static string Array(params string[] items) => $"*{items.Length}\r\n" + string.Concat(items.Select(Bulk));

    private async Task AcceptLoop()
    {
        while (true)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); }
            catch (Exception) { return; }
            _ = Task.Run(() => Serve(client));
        }
    }

    private void Serve(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                while (true)
                {
                    var command = ReadCommand(stream);
                    if (command == null)
                        return;
                    lock (_commands)
                        _commands.Add(string.Join(" ", command));
                    var bytes = Encoding.UTF8.GetBytes(_reply(command));
                    stream.Write(bytes, 0, bytes.Length);
                }
            }
            catch (Exception)
            {
                // Connection closed.
            }
        }
    }

    private static string[]? ReadCommand(Stream stream)
    {
        var header = ReadLine(stream);
        if (header == null || !header.StartsWith('*'))
            return null;
        var parts = new string[int.Parse(header.Substring(1))];
        for (var i = 0; i < parts.Length; i++)
        {
            var length = int.Parse(ReadLine(stream)!.Substring(1));
            var buffer = new byte[length + 2];
            for (var read = 0; read < buffer.Length;)
                read += stream.Read(buffer, read, buffer.Length - read);
            parts[i] = Encoding.UTF8.GetString(buffer, 0, length);
        }
        return parts;
    }

    private static string? ReadLine(Stream stream)
    {
        var line = new StringBuilder();
        while (true)
        {
            var b = stream.ReadByte();
            if (b < 0)
                return null;
            if (b == '\n')
                return line.ToString().TrimEnd('\r');
            line.Append((char)b);
        }
    }

    public void Dispose() => _listener.Stop();
}

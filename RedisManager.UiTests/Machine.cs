using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.ServiceProcess;
using System.Text;
using Microsoft.Win32;

namespace RedisManager.UiTests;

/// <summary>
/// The truth to compare Redis Manager's windows with: Windows' own service
/// list, the files, and a direct connection to Redis. Uses none of Redis
/// Manager's code, so a mistake there can't hide itself here.
/// </summary>
internal sealed class Machine(string package)
{
    /// <summary>Only services with this prefix are ever changed or removed.</summary>
    public const string Prefix = "UiTest-";

    private static readonly string ServicesRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Redis");

    public string Package { get; } = package;
    public static string Folder(string service) => Path.Combine(ServicesRoot, service);
    public static string ConfigFile(string service) => Path.Combine(Folder(service), "redis.conf");
    public static string DataFolder(string service) => Path.Combine(Folder(service), "data");

    #region Services

    private static RegistryKey? Key(string service) => Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{service}");

    public static bool Exists(string service) => ServiceController.GetServices().Any(s => { using (s) return s.ServiceName.Equals(service, StringComparison.OrdinalIgnoreCase); });

    public static ServiceControllerStatus Status(string service)
    {
        using var controller = new ServiceController(service);
        return controller.Status;
    }

    public static string CommandLine(string service)
    {
        using var key = Key(service);
        return key?.GetValue("ImagePath") as string ?? "";
    }

    public static string Description(string service)
    {
        using var key = Key(service);
        return key?.GetValue("Description") as string ?? "";
    }

    public static string Account(string service)
    {
        using var key = Key(service);
        return key?.GetValue("ObjectName") as string ?? "";
    }

    /// <summary>2 automatic, 3 manual, 4 disabled.</summary>
    public static int StartType(string service)
    {
        using var key = Key(service);
        return key?.GetValue("Start") as int? ?? 0;
    }

    public static bool Delayed(string service)
    {
        using var key = Key(service);
        return key?.GetValue("DelayedAutostart") as int? == 1;
    }

    public static void StartService(string service)
    {
        using var controller = new ServiceController(service);
        if (controller.Status != ServiceControllerStatus.Running)
        {
            try
            {
                if (controller.Status != ServiceControllerStatus.StartPending)
                    controller.Start();
            }
            catch (InvalidOperationException)
            {
                // Windows may be starting it already, after a crash; the wait below decides.
            }
            controller.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(60));
        }
    }

    public static void StopService(string service)
    {
        using var controller = new ServiceController(service);
        // While a service still starts, Windows refuses a stop (error 1052) or accepts it and it gets lost;
        // after a lost one, the service can't be stopped any more (error 1061).
        if (controller.Status == ServiceControllerStatus.StartPending)
        {
            Expect.Soon(() => { controller.Refresh(); return controller.Status != ServiceControllerStatus.StartPending; }, $"{service} finishes starting", 60);
        }
        if (controller.Status != ServiceControllerStatus.Stopped)
        {
            if (controller.Status != ServiceControllerStatus.StopPending)
                controller.Stop();
            controller.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(90));
        }
    }

    /// <summary>Kills the redis-server.exe that listens on this port, as a crash would.</summary>
    public static void KillRedisOn(int port)
    {
        foreach (var line in Run("netstat.exe", "-ano -p TCP").Split('\n'))
        {
            var parts = line.Split(new[] { ' ', '\r' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5 || !parts[1].EndsWith(":" + port, StringComparison.Ordinal) || !parts[2].EndsWith(":0", StringComparison.Ordinal))
                continue;
            using var process = Process.GetProcessById(int.Parse(parts[parts.Length - 1]));
            if (process.ProcessName != "redis-server")
                throw new InvalidOperationException($"{process.ProcessName} listens on port {port}, not redis-server.");
            process.Kill();
            return;
        }
        throw new InvalidOperationException($"Nothing listens on port {port}.");
    }

    /// <summary>Runs a program and returns what it wrote.</summary>
    public static string Run(string program, string arguments, bool mustWork = true)
    {
        using var process = Process.Start(new ProcessStartInfo(program, arguments)
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
        })!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd() + error.Result;
        process.WaitForExit();
        if (mustWork && process.ExitCode != 0)
            throw new InvalidOperationException($"{Path.GetFileName(program)} {arguments} failed ({process.ExitCode}): {output}");
        return output;
    }

    private string RedisServiceExe => Path.Combine(Package, "RedisService.exe");

    /// <summary>Makes sure a test service is there and running, without Redis Manager, so one failed test doesn't take the others with it.</summary>
    public void Ensure(string service, int port, bool running = true)
    {
        if (!Exists(service))
        {
            Directory.CreateDirectory(Folder(service));
            if (!File.Exists(ConfigFile(service)))
                File.Copy(Path.Combine(Package, "redis.conf"), ConfigFile(service));
            Run(RedisServiceExe, $"install --service-name {service} --display-name \"Redis Server ({service})\" --description \"Redis in-memory data store, port {port}\" -c \"{ConfigFile(service)}\" --port {port} " +
                                 $"--dir \"{DataFolder(service)}\" --log-dir \"{Path.Combine(Folder(service), "logs")}\" --start-mode auto");
        }
        if (StartType(service) == 4)
            Run("sc.exe", $"config {service} start= auto");
        if (running)
        {
            StartService(service);
            Expect.Soon(() => Redis.Of(service).Send("PING") == "PONG", $"{service} answers", 20);
        }
        else
        {
            StopService(service);
        }
    }

    public void Remove(string service)
    {
        if (!service.StartsWith(Prefix, StringComparison.Ordinal))
            throw new InvalidOperationException($"{service} is not a test service.");
        if (Exists(service))
        {
            try { StopService(service); }
            catch (Exception) { /* uninstall tries again */ }
            Run(RedisServiceExe, $"uninstall --service-name {service}", mustWork: false);
        }
    }

    /// <summary>Removes every test service and its files.</summary>
    public string CleanUp()
    {
        var left = new List<string>();
        var names = ServiceController.GetServices().Select(s => { using (s) return s.ServiceName; }).Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).ToList();
        foreach (var name in names)
        {
            Remove(name);
            // Windows removes a service once no program has it open any more.
            try { Expect.Soon(() => !Exists(name), $"{name} is gone", 10); }
            catch (CheckFailedException) { left.Add("service " + name); }
        }
        if (Directory.Exists(ServicesRoot))
        {
            foreach (var folder in Directory.GetDirectories(ServicesRoot, Prefix + "*"))
            {
                try { Directory.Delete(folder, recursive: true); }
                catch (Exception ex) { left.Add($"{folder} ({ex.Message})"); }
            }
            if (!Directory.EnumerateFileSystemEntries(ServicesRoot).Any())
                Directory.Delete(ServicesRoot);
        }
        return string.Join(", ", left);
    }

    /// <summary>The services of this PC that aren't ours and mention Redis: they must be the same before and after.</summary>
    public static string OtherRedisServices()
    {
        var text = new StringBuilder();
        foreach (var name in ServiceController.GetServices().Select(s => { using (s) return s.ServiceName; }).OrderBy(n => n))
        {
            var command = CommandLine(name);
            if (!name.StartsWith(Prefix, StringComparison.Ordinal) && (command.IndexOf("redis", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("redis", StringComparison.OrdinalIgnoreCase) >= 0))
                text.AppendLine($"{name}: {Status(name)}, start type {StartType(name)}, {Account(name)}, {command}");
        }
        return text.ToString();
    }

    #endregion

    /// <summary>The value of a redis.conf setting, the last one if it is there more than once; null if it isn't.</summary>
    public static string? Setting(string service, string name) =>
        File.ReadAllLines(ConfigFile(service)).Select(l => l.Trim()).Where(l => l.StartsWith(name + " ", StringComparison.OrdinalIgnoreCase))
            .Select(l => l.Substring(name.Length + 1).Trim().Trim('"')).LastOrDefault();
}

/// <summary>A direct connection to Redis, one per command.</summary>
internal sealed class Redis(int port, string? password)
{
    /// <summary>Port and password as the service is set up now.</summary>
    public static Redis Of(string service)
    {
        var words = Machine.CommandLine(service).Split(' ').ToList();
        var at = words.IndexOf("--port");
        var password = Machine.Setting(service, "requirepass");
        return new Redis(int.Parse(at >= 0 ? words[at + 1].Trim('"') : Machine.Setting(service, "port") ?? "6379"), string.IsNullOrEmpty(password) ? null : password);
    }

    /// <summary>The reply as text; errors start with "-".</summary>
    public string Send(params string[] command)
    {
        using var client = new TcpClient();
        if (!client.ConnectAsync(IPAddress.Loopback, port).Wait(3000))
            throw new SocketException((int)SocketError.TimedOut);
        client.ReceiveTimeout = 10000;
        using var stream = client.GetStream();
        if (password != null)
        {
            Write(stream, "AUTH", password);
            var reply = Read(stream);
            if (reply != "OK")
                return reply;
        }
        Write(stream, command);
        return Read(stream);
    }

    public string Info(string field) => Send("INFO").Split('\n').Select(l => l.Trim()).Where(l => l.StartsWith(field + ":", StringComparison.Ordinal))
        .Select(l => l.Substring(field.Length + 1)).FirstOrDefault() ?? "";

    /// <summary>Changes with every start of Redis.</summary>
    public string RunId => Info("run_id");

    /// <summary>A setting as the running Redis uses it.</summary>
    public string Config(string name) => Send("CONFIG", "GET", name).Split('\n').Last();

    private static void Write(Stream stream, params string[] command)
    {
        var text = new StringBuilder($"*{command.Length}\r\n");
        foreach (var part in command)
            text.Append($"${Encoding.UTF8.GetByteCount(part)}\r\n{part}\r\n");
        var bytes = Encoding.UTF8.GetBytes(text.ToString());
        stream.Write(bytes, 0, bytes.Length);
    }

    private static string Read(Stream stream)
    {
        var line = ReadLine(stream);
        switch (line[0])
        {
            case '$':
                var length = int.Parse(line.Substring(1));
                if (length < 0)
                    return "";
                var data = new byte[length + 2];
                for (var done = 0; done < data.Length;)
                {
                    var n = stream.Read(data, done, data.Length - done);
                    if (n == 0)
                        throw new IOException("Redis closed the connection.");
                    done += n;
                }
                return Encoding.UTF8.GetString(data, 0, length);
            case '*':
                return string.Join("\n", Enumerable.Range(0, Math.Max(0, int.Parse(line.Substring(1)))).Select(_ => Read(stream)));
            case '-':
                return line;
            default:
                return line.Substring(1);
        }
    }

    private static string ReadLine(Stream stream)
    {
        var bytes = new List<byte>();
        while (true)
        {
            var b = stream.ReadByte();
            if (b < 0)
                throw new IOException("Redis closed the connection.");
            if (b == '\n')
                break;
            if (b != '\r')
                bytes.Add((byte)b);
        }
        return bytes.Count == 0 ? throw new IOException("Redis sent an empty line.") : Encoding.UTF8.GetString(bytes.ToArray());
    }
}

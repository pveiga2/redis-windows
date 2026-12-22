using System.Diagnostics;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Xml.Linq;
using Microsoft.Win32;
using RedisService.Service;

namespace RedisManager.Services;

/// <summary>
/// Finds the Redis services on this PC and reads their settings: from the
/// service's registry key, the Service Control Manager, the wrapper's command
/// line or XML, and redis.conf. Reading never changes anything.
/// </summary>
internal static class ServiceScanner
{
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services\";

    public static List<RedisServiceInfo> Scan()
    {
        var result = new List<RedisServiceInfo>();
        ServiceController[] all = ServiceController.GetServices();
        try
        {
            using var manager = NativeMethods.OpenManager();
            foreach (var controller in all)
            {
                RedisServiceInfo? info;
                try
                {
                    info = Read(manager, controller.ServiceName, controller.DisplayName);
                }
                catch (Exception ex)
                {
                    // One unreadable service must not hide the others.
                    info = new RedisServiceInfo { Name = controller.ServiceName, DisplayName = controller.DisplayName, Kind = ServiceKind.Other, Problem = ex.Message };
                    if (!LooksLikeRedis(info.Name, info.DisplayName, ""))
                        info = null;
                }
                if (info != null)
                    result.Add(info);
            }
        }
        finally
        {
            foreach (var controller in all)
                controller.Dispose();
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase));
        return result;
    }

    /// <summary>Reads one service by name; null if it is missing or can't be read.</summary>
    public static RedisServiceInfo? TryRead(string name)
    {
        try
        {
            using var manager = NativeMethods.OpenManager();
            using var controller = new ServiceController(name);
            return Read(manager, name, controller.DisplayName);
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Reads one service, or returns null if it isn't a Redis service.</summary>
    public static RedisServiceInfo? Read(NativeMethods.SafeServiceHandle manager, string name, string displayName)
    {
        using var key = Registry.LocalMachine.OpenSubKey(ServicesKey + name);
        if (key == null)
            return null;

        // REG_EXPAND_SZ values come back with environment variables expanded.
        var imagePath = Convert.ToString(key.GetValue("ImagePath")) ?? "";
        if (!LooksLikeRedis(name, displayName, imagePath))
            return null;

        var info = new RedisServiceInfo
        {
            Name = name,
            DisplayName = displayName,
            ImagePath = imagePath,
            Account = Convert.ToString(key.GetValue("ObjectName")) is { Length: > 0 } account ? account : "LocalSystem",
        };
        var description = Convert.ToString(key.GetValue("Description")) ?? "";
        info.Description = description.StartsWith("@", StringComparison.Ordinal) ? "" : description;
        info.StartMode = ReadStartMode(key);
        info.HasServiceSid = key.GetValue("ServiceSidType") is int sidType && sidType != 0;

        ReadStatus(manager, info);
        ReadCommandLine(info);
        info.RedisVersion = ReadRedisVersion(info.ProgramFolder);
        return info;
    }

    /// <summary>
    /// The version of redis-server.exe in the service's program folder: after a
    /// partial update it can differ from the one this program came with.
    /// </summary>
    private static string? ReadRedisVersion(string? programFolder)
    {
        try
        {
            var server = programFolder == null ? null : Path.Combine(programFolder, "redis-server.exe");
            var version = File.Exists(server) ? FileVersionInfo.GetVersionInfo(server!).ProductVersion : null;
            return string.IsNullOrWhiteSpace(version) ? null : version;
        }
        catch (Exception)
        {
            return null; // only shown
        }
    }

    private static bool LooksLikeRedis(string name, string displayName, string imagePath) =>
        name.ContainsIgnoreCase("redis") || displayName.ContainsIgnoreCase("redis") || imagePath.ContainsIgnoreCase("redis");

    private static StartMode ReadStartMode(RegistryKey key)
    {
        var start = key.GetValue("Start") as int?;
        var delayed = key.GetValue("DelayedAutostart") as int? == 1;
        return start switch
        {
            2 => delayed ? StartMode.AutomaticDelayed : StartMode.Automatic,
            3 => StartMode.Manual,
            4 => StartMode.Disabled,
            _ => StartMode.Unknown
        };
    }

    /// <summary>Status, process ID and exit codes from the Service Control Manager.</summary>
    public static void ReadStatus(NativeMethods.SafeServiceHandle manager, RedisServiceInfo info)
    {
        using var service = NativeMethods.Open(manager, info.Name, NativeMethods.SERVICE_QUERY_STATUS);
        if (!NativeMethods.QueryServiceStatusEx(service, NativeMethods.SC_STATUS_PROCESS_INFO, out var status,
                Marshal.SizeOf<NativeMethods.SERVICE_STATUS_PROCESS>(), out _))
            throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), $"Cannot read the status of '{info.Name}'");

        info.Status = (ServiceControllerStatus)status.dwCurrentState;
        info.ProcessId = (int)status.dwProcessId;
        info.Win32ExitCode = (int)status.dwWin32ExitCode;
        info.ServiceSpecificExitCode = (int)status.dwServiceSpecificExitCode;
    }

    /// <summary>Works out the wrapper, redis.conf, port and folders from the command line.</summary>
    private static void ReadCommandLine(RedisServiceInfo info)
    {
        var args = NativeMethods.SplitCommandLine(info.ImagePath);
        if (args.Length == 0)
        {
            info.Kind = ServiceKind.Other;
            return;
        }

        var exe = args[0];
        info.ExePath = exe;
        var exeFolder = SafeDirectoryName(exe);
        if (File.Exists(exe))
        {
            try
            {
                var details = FileVersionInfo.GetVersionInfo(exe);
                info.ExeVersion = details.ProductVersion;
                info.ExeProduct = details.ProductName;
            }
            catch (Exception) { /* version is only shown */ }
        }

        var options = args.Skip(1).ToList();
        var exeName = Path.GetFileName(exe);
        string? workingFolder = exeFolder;

        if (exeName.Equals("RedisService.exe", StringComparison.OrdinalIgnoreCase))
        {
            info.Kind = ServiceKind.RedisService;
            info.ProgramFolder = exeFolder;
            info.ConfigFile = Option(options, "-c", "--config") ?? (exeFolder != null ? Path.Combine(exeFolder, "redis.conf") : null);
            info.LogFolder = Option(options, "--log-dir");
            info.LogName = Option(options, "--log-name") ?? "redis";
            if (int.TryParse(Option(options, "--shutdown-timeout"), out var seconds) && seconds > 0)
                info.ShutdownTimeoutSeconds = seconds;
            else
                info.ShutdownTimeoutSeconds = 60;
        }
        else if (exeName.Equals("redis-server.exe", StringComparison.OrdinalIgnoreCase))
        {
            info.Kind = ServiceKind.RedisServer;
            info.ProgramFolder = exeFolder;
            info.ConfigFile = options.FirstOrDefault(o => !o.StartsWith("-", StringComparison.Ordinal));
        }
        else if (TryReadWinSW(info, exe, out var winswArgs, out var winswWorking))
        {
            info.Kind = ServiceKind.WinSW;
            options = winswArgs;
            workingFolder = winswWorking ?? exeFolder;
            info.LogName = Path.GetFileNameWithoutExtension(exe);
            info.ConfigFile = options.FirstOrDefault(o => o.EndsWith(".conf", StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            info.Kind = ServiceKind.Other;
            info.ProgramFolder = exeFolder;
        }

        var portOverride = int.TryParse(Option(options, "--port"), out var port) ? port : (int?)null;
        var dirOverride = Option(options, "--dir");
        info.PortOnCommandLine = portOverride != null;
        info.DirOnCommandLine = dirOverride != null;
        info.LogLevelOnCommandLine = Option(options, "--loglevel");

        if (info.ConfigFile != null)
        {
            info.ConfigFile = RedisPaths.ToWindowsPath(info.ConfigFile, workingFolder ?? "") ?? info.ConfigFile;
            info.ConfigFileExists = File.Exists(info.ConfigFile);
        }

        RedisConnectionSettings? conf = null;
        if (info.ConfigFileExists)
        {
            try { conf = RedisConnectionSettings.FromConfigFile(info.ConfigFile!); }
            catch (Exception ex) { info.Problem = $"Cannot read {info.ConfigFile}: {ex.Message}"; }
        }

        if (info.Kind == ServiceKind.Other && conf == null && portOverride == null)
            return; // nothing known about where Redis listens

        info.Host = conf?.Host ?? "127.0.0.1";
        info.Port = portOverride ?? conf?.Port ?? 6379;
        info.Password = conf?.Password;

        // Redis resolves "dir" against its working directory (the program
        // folder for RedisService) and "logfile" against "dir".
        var dataFolder = dirOverride != null ? RedisPaths.ToWindowsPath(dirOverride, workingFolder ?? "")
            : conf?.Dir != null ? RedisPaths.ToWindowsPath(conf.Dir, workingFolder ?? "")
            : workingFolder;
        info.DataFolder = dataFolder;
        if (!string.IsNullOrEmpty(conf?.LogFile) && dataFolder != null)
            info.RedisLogFile = RedisPaths.ToWindowsPath(conf!.LogFile!, dataFolder);
    }

    /// <summary>
    /// A WinSW wrapper (myservice.exe with myservice.xml next to it) that starts
    /// redis-server.exe. Returns its arguments and working folder.
    /// </summary>
    private static bool TryReadWinSW(RedisServiceInfo info, string exe, out List<string> arguments, out string? workingFolder)
    {
        arguments = [];
        workingFolder = null;
        var xmlPath = Path.ChangeExtension(exe, ".xml");
        if (!File.Exists(xmlPath))
            return false;

        var baseFolder = Path.GetDirectoryName(xmlPath) ?? "";
        string Expand(string? value) =>
            Environment.ExpandEnvironmentVariables((value ?? "").Replace("%BASE%", baseFolder)).Trim();

        var root = XDocument.Load(xmlPath).Root;
        if (root == null)
            return false;
        var executable = Expand(root.Element("executable")?.Value);
        if (!executable.ContainsIgnoreCase("redis"))
            return false;

        var executablePath = Path.IsPathRooted(executable) ? executable : Path.Combine(baseFolder, executable);
        info.ProgramFolder = SafeDirectoryName(executablePath);
        arguments = NativeMethods.SplitCommandLine("x " + Expand(root.Element("arguments")?.Value)).Skip(1).ToList();
        var working = root.Element("workingdirectory")?.Value;
        workingFolder = string.IsNullOrWhiteSpace(working) ? baseFolder : Expand(working);
        var logPath = root.Element("logpath")?.Value;
        info.LogFolder = string.IsNullOrWhiteSpace(logPath) ? baseFolder : Expand(logPath);
        return true;
    }

    /// <summary>The value after the first of the given options, or null.</summary>
    private static string? Option(IList<string> options, params string[] names)
    {
        for (var i = 0; i < options.Count - 1; i++)
        {
            if (names.Any(n => options[i].Equals(n, StringComparison.OrdinalIgnoreCase)))
                return options[i + 1];
        }
        return null;
    }

    private static string? SafeDirectoryName(string path)
    {
        try { return Path.GetDirectoryName(path); }
        catch (Exception) { return null; }
    }
}

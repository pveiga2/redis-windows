using System.Net.NetworkInformation;
using System.Windows.Forms;

namespace RedisManager.Services;

/// <summary>What the Add dialog asks RedisService.exe to install.</summary>
internal sealed class InstallRequest
{
    public string ServiceName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Port { get; set; }
    /// <summary>redis.conf for this service. Created from <see cref="ConfigTemplate"/> if it doesn't exist.</summary>
    public string ConfigFile { get; set; } = "";
    public string? ConfigTemplate { get; set; }
    public string DataFolder { get; set; } = "";
    /// <summary>Wrapper and Redis output log folder, or null for none.</summary>
    public string? LogFolder { get; set; }
    public StartMode StartMode { get; set; } = StartMode.Automatic;
    /// <summary>RedisService --account value; null for the service's own virtual account.</summary>
    public string? Account { get; set; }
    /// <summary>Start the service right after installing it (always for automatic ones).</summary>
    public bool StartNow { get; set; }
}

/// <summary>
/// Adds a service with "RedisService.exe install", from the folder this
/// program runs in, so the manager and the command line install services in
/// exactly the same way (account, folder rights, recovery, Event Log source).
/// </summary>
internal static class ServiceSetup
{
    public static string ProgramFolder => Path.GetDirectoryName(Application.ExecutablePath) ?? AppDomain.CurrentDomain.BaseDirectory;

    public static string RedisServiceExe => Path.Combine(ProgramFolder, "RedisService.exe");

    public static string? DefaultConfigTemplate =>
        File.Exists(Path.Combine(ProgramFolder, "redis.conf")) ? Path.Combine(ProgramFolder, "redis.conf") : null;

    /// <summary>%ProgramData%\Redis\&lt;name&gt;: config, data and logs of one service.</summary>
    public static string DefaultServiceFolder(string serviceName) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Redis", serviceName);

    public static string StartModeArgument(StartMode mode) => mode switch
    {
        StartMode.Automatic => "auto",
        StartMode.AutomaticDelayed => "delayed-auto",
        StartMode.Manual => "manual",
        StartMode.Disabled => "disabled",
        _ => "auto"
    };

    public static List<string> Arguments(InstallRequest request)
    {
        var args = new List<string>
        {
            "install",
            "--service-name", request.ServiceName,
            "--display-name", request.DisplayName,
            "--description", $"Redis in-memory data store, port {request.Port}",
            "-c", request.ConfigFile,
            "--port", request.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--dir", request.DataFolder,
            "--start-mode", StartModeArgument(request.StartMode)
        };
        if (!string.IsNullOrWhiteSpace(request.LogFolder))
            args.AddRange(["--log-dir", request.LogFolder!]);
        if (request.Account != null)
            args.AddRange(["--account", request.Account]);
        return args;
    }

    /// <summary>The command line, for display and for copying into scripts.</summary>
    public static string CommandLine(InstallRequest request) =>
        RedisPaths.QuoteArgument(RedisServiceExe) + " " + RedisPaths.JoinArguments(Arguments(request));

    public static OperationResult Install(InstallRequest request, IProgress<string> progress)
    {
        if (!File.Exists(RedisServiceExe))
            throw new OperationFailedException($"RedisService.exe is not in {ProgramFolder}. RedisManager adds services with the RedisService.exe next to it.");

        // The config file: create it from the template unless it exists. A
        // file created here is removed again if the install fails.
        var createdConfig = false;
        if (!File.Exists(request.ConfigFile))
        {
            if (request.ConfigTemplate == null || !File.Exists(request.ConfigTemplate))
                throw new OperationFailedException($"The config file {request.ConfigFile} does not exist, and there is no redis.conf to copy it from.");
            progress.Report($"Creating {request.ConfigFile}...");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(request.ConfigFile)!);
                File.Copy(request.ConfigTemplate, request.ConfigFile, overwrite: false);
                createdConfig = true;
            }
            catch (Exception ex)
            {
                throw new OperationFailedException($"Cannot create {request.ConfigFile}: {ex.Message}");
            }
        }

        // A config file created here is removed again if no service came of it.
        void RemoveCreatedConfig()
        {
            if (createdConfig && !ServiceExists(request.ServiceName))
            {
                try { File.Delete(request.ConfigFile); }
                catch (Exception) { /* leave it; it is only a copy */ }
            }
        }

        progress.Report($"Installing {request.ServiceName} with RedisService.exe...");
        CommandResult result;
        try
        {
            result = CommandRunner.Run(RedisServiceExe, Arguments(request), TimeSpan.FromMinutes(2));
        }
        catch (Exception)
        {
            RemoveCreatedConfig();
            throw;
        }
        if (result.ExitCode != 0)
        {
            RemoveCreatedConfig();
            throw new OperationFailedException(
                result.ExitCode == -1 ? "RedisService.exe install did not finish in time." : $"RedisService.exe could not install {request.ServiceName} (exit code {result.ExitCode}).",
                result.Output);
        }

        var details = (createdConfig ? $"Created {request.ConfigFile} from {request.ConfigTemplate}.\r\n\r\n" : "") + result.Output;
        // RedisService.exe starts automatic services without waiting; wait
        // here and check that Redis answers, so a failure shows up now.
        if (request.StartNow && request.StartMode != StartMode.Disabled)
        {
            var service = ServiceScanner.TryRead(request.ServiceName)
                ?? new RedisServiceInfo { Name = request.ServiceName, Port = request.Port, LogFolder = request.LogFolder, ConfigFile = request.ConfigFile, ConfigFileExists = true, ShutdownTimeoutSeconds = 60 };
            try
            {
                var started = ServiceOperations.Start(service, progress);
                return new OperationResult($"{request.ServiceName} installed and started.", started.Warning, details);
            }
            catch (OperationFailedException ex)
            {
                return new OperationResult($"{request.ServiceName} installed.", $"It did not start: {ex.Message}", details + "\r\n\r\n" + ex.Details);
            }
        }
        return new OperationResult($"{request.ServiceName} installed.", null, details);
    }

    public static bool ServiceExists(string name)
    {
        try
        {
            return System.ServiceProcess.ServiceController.GetServices()
                .Any(s => { using (s) return s.ServiceName.Equals(name, StringComparison.OrdinalIgnoreCase); });
        }
        catch (Exception)
        {
            return false;
        }
    }

    /// <summary>Checks a new service name; returns the problem, or null if it is fine.</summary>
    public static string? ValidateServiceName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a service name.";
        if (name.Length > 80)
            return "Use at most 80 characters for the service name.";
        if (name.IndexOfAny(['/', '\\', '"', '\'']) >= 0 || name.Any(char.IsControl))
            return "The service name can't contain / \\ \" ' or control characters.";
        if (name.Trim() != name)
            return "The service name can't start or end with a space.";
        return null;
    }

    /// <summary>TCP ports something on this PC listens on right now.</summary>
    public static HashSet<int> ListeningPorts()
    {
        try
        {
            return new HashSet<int>(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port));
        }
        catch (Exception)
        {
            return [];
        }
    }
}

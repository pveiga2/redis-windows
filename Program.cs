// From redis-windows (https://github.com/redis-windows/redis-windows, Apache License 2.0); changed since, see NOTICE.
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.EventLog;
using RedisService.CommandLine;
using RedisService.Logging;
using RedisService.Native;
using RedisService.Service;

namespace RedisService;

class Program
{
    static async Task<int> Main(string[] args)
    {
        try
        {
            var result = CommandLineParser.Parse(args);

            return result switch
            {
                HelpCommand => PrintHelp(),
                VersionCommand => PrintVersion(),
                InstallCommand cmd => InstallService(cmd),
                UninstallCommand cmd => UninstallService(cmd),
                RunCommand cmd => await RunRedis(cmd),
                _ => PrintHelp()
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    #region Command handlers

    private static int PrintHelp()
    {
        CommandLineParser.PrintHelp();
        return 0;
    }

    private static int PrintVersion()
    {
        CommandLineParser.PrintVersion();
        return 0;
    }

    private static int InstallService(InstallCommand cmd)
    {
        var options = cmd.Options;

        Console.WriteLine($"Installing service '{options.ServiceName}'...");

        // Get the path of the current executable
        var exePath = Environment.ProcessPath
            ?? AppDomain.CurrentDomain.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar) + ".exe";

        // Build the service arguments
        var serviceArgs = new List<string>();

        // Add the run command (service mode)
        serviceArgs.Add("run");

        // Add the config file argument
        serviceArgs.Add($"-c {Quote(Path.GetFullPath(options.ConfigFilePath))}");

        // Add the other arguments
        if (options.Port.HasValue)
            serviceArgs.Add($"--port {options.Port.Value}");

        // Store absolute paths: a service's working directory is System32.
        var dataDirectory = string.IsNullOrEmpty(options.DataDirectory)
            ? null
            : Path.GetFullPath(options.DataDirectory);
        if (dataDirectory != null)
            serviceArgs.Add($"--dir {Quote(dataDirectory)}");

        if (!string.IsNullOrEmpty(options.LogLevel))
            serviceArgs.Add($"--loglevel {options.LogLevel}");

        if (options.ShutdownTimeoutSeconds.HasValue)
            serviceArgs.Add($"--shutdown-timeout {options.ShutdownTimeoutSeconds.Value}");

        var logDirectory = string.IsNullOrEmpty(options.LogDirectory)
            ? null
            : Path.GetFullPath(options.LogDirectory);
        if (logDirectory != null)
        {
            serviceArgs.Add($"--log-dir {Quote(logDirectory)}");
            serviceArgs.Add($"--log-name {Quote(options.LogName ?? options.ServiceName)}");
            if (options.LogMode is LogFileMode mode)
                serviceArgs.Add($"--log-mode {LogSettings.FormatMode(mode)}");
            if (options.LogSizeKB.HasValue)
                serviceArgs.Add($"--log-size {options.LogSizeKB.Value}");
            if (options.LogKeepFiles.HasValue)
                serviceArgs.Add($"--log-keep {options.LogKeepFiles.Value}");
        }
        else if (options.LogMode.HasValue || options.LogSizeKB.HasValue || options.LogKeepFiles.HasValue || options.LogName != null)
        {
            Console.WriteLine("Warning: --log-mode, --log-size, --log-keep and --log-name only apply together with --log-dir.");
        }

        // Build the full binary path
        var binaryPath = $"\"{exePath}\" {string.Join(" ", serviceArgs)}";

        // By default the service runs as its own low-privilege virtual
        // account instead of LocalSystem, so a Redis exploit cannot take
        // over the whole machine.
        var runsAsLocalSystem = string.Equals(options.Account, "LocalSystem", StringComparison.OrdinalIgnoreCase);
        var account = runsAsLocalSystem ? null : NormalizeAccount(options.Account) ?? $@"NT SERVICE\{options.ServiceName}";

        try
        {
            ServiceManager.InstallService(
                options.ServiceName,
                binaryPath,
                options.DisplayName ?? "Redis Server",
                options.Description ?? "Redis in-memory data structure store",
                options.StartMode,
                account,
                options.Password,
                options.RestartDelaysSeconds);

            Console.WriteLine($"Service '{options.ServiceName}' installed, running as {account ?? "LocalSystem"}, start type {options.StartMode}.");
            var delays = options.RestartDelaysSeconds ?? ServiceManager.DefaultRestartDelaysSeconds;
            Console.WriteLine(delays.Length == 0
                ? "Windows will not restart it after a failure."
                : $"After a failure Windows restarts it after {string.Join(", ", delays.Select(d => $"{d} s"))} (the last delay repeats).");

            if (account != null && OperatingSystem.IsWindows())
            {
                GrantServiceAccess(account, options.ServiceName, exePath, Path.GetFullPath(options.ConfigFilePath), dataDirectory, logDirectory, options.LogName ?? options.ServiceName);
            }
            if (OperatingSystem.IsWindows())
            {
                RegisterEventSource();
            }
            Console.WriteLine();

            // Start the service now if it starts automatically at boot
            if (options.StartMode is "auto" or "delayed-auto")
            {
                Console.WriteLine("Starting the service...");
                try
                {
                    ServiceManager.StartServiceByName(options.ServiceName);
                    Console.WriteLine("Service started.");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Failed to start the service: {ex.Message}");
                    Console.WriteLine($"Start it manually with: sc start {options.ServiceName}");
                }
            }
            else
            {
                Console.WriteLine($"Start the service with: sc start {options.ServiceName}");
            }

            return 0;
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            Console.Error.WriteLine("Run this program as Administrator.");
            return 1;
        }
    }

    /// <summary>
    /// Registers the "Redis" Event Log source, which needs an administrator:
    /// the service account can then write start, stop and crash events.
    /// Uninstall leaves it, so earlier events stay readable in Event Viewer.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void RegisterEventSource()
    {
        try
        {
            var logName = ServiceEvents.EnsureSource();
            Console.WriteLine($"Service events go to the {logName} event log, source '{ServiceEvents.Source}'.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: cannot register the '{ServiceEvents.Source}' event log source ({ex.Message}); the service will not write to the Event Log.");
        }
    }

    /// <summary>
    /// Quote a path for the service command line. A trailing backslash is
    /// doubled so it does not escape the closing quote.
    /// </summary>
    private static string Quote(string value) =>
        value.EndsWith('\\') ? $"\"{value}\\\"" : $"\"{value}\"";

    /// <summary>
    /// Accept the short names of the built-in service accounts.
    /// </summary>
    private static string? NormalizeAccount(string? account) => account?.ToLowerInvariant() switch
    {
        "localservice" or @"nt authority\localservice" => @"NT AUTHORITY\LocalService",
        "networkservice" or @"nt authority\networkservice" => @"NT AUTHORITY\NetworkService",
        _ => account
    };

    /// <summary>
    /// Let the service account read its config and write the folders Redis
    /// and the wrapper write to: the data folder (--dir, or "dir" from
    /// redis.conf), the folder of redis.conf's "logfile", and --log-dir.
    /// Relative paths in redis.conf are resolved the way Redis does: "dir"
    /// against the program folder (the service's working directory) and
    /// "logfile" against the data folder. Then check everything the service
    /// uses, the program folder included, and grant what is still missing.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void GrantServiceAccess(string account, string serviceName, string exePath, string configFile, string? dataDirectory, string? logDirectory, string logName)
    {
        FolderPermissions.GrantRead(configFile, account);
        Console.WriteLine($"Granted {account} read access to {configFile}");

        var programFolder = Path.GetFullPath(AppContext.BaseDirectory);
        var conf = RedisConnectionSettings.FromConfigFile(configFile);

        var dataFolder = dataDirectory
            ?? (conf.Dir != null ? RedisConfiguration.FromRedisPath(conf.Dir, programFolder) : programFolder);
        GrantFolder(account, dataFolder, "data", "--dir or redis.conf 'dir'", programFolder);

        string? logFile = null;
        if (!string.IsNullOrEmpty(conf.LogFile) && dataFolder != null)
        {
            logFile = RedisConfiguration.FromRedisPath(conf.LogFile, dataFolder);
            GrantFolder(account, logFile != null ? Path.GetDirectoryName(logFile) : null, "Redis logfile", "redis.conf 'logfile'", programFolder);
        }

        if (logDirectory != null)
        {
            GrantFolder(account, logDirectory, "log", "--log-dir", programFolder);
        }

        CheckServiceAccess(account, serviceName, new ServiceFiles
        {
            ProgramFolder = programFolder,
            ServiceExe = exePath,
            ConfigFile = configFile,
            DataFolder = dataFolder,
            LogFolder = logDirectory,
            LogName = logName,
            RedisLogFile = logFile
        });
    }

    /// <summary>
    /// Most folders let every account read and run programs, but one with
    /// restricted permissions keeps the service from starting ("access
    /// denied"), and files left by another account can't be replaced. Adds
    /// only what is missing and warns about what can't be granted.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void CheckServiceAccess(string account, string serviceName, ServiceFiles files)
    {
        try
        {
            var identity = ServiceAccount.Resolve(account, serviceName, serviceSid: false, WindowsPermissions.LookUpSid);
            var report = AccessCheck.Fix(files, identity, WindowsPermissions.Instance, Console.WriteLine);
            foreach (var item in report.Items.Where(i => i.State != AccessState.Ok))
            {
                Console.WriteLine($"Warning: {item.Describe(identity)}");
                if (item.WhyNotFixed != null)
                    Console.WriteLine($"  {item.WhyNotFixed}");
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Warning: cannot check the folder permissions of {account}: {ex.Message}");
        }
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void GrantFolder(string account, string? folder, string what, string setting, string programFolder)
    {
        if (folder == null)
        {
            Console.WriteLine($"Warning: cannot tell which Windows folder {setting} points to; make sure {account} can write the {what} folder.");
            return;
        }

        if (SamePath(folder, programFolder))
        {
            // Write access there would let a Redis exploit replace the binaries.
            Console.WriteLine($"Warning: the {what} folder is the program folder {folder}. Not granting {account} write access there;");
            Console.WriteLine($"set {setting} to a separate folder.");
            return;
        }

        FolderPermissions.GrantModify(folder, account);
        Console.WriteLine($"Granted {account} write access to {folder} ({what})");
    }

    private static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase);

    private static int UninstallService(UninstallCommand cmd)
    {
        var serviceName = cmd.Options.ServiceName;

        Console.WriteLine($"Uninstalling service '{serviceName}'...");

        try
        {
            ServiceManager.UninstallService(serviceName);
            Console.WriteLine($"Service '{serviceName}' uninstalled.");
            return 0;
        }
        catch (InvalidOperationException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            Console.Error.WriteLine("Run this program as Administrator.");
            return 1;
        }
    }

    private static async Task<int> RunRedis(RunCommand cmd)
    {
        var options = cmd.Options;

        // Build the configuration
        var config = new RedisConfiguration
        {
            ConfigFilePath = options.ConfigFilePath,
            Port = options.Port,
            DataDirectory = options.DataDirectory,
            LogLevel = options.LogLevel,
            GracefulShutdownTimeoutMs = options.ShutdownTimeoutSeconds is int seconds
                ? seconds * 1000
                : RedisConfiguration.DefaultGracefulShutdownTimeoutMs,
            Log = BuildLogSettings(options)
        };

        if (options.Foreground)
        {
            // Run in foreground mode
            return await RunForegroundAsync(config);
        }
        else
        {
            // Run in Windows service mode
            return await RunAsServiceAsync(config);
        }
    }

    private static LogSettings? BuildLogSettings(RunOptions options)
    {
        if (string.IsNullOrEmpty(options.LogDirectory))
            return null;

        return new LogSettings
        {
            Directory = Path.GetFullPath(options.LogDirectory),
            BaseName = options.LogName ?? "redis",
            Mode = options.LogMode ?? LogFileMode.RollBySize,
            SizeThresholdKB = options.LogSizeKB ?? LogSettings.DefaultSizeThresholdKB,
            KeepFiles = options.LogKeepFiles ?? LogSettings.DefaultKeepFiles
        };
    }

    /// <summary>
    /// Opens &lt;name&gt;.wrapper.log. A failure (e.g. no write access) must not
    /// stop Redis from starting, so it is reported instead of thrown.
    /// </summary>
    private static FileLoggerProvider? TryOpenWrapperLog(LogSettings? log, out string? error)
    {
        error = null;
        if (log == null)
            return null;

        try
        {
            return new FileLoggerProvider(log.OpenWrapperLog());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Cannot write the wrapper log in {log.Directory}: {ex.Message}";
            return null;
        }
    }

    private static async Task<int> RunForegroundAsync(RedisConfiguration config)
    {
        Console.WriteLine("Starting Redis in foreground mode...");

        var wrapperLog = TryOpenWrapperLog(config.Log, out var wrapperLogError);
        using var loggerFactory = LoggerFactory.Create(logging =>
        {
            logging.SetMinimumLevel(LogLevel.Information);
            logging.AddSimpleConsole(o => o.SingleLine = true);
            if (wrapperLog != null)
                logging.AddProvider(wrapperLog);
        });
        if (wrapperLogError != null)
            Console.Error.WriteLine($"Warning: {wrapperLogError}");

        using var processManager = new RedisProcessManager(config, loggerFactory.CreateLogger<RedisProcessManager>());

        // Handle Ctrl+C
        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (sender, e) =>
        {
            e.Cancel = true;
            Console.WriteLine("\nStopping...");
            cts.Cancel();
        };

        // Shut down automatically when the process exits
        processManager.ProcessExited += (sender, e) =>
        {
            Console.WriteLine($"Redis process exited (exit code: {e.ExitCode})");
            cts.Cancel();
        };

        try
        {
            var started = await processManager.StartAsync(cts.Token);
            if (!started)
            {
                Console.Error.WriteLine("Failed to start Redis");
                return 1;
            }

            Console.WriteLine($"Redis started (PID: {processManager.ProcessId})");
            Console.WriteLine("Press Ctrl+C to stop...");

            // Wait for the cancellation signal
            await Task.Delay(Timeout.Infinite, cts.Token);
        }
        catch (OperationCanceledException)
        {
            // Normal exit
        }
        finally
        {
            Console.WriteLine("Stopping Redis...");
            await processManager.StopAsync();
        }

        return 0;
    }

    private static async Task<int> RunAsServiceAsync(RedisConfiguration config)
    {
        var wrapperLog = TryOpenWrapperLog(config.Log, out var wrapperLogError);

        // Event Log: source "Redis", registered by "install". Without it the
        // service account can't create it, so the Event Log is left out
        // instead of failing on every message.
        var eventLogName = OperatingSystem.IsWindows() ? ServiceEvents.RegisteredLogName() : null;

        var host = Host.CreateDefaultBuilder()
            .UseWindowsService()
            .ConfigureLogging(logging =>
            {
#pragma warning disable CA1416 // Platform compatibility warning: the Event Log is only available on Windows
                if (eventLogName != null)
                {
                    logging.AddEventLog(settings =>
                    {
                        settings.SourceName = ServiceEvents.Source;
                        settings.LogName = eventLogName;
                    });
                    // Warnings and errors from everything, plus the start,
                    // stop and crash events at Information level.
                    logging.AddFilter<EventLogLoggerProvider>(ServiceEvents.Category, LogLevel.Information);
                }
                else
                {
                    logging.AddFilter<EventLogLoggerProvider>((_, _) => false);
                }
#pragma warning restore CA1416
                if (wrapperLog != null)
                    logging.AddProvider(wrapperLog);
                logging.SetMinimumLevel(LogLevel.Information);
            })
            .ConfigureServices((context, services) =>
            {
                // The host cancels StopAsync after ShutdownTimeout (30 s by
                // default), which would force-kill Redis mid-save. Give it the
                // full graceful timeout plus a margin.
                services.Configure<HostOptions>(o =>
                    o.ShutdownTimeout = TimeSpan.FromMilliseconds(config.GracefulShutdownTimeoutMs) + TimeSpan.FromSeconds(15));
                // Takes the place of the one from UseWindowsService.
                if (OperatingSystem.IsWindows() && WindowsServiceHelpers.IsWindowsService())
                    services.AddSingleton<IHostLifetime, RedisServiceLifetime>();
                services.AddSingleton(config);
                services.AddSingleton<RedisProcessManager>();
                services.AddHostedService<RedisBackgroundService>();
            })
            .Build();

        var startupLogger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("RedisService");
        if (wrapperLogError != null)
            startupLogger.LogError("{Error}", wrapperLogError);
        if (eventLogName == null)
            startupLogger.LogWarning("The '{Source}' event log source is not registered, so no events go to the Event Log. Run \"RedisService.exe install\" again as administrator to register it.", ServiceEvents.Source);

        await host.RunAsync();
        return 0;
    }

    #endregion
}

/// <summary>
/// Redis background service (used in Windows service mode)
/// </summary>
public class RedisBackgroundService : BackgroundService
{
    private readonly RedisConfiguration _config;
    private readonly ILogger<RedisBackgroundService> _logger;
    private readonly ILogger _events;
    private readonly RedisProcessManager _processManager;

    public RedisBackgroundService(RedisConfiguration config, RedisProcessManager processManager, ILogger<RedisBackgroundService> logger, ILoggerFactory loggerFactory)
    {
        _config = config;
        _processManager = processManager;
        _logger = logger;
        _events = loggerFactory.CreateLogger(ServiceEvents.Category);
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Starting the Redis service...");

        _processManager.ProcessExited += OnProcessExited;

        // A stop request doesn't cancel the start. Windows shows the service
        // as Running before this method has finished, so clients can already
        // use Redis and a stop can arrive while Redis is still starting (CI
        // stopped it 0.25 s after the start). Cancelling here would fail the
        // start, the host would then skip StopAsync, and Redis would end
        // without the SHUTDOWN that saves its data. Finishing the start (well
        // under a second) lets the host go straight on to StopAsync, which
        // stops Redis cleanly.
        var started = await _processManager.StartAsync(CancellationToken.None);
        if (!started)
        {
            _events.LogError(ServiceEvents.StartFailed,
                "Redis {RedisVersion} failed to start (config {ConfigFile}). The wrapper log and the Redis errors logged just before this event say why.",
                BuildInfo.RedisVersion, _config.ConfigFilePath);
            throw new InvalidOperationException("Cannot start the Redis process");
        }

        _events.LogInformation(ServiceEvents.Started,
            "Redis {RedisVersion} started (redis-server PID {ProcessId}, config {ConfigFile}{Port}).",
            BuildInfo.RedisVersion, _processManager.ProcessId, _config.ConfigFilePath,
            _config.Port is int port ? $", port {port}" : "");

        // Not cancellable either: with a cancelled token the background task
        // ends at once and the start fails the same way.
        await base.StartAsync(CancellationToken.None);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Keep the service running
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Stopping the Redis service...");

        _processManager.ProcessExited -= OnProcessExited;
        var result = await _processManager.StopAsync(cancellationToken);

        switch (result)
        {
            case StopResult.Graceful:
                _events.LogInformation(ServiceEvents.Stopped, "Redis stopped cleanly (it saved according to redis.conf before exiting).");
                break;
            case StopResult.ForceKilled:
                _events.LogError(ServiceEvents.ForceKilled,
                    "Redis did not exit within {TimeoutSeconds} s of the stop request and was killed. Writes since the last save are lost.",
                    _config.GracefulShutdownTimeoutMs / 1000);
                break;
            default:
                _logger.LogInformation("Redis service stopped (Redis was not running)");
                break;
        }

        await base.StopAsync(cancellationToken);
    }

    private void OnProcessExited(object? sender, ProcessExitedEventArgs e)
    {
        // Redis died while the service was meant to be running. End the
        // service process with a failure code so Windows marks the service as
        // failed and its recovery settings restart it, instead of showing
        // "Running" with no Redis behind it.
        _events.LogError(ServiceEvents.ExitedUnexpectedly,
            "Redis exited unexpectedly (exit code {ExitCode}, after running {Uptime}). The service stops with an error so Windows restarts it according to its recovery settings.",
            e.ExitCode, e.StartTime == DateTime.MinValue ? "an unknown time" : e.Duration.ToString(@"d\.hh\:mm\:ss"));
        Environment.Exit(1);
    }
}

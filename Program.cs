using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RedisService.CommandLine;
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
        serviceArgs.Add($"-c \"{Path.GetFullPath(options.ConfigFilePath)}\"");

        // Add the other arguments
        if (options.Port.HasValue)
            serviceArgs.Add($"--port {options.Port.Value}");

        // Store absolute paths: a service's working directory is System32.
        var dataDirectory = string.IsNullOrEmpty(options.DataDirectory)
            ? null
            : Path.GetFullPath(options.DataDirectory);
        if (dataDirectory != null)
            serviceArgs.Add($"--dir \"{dataDirectory}\"");

        if (!string.IsNullOrEmpty(options.LogLevel))
            serviceArgs.Add($"--loglevel {options.LogLevel}");

        if (options.ShutdownTimeoutSeconds.HasValue)
            serviceArgs.Add($"--shutdown-timeout {options.ShutdownTimeoutSeconds.Value}");

        // Build the full binary path
        var binaryPath = $"\"{exePath}\" {string.Join(" ", serviceArgs)}";

        // By default the service runs as its own low-privilege virtual
        // account instead of LocalSystem, so a Redis exploit cannot take
        // over the whole machine.
        var runsAsLocalSystem = string.Equals(options.Account, "LocalSystem", StringComparison.OrdinalIgnoreCase);
        var account = runsAsLocalSystem ? null : options.Account ?? $@"NT SERVICE\{options.ServiceName}";

        try
        {
            ServiceManager.InstallService(
                options.ServiceName,
                binaryPath,
                options.DisplayName ?? "Redis Server",
                options.Description ?? "Redis in-memory data structure store",
                options.StartMode,
                account,
                options.Password);

            Console.WriteLine($"Service '{options.ServiceName}' installed, running as {account ?? "LocalSystem"}.");

            if (account != null && OperatingSystem.IsWindows())
            {
                GrantServiceAccess(account, Path.GetFullPath(options.ConfigFilePath), dataDirectory);
            }
            Console.WriteLine();

            // Start the service if its start type is auto
            if (options.StartMode == "auto")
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
    /// Let the service account read its config and write its data folder.
    /// </summary>
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static void GrantServiceAccess(string account, string configFile, string? dataDirectory)
    {
        FolderPermissions.GrantRead(configFile, account);
        Console.WriteLine($"Granted {account} read access to {configFile}");

        if (dataDirectory != null)
        {
            FolderPermissions.GrantModify(dataDirectory, account);
            Console.WriteLine($"Granted {account} write access to {dataDirectory}");
        }
        else
        {
            Console.WriteLine("Warning: no --dir given. Redis will save into the 'dir' set in redis.conf;");
            Console.WriteLine($"make sure {account} can write there, or reinstall with --dir.");
        }

        Console.WriteLine($"If redis.conf sets a logfile, {account} also needs write access to its folder.");
    }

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
                : RedisConfiguration.DefaultGracefulShutdownTimeoutMs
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

    private static async Task<int> RunForegroundAsync(RedisConfiguration config)
    {
        Console.WriteLine("Starting Redis in foreground mode...");

        using var processManager = new RedisProcessManager(config);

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
        var host = Host.CreateDefaultBuilder()
            .UseWindowsService()
            .ConfigureLogging(logging =>
            {
#pragma warning disable CA1416 // Platform compatibility warning: AddEventLog is only available on Windows
                logging.AddEventLog();
#pragma warning restore CA1416
                logging.SetMinimumLevel(LogLevel.Information);
            })
            .ConfigureServices((context, services) =>
            {
                // The host cancels StopAsync after ShutdownTimeout (30 s by
                // default), which would force-kill Redis mid-save. Give it the
                // full graceful timeout plus a margin.
                services.Configure<HostOptions>(o =>
                    o.ShutdownTimeout = TimeSpan.FromMilliseconds(config.GracefulShutdownTimeoutMs) + TimeSpan.FromSeconds(15));
                services.AddSingleton(config);
                services.AddSingleton<RedisProcessManager>();
                services.AddHostedService<RedisBackgroundService>();
            })
            .Build();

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
    private readonly RedisProcessManager _processManager;

    public RedisBackgroundService(RedisConfiguration config, RedisProcessManager processManager, ILogger<RedisBackgroundService> logger)
    {
        _config = config;
        _processManager = processManager;
        _logger = logger;
    }

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        _logger.LogInformation("Starting the Redis service...");

        _processManager.ProcessExited += OnProcessExited;

        var started = await _processManager.StartAsync(cancellationToken);
        if (!started)
        {
            _logger.LogError("Failed to start the Redis process");
            throw new InvalidOperationException("Cannot start the Redis process");
        }

        _logger.LogInformation("Redis service started (PID: {ProcessId})", _processManager.ProcessId);

        await base.StartAsync(cancellationToken);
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
        await _processManager.StopAsync(cancellationToken);

        _logger.LogInformation("Redis service stopped");

        await base.StopAsync(cancellationToken);
    }

    private void OnProcessExited(object? sender, ProcessExitedEventArgs e)
    {
        // Redis died while the service was meant to be running. End the
        // service process with a failure code so Windows marks the service as
        // failed and its recovery settings restart it, instead of showing
        // "Running" with no Redis behind it.
        _logger.LogError("Redis process exited unexpectedly (exit code: {ExitCode}); stopping the service so Windows can restart it", e.ExitCode);
        Environment.Exit(1);
    }
}

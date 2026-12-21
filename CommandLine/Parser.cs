// From redis-windows (https://github.com/redis-windows/redis-windows, Apache License 2.0); changed since, see NOTICE.
using RedisService.Logging;

namespace RedisService.CommandLine;

/// <summary>
/// Command-line parser
/// </summary>
public static class CommandLineParser
{
    /// <summary>
    /// Parse the command-line arguments
    /// </summary>
    public static CommandResult Parse(string[] args)
    {
        if (args.Length == 0)
            return new HelpCommand();

        // Check for the help and version flags
        if (HasFlag(args, "-h", "--help"))
            return new HelpCommand();

        if (HasFlag(args, "-v", "--version"))
            return new VersionCommand();

        // Parse the command
        var command = args[0].ToLowerInvariant();

        return command switch
        {
            "install" => ParseInstallCommand(args),
            "uninstall" => ParseUninstallCommand(args),
            "run" => ParseRunCommand(args, 1),
            _ => ParseRunCommand(args, 0) // Defaults to the run command
        };
    }

    private static InstallCommand ParseInstallCommand(string[] args)
    {
        var options = new InstallOptions();
        ParseRunOptions(args, 1, options);

        // Parse the install-only options
        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--service-name":
                    if (i + 1 < args.Length)
                    {
                        options.ServiceName = args[++i];
                    }
                    break;

                case "--display-name":
                    if (i + 1 < args.Length)
                    {
                        options.DisplayName = args[++i];
                    }
                    break;

                case "--description":
                    if (i + 1 < args.Length)
                    {
                        options.Description = args[++i];
                    }
                    break;

                case "--start-mode":
                    if (i + 1 < args.Length)
                    {
                        options.StartMode = ParseStartMode(args[++i]);
                    }
                    break;

                case "--restart-delays":
                    if (i + 1 < args.Length)
                    {
                        options.RestartDelaysSeconds = ParseRestartDelays(args[++i]);
                    }
                    break;

                case "--account":
                    if (i + 1 < args.Length)
                    {
                        options.Account = args[++i];
                    }
                    break;

                case "--password":
                    if (i + 1 < args.Length)
                    {
                        options.Password = args[++i];
                    }
                    break;
            }
        }

        return new InstallCommand(options);
    }

    private static UninstallCommand ParseUninstallCommand(string[] args)
    {
        var options = new UninstallOptions();

        for (int i = 1; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "--service-name":
                    if (i + 1 < args.Length)
                    {
                        options.ServiceName = args[++i];
                    }
                    break;
            }
        }

        return new UninstallCommand(options);
    }

    private static RunCommand ParseRunCommand(string[] args, int startIndex)
    {
        var options = new RunOptions();
        ParseRunOptions(args, startIndex, options);
        options.AsService = !options.Foreground;
        return new RunCommand(options);
    }

    private static void ParseRunOptions(string[] args, int startIndex, RunOptions options)
    {
        for (int i = startIndex; i < args.Length; i++)
        {
            switch (args[i].ToLowerInvariant())
            {
                case "-c":
                case "--config":
                    if (i + 1 < args.Length)
                    {
                        options.ConfigFilePath = args[++i];
                    }
                    break;

                case "--port":
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var port))
                    {
                        options.Port = port;
                        i++;
                    }
                    break;

                case "--dir":
                    if (i + 1 < args.Length)
                    {
                        options.DataDirectory = args[++i];
                    }
                    break;

                case "--loglevel":
                    if (i + 1 < args.Length)
                    {
                        options.LogLevel = args[++i];
                    }
                    break;

                case "--shutdown-timeout":
                    if (i + 1 < args.Length && int.TryParse(args[i + 1], out var seconds) && seconds > 0)
                    {
                        options.ShutdownTimeoutSeconds = seconds;
                        i++;
                    }
                    break;

                case "--log-dir":
                    if (i + 1 < args.Length)
                    {
                        options.LogDirectory = args[++i];
                    }
                    break;

                case "--log-mode":
                    if (i + 1 < args.Length)
                    {
                        options.LogMode = LogSettings.ParseMode(args[++i]);
                    }
                    break;

                case "--log-size":
                    if (i + 1 < args.Length)
                    {
                        options.LogSizeKB = ParsePositive(args[++i], "--log-size");
                    }
                    break;

                case "--log-keep":
                    if (i + 1 < args.Length)
                    {
                        options.LogKeepFiles = ParsePositive(args[++i], "--log-keep");
                    }
                    break;

                case "--log-name":
                    if (i + 1 < args.Length)
                    {
                        options.LogName = args[++i];
                    }
                    break;

                case "-f":
                case "--foreground":
                    options.Foreground = true;
                    break;
            }
        }
    }

    /// <summary>
    /// Accepts auto, delayed-auto (also "delayed"), manual and disabled.
    /// </summary>
    public static string ParseStartMode(string value)
    {
        return value.ToLowerInvariant() switch
        {
            "auto" or "automatic" => "auto",
            "delayed-auto" or "delayed" or "auto-delayed" => "delayed-auto",
            "manual" or "demand" => "manual",
            "disabled" => "disabled",
            _ => throw new ArgumentException($"Unknown start mode '{value}'. Use auto, delayed-auto, manual or disabled.")
        };
    }

    /// <summary>
    /// Parses "120,300" into restart delays in seconds; "none" means no
    /// automatic restart.
    /// </summary>
    public static int[] ParseRestartDelays(string value)
    {
        if (string.Equals(value, "none", StringComparison.OrdinalIgnoreCase))
            return [];

        return value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(part => int.TryParse(part, out var seconds) && seconds >= 0
                ? seconds
                : throw new ArgumentException($"Invalid --restart-delays value '{value}'. Use seconds separated by commas, e.g. 120,300, or none."))
            .ToArray();
    }

    private static int ParsePositive(string value, string option)
    {
        return int.TryParse(value, out var number) && number > 0
            ? number
            : throw new ArgumentException($"{option} needs a positive whole number, got '{value}'.");
    }

    private static bool HasFlag(string[] args, params string[] flags)
    {
        return args.Any(arg => flags.Contains(arg, StringComparer.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Print the help text
    /// </summary>
    public static void PrintHelp()
    {
        Console.WriteLine(@"
RedisService - Redis Windows Service Wrapper

Usage: RedisService [command] [options]

Commands:
  install       Install as a Windows service
  uninstall     Uninstall the Windows service
  run           Run Redis (default command)

Options:
  -c, --config <FILE>      Redis config file path (default: redis.conf)
  --port <PORT>            Override the Redis port
  --dir <DIRECTORY>        Override the Redis data directory
  --loglevel <LEVEL>       Log level (debug, verbose, notice, warning)
  --shutdown-timeout <SEC> Seconds to wait on stop for Redis to save and exit (default: 60)
  --log-dir <DIRECTORY>    Write log files there: <name>.wrapper.log (this wrapper),
                           <name>.out.log and <name>.err.log (Redis stdout/stderr)
  --log-mode <MODE>        append, reset, roll (previous files kept as *.old),
                           roll-by-size or none (default: roll-by-size)
  --log-size <KB>          Size at which roll-by-size starts a new file (default: 10240)
  --log-keep <N>           Rolled files to keep (default: 8)
  --log-name <NAME>        Log file name prefix (default: the service name)
  -f, --foreground         Run in the foreground
  --service-name <NAME>    Service name (default: Redis)
  --display-name <NAME>    Service display name
  --description <TEXT>     Service description
  --start-mode <MODE>      Start type: auto, delayed-auto, manual, disabled (default: auto)
  --restart-delays <S,..>  Seconds before each restart after a failure; the last one
                           repeats (default: 5,10,30; none to turn restarts off)
  --account <NAME>         Service account (default: NT SERVICE\<service name>;
                           LocalSystem for the old, fully privileged behaviour)
  --password <PASSWORD>    Password for --account, only for a regular user
  -h, --help               Show help
  -v, --version            Show the Redis version, build commit and toolchain hash

Examples:
  RedisService.exe install -c redis.conf --port 6380
  RedisService.exe install -c redis.conf --start-mode delayed-auto --log-dir ..\logs
  RedisService.exe run --foreground
  RedisService.exe uninstall
  RedisService.exe uninstall --service-name MyRedis
");
    }

    /// <summary>
    /// Print the version information: this build's Redis version, the
    /// version redis-server.exe next to this program reports, the commit it
    /// was built from and the hash of the pinned toolchain.
    /// </summary>
    public static void PrintVersion()
    {
        Console.WriteLine($"RedisService {BuildInfo.FileVersion}");
        Console.WriteLine($"Product:         {BuildInfo.Product}");
        Console.WriteLine($"Redis version:   {BuildInfo.RedisVersion}");
        Console.WriteLine($"redis-server:    {RedisServerVersion()}");
        Console.WriteLine($"Build commit:    {BuildInfo.Commit}");
        Console.WriteLine($"Toolchain lock:  sha256 {BuildInfo.ToolchainLockSha256}");
        Console.WriteLine("Source:          https://github.com/pveiga2/redis-windows");
        Console.WriteLine("Not an official Redis Ltd release.");
    }

    /// <summary>
    /// Runs "redis-server.exe --version" from this program's folder, so a
    /// mismatched redis-server.exe shows up here.
    /// </summary>
    private static string RedisServerVersion()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "redis-server.exe");
        if (!File.Exists(path))
            return "redis-server.exe not found next to this program";

        try
        {
            var startInfo = new System.Diagnostics.ProcessStartInfo(path, "--version")
            {
                WorkingDirectory = AppContext.BaseDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            using var process = System.Diagnostics.Process.Start(startInfo);
            if (process == null)
                return "could not run redis-server.exe --version";
            var output = process.StandardOutput.ReadToEndAsync();
            var errors = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(10000))
            {
                try { process.Kill(); } catch { }
                return "redis-server.exe --version did not finish";
            }
            var text = (output.Result + errors.Result).Trim();
            return text.Length > 0 ? text : $"no output (exit code {process.ExitCode})";
        }
        catch (Exception ex)
        {
            return $"could not run redis-server.exe --version: {ex.Message}";
        }
    }
}

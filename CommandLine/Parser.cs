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
                        options.StartMode = args[++i].ToLowerInvariant();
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

                case "-f":
                case "--foreground":
                    options.Foreground = true;
                    break;
            }
        }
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
  -f, --foreground         Run in the foreground
  --service-name <NAME>    Service name (default: Redis)
  --display-name <NAME>    Service display name
  --description <TEXT>     Service description
  --start-mode <MODE>      Start type: auto, manual (default: auto)
  --account <NAME>         Service account (default: NT SERVICE\<service name>;
                           LocalSystem for the old, fully privileged behaviour)
  --password <PASSWORD>    Password for --account, only for a regular user
  -h, --help               Show help
  -v, --version            Show version

Examples:
  RedisService.exe install -c redis.conf --port 6380
  RedisService.exe run --foreground
  RedisService.exe uninstall
  RedisService.exe uninstall --service-name MyRedis
");
    }

    /// <summary>
    /// Print the version information
    /// </summary>
    public static void PrintVersion()
    {
        var version = typeof(CommandLineParser).Assembly.GetName().Version;
        Console.WriteLine($"RedisService version {version?.ToString() ?? "1.0.0"}");
        Console.WriteLine("Redis Windows Service Wrapper");
        Console.WriteLine("https://github.com/redis-windows/redis-windows");
    }
}

// From redis-windows (https://github.com/redis-windows/redis-windows, Apache License 2.0); changed since, see NOTICE.
using RedisService.Logging;

namespace RedisService.CommandLine;

/// <summary>
/// Command type
/// </summary>
public enum CommandType
{
    /// <summary>
    /// Show help
    /// </summary>
    Help,

    /// <summary>
    /// Show version
    /// </summary>
    Version,

    /// <summary>
    /// Install the service
    /// </summary>
    Install,

    /// <summary>
    /// Uninstall the service
    /// </summary>
    Uninstall,

    /// <summary>
    /// Run Redis
    /// </summary>
    Run
}

/// <summary>
/// Base class for command-line parse results
/// </summary>
public abstract class CommandResult(CommandType type)
{
    public CommandType Type { get; } = type;
}

/// <summary>
/// Result of the help command
/// </summary>
public class HelpCommand : CommandResult
{
    public HelpCommand() : base(CommandType.Help) { }
}

/// <summary>
/// Result of the version command
/// </summary>
public class VersionCommand : CommandResult
{
    public VersionCommand() : base(CommandType.Version) { }
}

/// <summary>
/// Run options
/// </summary>
public class RunOptions
{
    /// <summary>
    /// Configuration file path
    /// </summary>
    public string ConfigFilePath { get; set; } = "redis.conf";

    /// <summary>
    /// Redis port
    /// </summary>
    public int? Port { get; set; }

    /// <summary>
    /// Data directory
    /// </summary>
    public string? DataDirectory { get; set; }

    /// <summary>
    /// Log level
    /// </summary>
    public string? LogLevel { get; set; }

    /// <summary>
    /// Seconds to wait for Redis to save and exit on stop before force-killing it.
    /// </summary>
    public int? ShutdownTimeoutSeconds { get; set; }

    /// <summary>
    /// Folder for the wrapper log and Redis's stdout/stderr log files. Null
    /// means no log files.
    /// </summary>
    public string? LogDirectory { get; set; }

    /// <summary>
    /// What to do with the stdout/stderr log files: append, reset, roll,
    /// roll-by-size (default) or none.
    /// </summary>
    public LogFileMode? LogMode { get; set; }

    /// <summary>
    /// Size threshold in KB for roll-by-size (and for the wrapper log).
    /// </summary>
    public int? LogSizeKB { get; set; }

    /// <summary>
    /// Number of rolled log files to keep.
    /// </summary>
    public int? LogKeepFiles { get; set; }

    /// <summary>
    /// Log file name prefix (default: the service name).
    /// </summary>
    public string? LogName { get; set; }

    /// <summary>
    /// Run in the foreground
    /// </summary>
    public bool Foreground { get; set; }

    /// <summary>
    /// Run as a Windows service
    /// </summary>
    public bool AsService { get; set; }
}

/// <summary>
/// Result of the run command
/// </summary>
public class RunCommand : CommandResult
{
    public RunOptions Options { get; }

    public RunCommand(RunOptions options) : base(CommandType.Run)
    {
        Options = options;
    }
}

/// <summary>
/// Install options
/// </summary>
public class InstallOptions : RunOptions
{
    /// <summary>
    /// Service name
    /// </summary>
    public string ServiceName { get; set; } = "Redis";

    /// <summary>
    /// Service display name
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Service description
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Start type: auto, delayed-auto, manual, disabled
    /// </summary>
    public string StartMode { get; set; } = "auto";

    /// <summary>
    /// Seconds Windows waits before each restart after a failure; the last
    /// delay is reused for later failures. Null means the default (5, 10, 30);
    /// empty means Windows does not restart the service.
    /// </summary>
    public int[]? RestartDelaysSeconds { get; set; }

    /// <summary>
    /// Account the service runs as. Null means the service's own virtual
    /// account (NT SERVICE\&lt;service name&gt;); "LocalSystem" keeps the old,
    /// fully privileged behaviour.
    /// </summary>
    public string? Account { get; set; }

    /// <summary>
    /// Password for Account, needed only for a regular user account.
    /// </summary>
    public string? Password { get; set; }
}

/// <summary>
/// Result of the install command
/// </summary>
public class InstallCommand : CommandResult
{
    public InstallOptions Options { get; }

    public InstallCommand(InstallOptions options) : base(CommandType.Install)
    {
        Options = options;
    }
}

/// <summary>
/// Uninstall options
/// </summary>
public class UninstallOptions
{
    /// <summary>
    /// Service name
    /// </summary>
    public string ServiceName { get; set; } = "Redis";
}

/// <summary>
/// Result of the uninstall command
/// </summary>
public class UninstallCommand : CommandResult
{
    public UninstallOptions Options { get; }

    public UninstallCommand(UninstallOptions options) : base(CommandType.Uninstall)
    {
        Options = options;
    }
}

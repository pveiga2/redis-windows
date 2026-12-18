namespace RedisService.Logging;

/// <summary>
/// How the wrapper treats Redis's stdout/stderr log files (named like
/// WinSW's: &lt;name&gt;.out.log and &lt;name&gt;.err.log).
/// </summary>
public enum LogFileMode
{
    /// <summary>Keep appending to the same files.</summary>
    Append,

    /// <summary>Truncate the files each time the service starts.</summary>
    Reset,

    /// <summary>
    /// On each start, rename the previous files to *.log.old and start new
    /// ones (WinSW "roll" mode).
    /// </summary>
    Roll,

    /// <summary>
    /// Start a new file once the current one passes the size threshold,
    /// keeping a fixed number of old files (WinSW "roll-by-size" mode).
    /// </summary>
    RollBySize,

    /// <summary>Discard Redis's stdout/stderr (the wrapper log is still written).</summary>
    None
}

/// <summary>
/// File logging settings. Without a log directory the wrapper only logs to
/// the Windows event log (service mode) or the console (foreground mode).
/// </summary>
public sealed class LogSettings
{
    public const int DefaultSizeThresholdKB = 10 * 1024;
    public const int DefaultKeepFiles = 8;

    /// <summary>Folder for the log files.</summary>
    public required string Directory { get; init; }

    /// <summary>File name prefix, e.g. "redis" gives redis.out.log.</summary>
    public required string BaseName { get; init; }

    public LogFileMode Mode { get; init; } = LogFileMode.RollBySize;

    /// <summary>Size, in KB, at which a size-rolled file starts over.</summary>
    public int SizeThresholdKB { get; init; } = DefaultSizeThresholdKB;

    /// <summary>Number of rolled files kept besides the current one.</summary>
    public int KeepFiles { get; init; } = DefaultKeepFiles;

    public long SizeThresholdBytes => (long)SizeThresholdKB * 1024;

    /// <summary>Whether Redis's stdout/stderr go to files.</summary>
    public bool WritesRedisOutput => Mode != LogFileMode.None;

    public static LogFileMode ParseMode(string value) => value.ToLowerInvariant() switch
    {
        "append" => LogFileMode.Append,
        "reset" => LogFileMode.Reset,
        "roll" => LogFileMode.Roll,
        "roll-by-size" or "rotate" => LogFileMode.RollBySize,
        "none" => LogFileMode.None,
        _ => throw new ArgumentException($"Unknown log mode '{value}'. Use append, reset, roll, roll-by-size or none.")
    };

    public static string FormatMode(LogFileMode mode) => mode switch
    {
        LogFileMode.Append => "append",
        LogFileMode.Reset => "reset",
        LogFileMode.Roll => "roll",
        LogFileMode.RollBySize => "roll-by-size",
        LogFileMode.None => "none",
        _ => throw new ArgumentOutOfRangeException(nameof(mode))
    };

    public RollingLogFile OpenRedisStdout() =>
        new(Directory, BaseName, ".out.log", Mode, SizeThresholdBytes, KeepFiles);

    public RollingLogFile OpenRedisStderr() =>
        new(Directory, BaseName, ".err.log", Mode, SizeThresholdBytes, KeepFiles);

    /// <summary>
    /// The wrapper's own log always appends and is rolled by size, so it keeps
    /// the history of restarts across service starts but cannot grow forever
    /// (WinSW never rolls its wrapper log).
    /// </summary>
    public RollingLogFile OpenWrapperLog() =>
        new(Directory, BaseName, ".wrapper.log", LogFileMode.RollBySize, SizeThresholdBytes, KeepFiles);
}

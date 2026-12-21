// From redis-windows (https://github.com/redis-windows/redis-windows, Apache License 2.0); changed since, see NOTICE.
using System.Text;
using RedisService.Logging;

namespace RedisService.Service;

/// <summary>
/// Redis service configuration
/// </summary>
public class RedisConfiguration
{
    /// <summary>
    /// Redis configuration file path
    /// </summary>
    public string ConfigFilePath { get; init; } = "redis.conf";

    /// <summary>
    /// Redis port (overrides the setting in the config file)
    /// </summary>
    public int? Port { get; init; }

    /// <summary>
    /// Redis data directory (overrides the setting in the config file)
    /// </summary>
    public string? DataDirectory { get; init; }

    /// <summary>
    /// Log level (overrides the setting in the config file)
    /// </summary>
    public string? LogLevel { get; init; }

    /// <summary>
    /// Graceful shutdown timeout in milliseconds. Redis saves its dataset on
    /// SHUTDOWN, which can take a while for large datasets, so this must be
    /// generous: the process is force-killed (without saving) once it expires.
    /// </summary>
    public int GracefulShutdownTimeoutMs { get; init; } = DefaultGracefulShutdownTimeoutMs;

    public const int DefaultGracefulShutdownTimeoutMs = 60_000;

    /// <summary>
    /// Log file settings, or null to log only to the event log / console.
    /// </summary>
    public LogSettings? Log { get; init; }

    /// <summary>
    /// Process start timeout (milliseconds)
    /// </summary>
    public int ProcessStartTimeoutMs { get; init; } = 3000;

    /// <summary>
    /// Convert a Windows path to a Cygwin/MSYS2-style path
    /// </summary>
    /// <param name="windowsPath">Windows path</param>
    /// <returns>Cygwin-style path (e.g. /cygdrive/c/path)</returns>
    public static string ToCygwinPath(string windowsPath)
    {
        var path = Path.GetFullPath(windowsPath);
        var colonIndex = path.IndexOf(':');
        if (colonIndex > 0)
        {
            var drive = path[..colonIndex].ToLower();
            // Both the Cygwin and MSYS2 runtimes accept /cygdrive/<drive>/...
            // The MSYS2 short form /<drive>/... needs MSYS2's fstab, which is
            // not shipped with the binaries, so it does not work here.
            return path
                .Remove(0, colonIndex + 1)
                .Insert(0, $"/cygdrive/{drive}")
                .Replace('\\', '/');
        }
        return path.Replace('\\', '/');
    }

    /// <summary>
    /// Turns a path written in redis.conf into a Windows path. Relative paths
    /// are resolved against <paramref name="relativeTo"/> (Redis resolves them
    /// against its working directory). Returns null for MSYS2/Cygwin paths
    /// outside /cygdrive, which have no fixed Windows location.
    /// </summary>
    public static string? FromRedisPath(string redisPath, string relativeTo)
    {
        var path = redisPath.Trim();
        if (path.Length == 0)
            return null;

        if (path.StartsWith("/cygdrive/", StringComparison.OrdinalIgnoreCase) && path.Length >= 11
            && char.IsAsciiLetter(path[10]) && (path.Length == 11 || path[11] == '/'))
        {
            return Path.GetFullPath($"{char.ToUpperInvariant(path[10])}:\\{path[Math.Min(path.Length, 12)..].Replace('/', '\\')}");
        }

        if (path.Length >= 2 && char.IsAsciiLetter(path[0]) && path[1] == ':')
            return Path.GetFullPath(path.Replace('/', '\\'));

        if (path[0] == '/' || path[0] == '\\')
            return null;

        return Path.GetFullPath(Path.Combine(relativeTo, path.Replace('/', '\\')));
    }

    /// <summary>
    /// Get the config file path in Cygwin style
    /// </summary>
    public string GetCygwinConfigPath()
    {
        return ToCygwinPath(ConfigFilePath);
    }

    /// <summary>
    /// Get the data directory path in Cygwin style
    /// </summary>
    public string? GetCygwinDataDirectory()
    {
        return DataDirectory != null ? ToCygwinPath(DataDirectory) : null;
    }

    /// <summary>
    /// Build the redis-server command-line arguments
    /// </summary>
    public string BuildArguments()
    {
        var args = new StringBuilder();

        // Config file (required; uses the Cygwin path)
        args.Append($"\"{GetCygwinConfigPath()}\"");

        // Override options
        if (Port.HasValue)
            args.Append($" --port {Port.Value}");

        if (!string.IsNullOrEmpty(DataDirectory))
            args.Append($" --dir \"{GetCygwinDataDirectory()}\"");

        if (!string.IsNullOrEmpty(LogLevel))
            args.Append($" --loglevel {LogLevel}");

        return args.ToString();
    }

    /// <summary>
    /// Builds the redis-cli arguments that ask the running server to shut down.
    /// redis-cli only takes connection options followed by the command, so the
    /// config file and --dir must NOT be passed here (redis-cli would treat the
    /// config path as the command name and never send SHUTDOWN). Plain SHUTDOWN
    /// makes Redis save according to its own persistence settings.
    /// </summary>
    public string BuildCliShutdownArguments(RedisConnectionSettings connection)
    {
        var port = Port ?? connection.Port;
        return $"-h {connection.Host} -p {port} SHUTDOWN";
    }
}

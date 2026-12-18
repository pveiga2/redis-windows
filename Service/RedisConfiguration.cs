using System.Text;

namespace RedisService.Service;

/// <summary>
/// Redis 服务配置
/// </summary>
public class RedisConfiguration
{
    /// <summary>
    /// Redis 配置文件路径
    /// </summary>
    public string ConfigFilePath { get; init; } = "redis.conf";

    /// <summary>
    /// Redis 端口（覆盖配置文件中的设置）
    /// </summary>
    public int? Port { get; init; }

    /// <summary>
    /// Redis 数据目录（覆盖配置文件中的设置）
    /// </summary>
    public string? DataDirectory { get; init; }

    /// <summary>
    /// 日志级别（覆盖配置文件中的设置）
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
    /// 进程启动超时时间（毫秒）
    /// </summary>
    public int ProcessStartTimeoutMs { get; init; } = 3000;

    /// <summary>
    /// 将 Windows 路径转换为 Cygwin/MSYS2 风格路径
    /// </summary>
    /// <param name="windowsPath">Windows 路径</param>
    /// <returns>Cygwin 风格路径 (如 /cygdrive/c/path)</returns>
    public static string ToCygwinPath(string windowsPath)
    {
        var path = Path.GetFullPath(windowsPath);
        var colonIndex = path.IndexOf(':');
        if (colonIndex > 0)
        {
            var drive = path[..colonIndex].ToLower();
            // MSYS2 mounts drives at /c/..., Cygwin at /cygdrive/c/...
            var prefix = IsMsys2Runtime() ? $"/{drive}" : $"/cygdrive/{drive}";
            return path
                .Remove(0, colonIndex + 1)
                .Insert(0, prefix)
                .Replace('\\', '/');
        }
        return path.Replace('\\', '/');
    }

    /// <summary>
    /// True when the redis binaries next to this executable were built with
    /// MSYS2 (they ship msys-2.0.dll) rather than Cygwin (cygwin1.dll).
    /// </summary>
    private static bool IsMsys2Runtime()
    {
        return File.Exists(Path.Combine(AppContext.BaseDirectory, "msys-2.0.dll"));
    }

    /// <summary>
    /// 获取 Cygwin 风格的配置文件路径
    /// </summary>
    public string GetCygwinConfigPath()
    {
        return ToCygwinPath(ConfigFilePath);
    }

    /// <summary>
    /// 获取 Cygwin 风格的数据目录路径
    /// </summary>
    public string? GetCygwinDataDirectory()
    {
        return DataDirectory != null ? ToCygwinPath(DataDirectory) : null;
    }

    /// <summary>
    /// 构建 redis-server 命令行参数
    /// </summary>
    public string BuildArguments()
    {
        var args = new StringBuilder();

        // 配置文件（必需，用于 Cygwin 路径）
        args.Append($"\"{GetCygwinConfigPath()}\"");

        // 覆盖选项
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

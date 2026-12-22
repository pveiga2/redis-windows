using System.Reflection;

namespace RedisService;

/// <summary>
/// The version of RedisService.exe and RedisManager.exe (one number for both,
/// set in Directory.Build.props) and what this build was made from, recorded at
/// build time: the Redis version it ships with, the commit of this
/// repository, and the SHA-256 of toolchain/toolchain.lock (the pinned build
/// toolchain).
/// </summary>
public static class BuildInfo
{
    private static readonly Assembly Assembly = typeof(BuildInfo).Assembly;

    /// <summary>This program's own version, e.g. 1.0.0. Not the Redis version.</summary>
    public static string Version =>
        Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown";

    /// <summary>The Redis version this program was released with, e.g. 8.12.2.</summary>
    public static string RedisVersion => Metadata("RedisVersion") ?? "unknown";

    public static string Commit => Metadata("BuildCommit") ?? "unknown";

    public static string ToolchainLockSha256 => Metadata("ToolchainLockSha256") ?? "unknown";

    private static string? Metadata(string key)
    {
        var value = Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == key)?.Value;
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

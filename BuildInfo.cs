using System.Reflection;

namespace RedisService;

/// <summary>
/// What this build was made from, recorded by RedisService.csproj at build
/// time: the Redis version it was packaged with, the commit of this
/// repository, and the SHA-256 of toolchain/toolchain.lock (the pinned build
/// toolchain).
/// </summary>
public static class BuildInfo
{
    private static readonly Assembly Assembly = typeof(BuildInfo).Assembly;

    public static string RedisVersion => Metadata("RedisVersion") ?? "unknown";

    public static string Commit => Metadata("BuildCommit") ?? "unknown";

    public static string ToolchainLockSha256 => Metadata("ToolchainLockSha256") ?? "unknown";

    public static string Product =>
        Assembly.GetCustomAttribute<AssemblyProductAttribute>()?.Product ?? "RedisService";

    public static string FileVersion =>
        Assembly.GetCustomAttribute<AssemblyFileVersionAttribute>()?.Version ?? "unknown";

    private static string? Metadata(string key)
    {
        var value = Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == key)?.Value;
        return string.IsNullOrEmpty(value) ? null : value;
    }
}

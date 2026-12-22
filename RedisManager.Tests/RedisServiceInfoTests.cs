using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class RedisServiceInfoTests
{
    [Theory]
    [InlineData("1.0.0", "Redis for Windows tools (shipped with Redis 8.12.2)", "1.0.0")]
    // Releases up to 8.12.2 gave RedisService.exe the Redis version.
    [InlineData("8.12.2", "Redis 8.12.2 for Windows (redis-windows fork build)", "(older than version 1.0.0, from release 8.12.2)")]
    [InlineData("2.0", "Something else", "2.0")]
    [InlineData("", "Redis ", "")]
    [InlineData(null, null, "")]
    public void Old_RedisService_versions_do_not_look_newer(string? version, string? product, string expected)
    {
        var service = new RedisServiceInfo { ExeVersion = version, ExeProduct = product };
        Assert.Equal(expected, service.ExeVersionText);
    }
}

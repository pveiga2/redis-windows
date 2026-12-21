using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class RedisPathsTests
{
    [Theory]
    [InlineData("abc", "abc")]
    [InlineData("", "\"\"")]
    [InlineData("C:\\Program Files\\Redis\\redis.conf", "\"C:\\Program Files\\Redis\\redis.conf\"")]
    [InlineData("C:\\Redis\\", "C:\\Redis\\")]
    [InlineData("C:\\My Redis\\", "\"C:\\My Redis\\\\\"")]
    [InlineData("say \"hi\"", "\"say \\\"hi\\\"\"")]
    [InlineData("a\\\"b c", "\"a\\\\\\\"b c\"")]
    public void Quotes_command_line_arguments(string argument, string expected) =>
        Assert.Equal(expected, RedisPaths.QuoteArgument(argument));

    [Fact]
    public void Joins_arguments()
    {
        Assert.Equal("install --display-name \"Redis 6380\" -c \"C:\\Program Files\\Redis\\redis.conf\"",
            RedisPaths.JoinArguments(["install", "--display-name", "Redis 6380", "-c", "C:\\Program Files\\Redis\\redis.conf"]));
    }

    [Fact]
    public void ContainsIgnoreCase()
    {
        Assert.True("My-Redis-Service".ContainsIgnoreCase("redis"));
        Assert.False("MySQL".ContainsIgnoreCase("redis"));
        Assert.False(((string?)null).ContainsIgnoreCase("redis"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("/usr/local/redis")]
    [InlineData("\\Redis")]
    public void Paths_without_a_fixed_Windows_location_are_unknown(string path) =>
        Assert.Null(RedisPaths.ToWindowsPath(path, "C:\\Redis"));

    // Path rules below follow Windows; .NET on other systems has different ones.

    [WindowsTheory]
    [InlineData("/cygdrive/c/Redis/data", "C:\\Redis\\data")]
    [InlineData("/cygdrive/d", "D:\\")]
    [InlineData("c:/Redis/data", "c:\\Redis\\data")]
    [InlineData("C:\\Redis\\data\\..\\logs", "C:\\Redis\\logs")]
    [InlineData("data", "C:\\Program Files\\Redis\\data")]
    [InlineData("./data/sub", "C:\\Program Files\\Redis\\data\\sub")]
    [InlineData("\\\\server\\share\\redis", "\\\\server\\share\\redis")]
    public void Converts_Redis_paths_to_Windows_paths(string path, string expected) =>
        Assert.Equal(expected, RedisPaths.ToWindowsPath(path, "C:\\Program Files\\Redis"));

    [WindowsFact]
    public void Relative_path_without_a_base_is_unknown() => Assert.Null(RedisPaths.ToWindowsPath("data", ""));

    [WindowsFact]
    public void Compares_paths()
    {
        Assert.True(RedisPaths.SamePath("C:\\Redis\\Data", "c:\\redis\\data\\"));
        Assert.True(RedisPaths.SamePath("C:\\Redis\\x\\..\\Data", "C:\\Redis\\Data"));
        Assert.False(RedisPaths.SamePath("C:\\Redis\\Data", "C:\\Redis\\Data2"));
        Assert.False(RedisPaths.SamePath(null, "C:\\Redis"));
        Assert.False(RedisPaths.SamePath("", ""));
    }
}

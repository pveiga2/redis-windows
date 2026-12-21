using RedisManager.Services;
using RedisService.Service;
using Xunit;

namespace RedisManager.Tests;

/// <summary>
/// RedisService.exe reads the address, port and password from redis.conf to
/// stop Redis (redis-cli SHUTDOWN). Whatever the editor writes, it must read
/// the same values, or the next stop fails.
/// </summary>
public class ServiceReadsWhatEditorWritesTests
{
    private static RedisConnectionSettings Save(TempFolder temp, string text, Action<RedisSettings> change)
    {
        var file = RedisConfigFile.Parse(text);
        var original = RedisSettings.Read(file);
        var changed = original.Clone();
        change(changed);
        changed.WriteChanges(original, file, writePort: true);
        var path = temp.File("redis.conf");
        File.WriteAllBytes(path, file.ToBytes());
        return RedisConnectionSettings.FromConfigFile(path);
    }

    [Fact]
    public void Password_and_port()
    {
        using var temp = new TempFolder();
        var password = RedisSettings.GeneratePassword();
        var read = Save(temp, RedisConfigFileTests.Stock, s =>
        {
            s.Password = password;
            s.Port = 6390;
        });
        Assert.Equal(password, read.Password);
        Assert.Equal(6390, read.Port);
        Assert.Equal("127.0.0.1", read.Host);
    }

    [Fact]
    public void Every_allowed_password_character()
    {
        using var temp = new TempFolder();
        var password = "Aa0" + RedisSettings.PasswordSymbols + "zZ9";
        Assert.Null(RedisSettings.CheckPassword(password));
        var read = Save(temp, RedisConfigFileTests.Stock, s => s.Password = password);
        Assert.Equal(password, read.Password);
    }

    [Fact]
    public void Password_removed()
    {
        using var temp = new TempFolder();
        var read = Save(temp, "requirepass Old-Password-123456\n", s => s.Password = null);
        Assert.Null(read.Password);
    }

    [Fact]
    public void Changed_password_replaces_several_old_lines()
    {
        using var temp = new TempFolder();
        var read = Save(temp, "requirepass First-Password-1234\nport 6379\nrequirepass Second-Password-12\n", s => s.Password = "Third-Password-123");
        Assert.Equal("Third-Password-123", read.Password);
    }

    [Theory]
    [InlineData("ThisPcOnly", "127.0.0.1")]
    [InlineData("AllAddresses", "127.0.0.1")]
    [InlineData("ChosenAddresses", "127.0.0.1")]
    public void Address(string access, string host)
    {
        using var temp = new TempFolder();
        var read = Save(temp, RedisConfigFileTests.Stock, s =>
        {
            s.Access = Enum.Parse<NetworkAccess>(access);
            s.ChosenAddresses = ["192.168.1.20"];
            s.Password = "Network-Password-123";
        });
        Assert.Equal(host, read.Host);
    }

    [Fact]
    public void Same_values_as_the_editor_for_hand_written_files()
    {
        using var temp = new TempFolder();
        foreach (var text in new[]
                 {
                     RedisConfigFileTests.Stock,
                     "port 7000\nrequirepass 'single-quoted-pass'\n",
                     "port 7000\nport 7001\nrequirepass \"double-quoted\"\nrequirepass second\n",
                     "  PORT   7002  \r\n  RequirePass  Mixed-Case-Name  \r\n",
                     "requirepass \"\"\n",
                 })
        {
            var path = temp.Write("redis.conf", text);
            var editor = RedisSettings.Read(RedisConfigFile.Load(path));
            var service = RedisConnectionSettings.FromConfigFile(path);
            Assert.Equal(editor.Port, service.Port);
            Assert.Equal(editor.Password, service.Password);
        }
    }
}

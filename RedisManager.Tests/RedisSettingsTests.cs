using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class RedisSettingsTests
{
    private static RedisSettings Read(string text) => RedisSettings.Read(RedisConfigFile.Parse(text));

    /// <summary>Changes the settings, writes them into the file and reads the file again.</summary>
    private static (RedisConfigFile File, RedisSettings Reread) Write(string text, Action<RedisSettings> change, bool writePort = true)
    {
        var file = RedisConfigFile.Parse(text);
        var original = RedisSettings.Read(file);
        var changed = original.Clone();
        change(changed);
        changed.WriteChanges(original, file, writePort);
        return (file, RedisSettings.Read(file));
    }

    [Fact]
    public void Reads_the_stock_file()
    {
        var s = Read(RedisConfigFileTests.Stock);
        Assert.Equal(NetworkAccess.ThisPcOnly, s.Access);
        Assert.False(s.ProtectedModeOff);
        Assert.False(s.ReachableFromNetwork);
        Assert.Equal(6379, s.Port);
        Assert.Equal(0, s.IdleTimeoutSeconds);
        Assert.Null(s.Password);
        Assert.False(s.UsesAcl);
        Assert.Equal(0, s.MaxMemoryBytes);
        Assert.Equal("noeviction", s.Policy);
        // No active "save" line: Redis's built-in schedule.
        Assert.Equal(Persistence.Snapshots, s.Persistence);
        Assert.Equal(RedisSettings.DefaultSaveRules, s.SaveRules);
        Assert.Equal(16, s.Databases);
        Assert.Equal(10000, s.MaxClients);
        Assert.Equal("notice", s.LogLevel);
        Assert.Equal("", s.LogFile);
        Assert.Empty(s.Includes);
    }

    [Fact]
    public void Reads_defaults_from_an_empty_file()
    {
        var s = Read("");
        Assert.Equal(NetworkAccess.Custom, s.Access);
        Assert.True(s.ReachableFromNetwork); // no bind line: Redis listens on every address
        Assert.Equal(6379, s.Port);
        Assert.Equal(16, s.Databases);
        Assert.Equal(Persistence.Snapshots, s.Persistence);
    }

    [Fact]
    public void Unreadable_numbers_fall_back_to_the_defaults()
    {
        var s = Read("port abc\ntimeout -5\ndatabases 0\nmaxclients x\nmaxmemory lots\n");
        Assert.Equal(6379, s.Port);
        Assert.Equal(0, s.IdleTimeoutSeconds);
        Assert.Equal(16, s.Databases);
        Assert.Equal(10000, s.MaxClients);
        Assert.Equal(0, s.MaxMemoryBytes);
        Assert.Equal("lots", s.MaxMemoryText);
    }

    [Theory]
    [InlineData("bind 127.0.0.1", "ThisPcOnly")]
    [InlineData("bind 127.0.0.1 -::1", "ThisPcOnly")]
    [InlineData("bind 127.0.0.1 ::1", "ThisPcOnly")]
    [InlineData("bind * -::*", "AllAddresses")]
    [InlineData("bind 0.0.0.0", "AllAddresses")]
    [InlineData("bind 0.0.0.0 ::", "AllAddresses")]
    [InlineData("bind 127.0.0.1 -::1 192.168.1.20", "ChosenAddresses")]
    [InlineData("bind 192.168.1.20", "Custom")]
    [InlineData("bind ::1", "Custom")]
    [InlineData("bind 127.0.0.1 fe80::1", "Custom")]
    [InlineData("bind localhost", "Custom")]
    public void Classifies_bind(string line, string expected) => Assert.Equal(expected, Read(line + "\n").Access.ToString());

    [Theory]
    [InlineData("bind 127.0.0.1 -::1", false)]
    [InlineData("bind ::1", false)]
    [InlineData("bind 127.0.0.2", false)]
    [InlineData("bind localhost", false)]
    [InlineData("bind 192.168.1.20", true)]
    [InlineData("bind * -::*", true)]
    [InlineData("bind 127.0.0.1 -::1 10.0.0.5", true)]
    [InlineData("port 6379", true)]
    public void Knows_when_the_network_can_reach_Redis(string line, bool reachable) =>
        Assert.Equal(reachable, Read(line + "\n").ReachableFromNetwork);

    [Fact]
    public void Chosen_addresses_are_kept_besides_loopback()
    {
        var s = Read("bind 127.0.0.1 -::1 192.168.1.20 10.0.0.5\n");
        Assert.Equal(["192.168.1.20", "10.0.0.5"], s.ChosenAddresses);
        Assert.Equal(["127.0.0.1", "-::1", "192.168.1.20", "10.0.0.5"], s.BindFor());
    }

    [Fact]
    public void Writes_network_access()
    {
        var (file, s) = Write(RedisConfigFileTests.Stock, x => x.Access = NetworkAccess.AllAddresses);
        Assert.Equal("* -::*", file.Last("bind")!.Value);
        Assert.Equal(NetworkAccess.AllAddresses, s.Access);

        (file, s) = Write(RedisConfigFileTests.Stock, x =>
        {
            x.Access = NetworkAccess.ChosenAddresses;
            x.ChosenAddresses = ["192.168.1.20"];
        });
        Assert.Equal("127.0.0.1 -::1 192.168.1.20", file.Last("bind")!.Value);
        Assert.Equal(["192.168.1.20"], s.ChosenAddresses);
    }

    [Fact]
    public void Custom_bind_is_never_rewritten()
    {
        const string text = "bind 192.168.1.20 10.0.0.1\nport 6379\n";
        var (file, _) = Write(text, x => x.Port = 6380);
        Assert.StartsWith("bind 192.168.1.20 10.0.0.1\n", file.Text);
    }

    [Fact]
    public void Nothing_changed_means_nothing_written()
    {
        var (file, _) = Write(RedisConfigFileTests.Stock, _ => { });
        Assert.Equal(RedisConfigFileTests.Stock, file.Text);
    }

    [Fact]
    public void Writes_only_what_changed()
    {
        var (file, _) = Write(RedisConfigFileTests.Stock, x => x.MaxClients = 500);
        Assert.Equal(RedisConfigFileTests.Stock.Replace("# maxclients 10000\n", "# maxclients 10000\nmaxclients 500\n"), file.Text);
    }

    [Fact]
    public void Port_is_only_written_when_it_belongs_in_the_file()
    {
        var (file, _) = Write(RedisConfigFileTests.Stock, x => x.Port = 6380, writePort: false);
        Assert.Equal("6379", file.Last("port")!.Value);
        (file, _) = Write(RedisConfigFileTests.Stock, x => x.Port = 6380, writePort: true);
        Assert.Equal("6380", file.Last("port")!.Value);
    }

    [Fact]
    public void Writes_and_removes_the_password()
    {
        var (file, s) = Write(RedisConfigFileTests.Stock, x => x.Password = "Abcdefghij-12345");
        Assert.Equal("Abcdefghij-12345", s.Password);
        Assert.Contains("# requirepass foobared\nrequirepass Abcdefghij-12345\n", file.Text);

        var text = file.Text;
        (file, s) = Write(text, x => x.Password = null);
        Assert.Null(s.Password);
        Assert.DoesNotContain("Abcdefghij-12345", file.Text);
    }

    [Fact]
    public void Password_is_left_alone_when_ACL_users_are_used()
    {
        const string text = "user default on >secret ~* +@all\nrequirepass Old-Password-123456\n";
        Assert.True(Read(text).UsesAcl);
        var (file, _) = Write(text, x => x.Password = "New-Password-123456");
        Assert.Equal(text, file.Text);
        Assert.True(Read("aclfile users.acl\n").UsesAcl);
    }

    [Fact]
    public void Empty_requirepass_means_no_password()
    {
        Assert.Null(Read("requirepass \"\"\n").Password);
        Assert.Null(Read("requirepass\n").Password);
    }

    [Fact]
    public void Writes_memory_limit_and_policy()
    {
        var (file, s) = Write(RedisConfigFileTests.Stock, x =>
        {
            x.MaxMemoryBytes = 3L << 30;
            x.Policy = "allkeys-lru";
        });
        Assert.Equal("3gb", file.Last("maxmemory")!.Value);
        Assert.Equal("allkeys-lru", file.Last("maxmemory-policy")!.Value);
        Assert.Equal(3L << 30, s.MaxMemoryBytes);
        Assert.Equal("allkeys-lru", s.Policy);

        (file, s) = Write(file.Text, x => x.MaxMemoryBytes = 0);
        Assert.Equal("0", file.Last("maxmemory")!.Value);
        Assert.Equal(0, s.MaxMemoryBytes);
    }

    [Fact]
    public void Policy_is_read_in_lower_case()
    {
        Assert.Equal("allkeys-lru", Read("maxmemory-policy AllKeys-LRU\n").Policy);
    }

    [Theory]
    [InlineData("save \"\"\nappendonly no\n", "None")]
    [InlineData("save \"\"\nappendonly yes\n", "LogOnly")]
    [InlineData("save 900 1\nappendonly no\n", "Snapshots")]
    [InlineData("save 900 1\nappendonly yes\n", "SnapshotsAndLog")]
    [InlineData("appendonly yes\n", "SnapshotsAndLog")]
    [InlineData("save 900 1\nsave \"\"\n", "None")]
    [InlineData("save \"\"\nsave 900 1\n", "Snapshots")]
    public void Reads_persistence(string text, string expected) => Assert.Equal(expected, Read(text).Persistence.ToString());

    [Fact]
    public void Save_lines_add_up()
    {
        var s = Read("save 900 1\nsave 300 10 60 10000\n");
        Assert.Equal([new SaveRule(900, 1), new SaveRule(300, 10), new SaveRule(60, 10000)], s.SaveRules);
    }

    [Fact]
    public void Writes_persistence()
    {
        var (file, s) = Write(RedisConfigFileTests.Stock, x =>
        {
            x.Persistence = Persistence.None;
            x.SaveRules = [];
        });
        Assert.Equal(Persistence.None, s.Persistence);
        Assert.Equal("no", file.Last("appendonly")!.Value);

        (file, s) = Write(file.Text, x =>
        {
            x.Persistence = Persistence.SnapshotsAndLog;
            x.SaveRules = [.. RedisSettings.DefaultSaveRules];
        });
        Assert.Equal(Persistence.SnapshotsAndLog, s.Persistence);
        Assert.Equal(RedisSettings.DefaultSaveRules, s.SaveRules);
        Assert.Equal("yes", file.Last("appendonly")!.Value);
        Assert.Single(file.All("save"));
    }

    [Fact]
    public void Log_only_persistence_is_kept_as_it_is()
    {
        const string text = "save \"\"\nappendonly yes\n";
        var (file, _) = Write(text, x => x.MaxClients = 100);
        Assert.StartsWith(text, file.Text);
    }

    [Fact]
    public void Writes_general_settings()
    {
        var (_, s) = Write(RedisConfigFileTests.Stock, x =>
        {
            x.Databases = 4;
            x.MaxClients = 1000;
            x.LogLevel = "warning";
            x.IdleTimeoutSeconds = 300;
        });
        Assert.Equal(4, s.Databases);
        Assert.Equal(1000, s.MaxClients);
        Assert.Equal("warning", s.LogLevel);
        Assert.Equal(300, s.IdleTimeoutSeconds);
    }

    [Fact]
    public void Lists_included_files()
    {
        Assert.Equal(["C:\\Redis\\extra.conf", "other.conf"], Read("include \"C:\\\\Redis\\\\extra.conf\"\ninclude other.conf\n").Includes);
    }

    [Fact]
    public void Clone_copies_the_lists()
    {
        var s = Read("bind 127.0.0.1 -::1 10.0.0.1\nsave 900 1\n");
        var copy = s.Clone();
        copy.ChosenAddresses.Add("10.0.0.2");
        copy.SaveRules.Clear();
        Assert.Single(s.ChosenAddresses);
        Assert.Single(s.SaveRules);
    }

    [Theory]
    [InlineData("0", 0L)]
    [InlineData("100", 100L)]
    [InlineData("1k", 1000L)]
    [InlineData("1kb", 1024L)]
    [InlineData("1KB", 1024L)]
    [InlineData("2m", 2_000_000L)]
    [InlineData("2mb", 2L << 20)]
    [InlineData("3g", 3_000_000_000L)]
    [InlineData(" 3gb ", 3L << 30)]
    [InlineData("10b", 10L)]
    public void Parses_memory_sizes(string text, long expected)
    {
        Assert.True(RedisSettings.TryParseMemory(text, out var bytes));
        Assert.Equal(expected, bytes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("gb")]
    [InlineData("1.5gb")]
    [InlineData("-1")]
    [InlineData("1 gb")]
    [InlineData("1tb")]
    [InlineData("99999999999gb")]
    public void Rejects_bad_memory_sizes(string text) => Assert.False(RedisSettings.TryParseMemory(text, out _));

    [Theory]
    [InlineData(1L << 30, "1gb")]
    [InlineData(4L << 30, "4gb")]
    [InlineData(512L << 20, "512mb")]
    [InlineData((1L << 30) + (512L << 20), "1536mb")]
    [InlineData((512L << 20) + 1, "513mb")]
    public void Formats_memory_for_the_file(long bytes, string expected)
    {
        Assert.Equal(expected, RedisSettings.FormatMemory(bytes));
        Assert.True(RedisSettings.TryParseMemory(expected, out var back));
        Assert.True(back >= bytes);
    }

    [Theory]
    [InlineData(0L, "no limit")]
    [InlineData(512L << 20, "512 MB")]
    [InlineData(1L << 30, "1 GB")]
    [InlineData((1L << 30) + (512L << 20), "1.5 GB")]
    public void Describes_memory_for_people(long bytes, string expected) => Assert.Equal(expected, RedisSettings.DescribeMemory(bytes));

    [Theory]
    [InlineData(3600, "1 h")]
    [InlineData(300, "5 min")]
    [InlineData(45, "45 s")]
    public void Describes_seconds(int seconds, string expected) => Assert.Equal(expected, RedisSettings.DescribeSeconds(seconds));

    [Fact]
    public void Describes_save_rules()
    {
        Assert.Equal("after 1 h if at least 1 change; after 1 min if at least 10,000 changes",
            RedisSettings.DescribeSaveRules([new SaveRule(3600, 1), new SaveRule(60, 10000)]));
    }

    [Fact]
    public void Every_offered_policy_and_log_level_has_a_description()
    {
        foreach (var policy in RedisSettings.Policies)
            Assert.NotEqual(policy, RedisSettings.DescribePolicy(policy));
        foreach (var level in RedisSettings.LogLevels)
            Assert.NotEqual(level, RedisSettings.DescribeLogLevel(level));
    }

    [Theory]
    [InlineData("Abcdefghij-12345")]
    [InlineData("abcdefghijklmnop")]
    [InlineData("-_.~!@%*+=:,AAAAAAAA")]
    public void Accepts_good_passwords(string password) => Assert.Null(RedisSettings.CheckPassword(password));

    [Theory]
    [InlineData("short", "at least")]
    [InlineData("Abcdefghij 12345", "space")]
    [InlineData("Abcdefghij#12345", "#")]
    [InlineData("Abcdefghij\"12345", "\"")]
    [InlineData("Abcdefghij$12345", "$")]
    [InlineData("Ábcdefghij-12345", "Á")]
    public void Rejects_bad_passwords(string password, string named) => Assert.Contains(named, RedisSettings.CheckPassword(password));

    [Fact]
    public void Generated_passwords_are_good_and_different()
    {
        var passwords = Enumerable.Range(0, 50).Select(_ => RedisSettings.GeneratePassword()).ToList();
        Assert.All(passwords, p =>
        {
            Assert.Equal(32, p.Length);
            Assert.Null(RedisSettings.CheckPassword(p));
        });
        Assert.Equal(passwords.Count, passwords.Distinct().Count());
    }

    [Fact]
    public void Generated_passwords_need_no_quoting()
    {
        var password = RedisSettings.GeneratePassword();
        Assert.Equal(password, RedisConfigFile.Quote(password));
    }
}

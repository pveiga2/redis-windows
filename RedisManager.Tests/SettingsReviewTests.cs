using System.Text;
using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class SettingsReviewTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private const string Conf =
        "bind 127.0.0.1 -::1\nport 6379\nmaxmemory 1gb\nmaxmemory-policy allkeys-lru\nsave 3600 1 300 100 60 10000\nappendonly no\nrequirepass Current-Password-1\nmaxclients 1000\n";

    private EditorContext Context(string conf = Conf, IReadOnlyList<int>? used = null,
        bool portOnCommandLine = false, ServiceKind kind = ServiceKind.RedisService, int? servicePort = null,
        IReadOnlyList<OtherService>? others = null, ICollection<int>? listening = null, long totalMemory = 16L << 30)
    {
        var service = new RedisServiceInfo
        {
            Name = "Redis",
            Kind = kind,
            ConfigFile = _temp.File("redis.conf"),
            ConfigFileExists = true,
            DataFolder = _temp.Path,
            PortOnCommandLine = portOnCommandLine,
            Port = servicePort ?? 6379,
            Password = "Current-Password-1"
        };
        return EditorContext.Create(service, Encoding.UTF8.GetBytes(conf), others ?? [], listening ?? [], totalMemory, used ?? []);
    }

    private static EditorInput Input(RedisSettings s) => new()
    {
        PasswordOn = s.Password != null,
        PasswordText = s.Password ?? "",
        ConfirmText = s.Password ?? "",
        LimitMemory = s.MaxMemoryBytes > 0
    };

    private static CheckResult Check(EditorContext context, Action<RedisSettings> change, Action<EditorInput>? input = null)
    {
        var s = context.Original.Clone();
        change(s);
        var i = Input(s);
        input?.Invoke(i);
        return SettingsReview.Check(context, s, i);
    }

    [Fact]
    public void Unchanged_settings_pass()
    {
        var result = Check(Context(), _ => { });
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Empty(result.Warnings);
    }

    [Fact]
    public void Port_used_by_another_Redis_service_is_an_error()
    {
        var result = Check(Context(others: [new OtherService("Redis2", 6380, 0)]), s => s.Port = 6380);
        Assert.Contains(result.Errors, e => e.Contains("Redis2"));
    }

    [Fact]
    public void Port_another_program_listens_on_is_an_error()
    {
        var result = Check(Context(listening: [6379, 8080]), s => s.Port = 8080);
        Assert.Contains(result.Errors, e => e.StartsWith("Port 8080: another program"));
    }

    [Fact]
    public void Own_port_being_in_use_is_fine()
    {
        var result = Check(Context(listening: [6379]), s => s.MaxClients = 500);
        Assert.True(result.Ok);
    }

    [Fact]
    public void Port_change_reminds_of_the_website()
    {
        var result = Check(Context(), s => s.Port = 6390);
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("REDIS_PORT to 6390"));
    }

    [Fact]
    public void Network_access_needs_a_password()
    {
        var result = Check(Context(), s =>
        {
            s.Access = NetworkAccess.AllAddresses;
            s.Password = null;
        });
        Assert.Contains(result.Errors, e => e.Contains("needs a password"));
        Assert.Contains(result.Warnings, w => w.Contains("Firewall"));
    }

    [Fact]
    public void Network_choice_needs_an_address()
    {
        var result = Check(Context(), s => s.Access = NetworkAccess.ChosenAddresses, i => i.NetworkWithoutAddress = true);
        Assert.Contains(result.Errors, e => e.Contains("tick at least one address"));
    }

    [Theory]
    [InlineData("", "", "enter a password")]
    [InlineData("short", "short", "at least 16")]
    [InlineData("Good-Password-12345", "Good-Password-1234", "not the same")]
    [InlineData("Bad Password 12345", "Bad Password 12345", "space")]
    public void Password_errors(string password, string confirm, string expected)
    {
        var result = Check(Context(), s => s.Password = password, i =>
        {
            i.PasswordText = password;
            i.ConfirmText = confirm;
        });
        Assert.Contains(result.Errors, e => e.Contains(expected));
    }

    [Fact]
    public void New_password_reminds_of_the_website()
    {
        var result = Check(Context(), s => s.Password = "New-Password-12345");
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("REDIS_PASSWORD"));
    }

    [Fact]
    public void Removing_the_password_warns()
    {
        var result = Check(Context(), s => s.Password = null);
        Assert.Contains(result.Warnings, w => w.Contains("without a password"));
    }

    [Fact]
    public void Weak_existing_password_only_warns()
    {
        var context = Context(Conf.Replace("Current-Password-1", "weak"));
        var result = Check(context, _ => { });
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("weak"));
    }

    [Fact]
    public void Memory_limits()
    {
        Assert.Contains(Check(Context(), s => s.MaxMemoryBytes = 1 << 20).Errors, e => e.Contains("at least 16 MB"));
        Assert.Contains(Check(Context(), s => s.MaxMemoryBytes = 32L << 30).Errors, e => e.Contains("more than this PC has"));
        Assert.Contains(Check(Context(others: [new OtherService("Other", 6380, 8L << 30)]), s => s.MaxMemoryBytes = 6L << 30).Warnings,
            w => w.Contains("All Redis services together"));
        Assert.Contains(Check(Context(), s => s.MaxMemoryBytes = 0).Warnings, w => w.Contains("No memory limit"));
        // Unknown PC memory: no comparison.
        Assert.True(Check(Context(totalMemory: 0), s => s.MaxMemoryBytes = 64L << 30).Ok);
    }

    [Fact]
    public void Too_few_databases_for_the_data()
    {
        var result = Check(Context(used: [0, 5]), s => s.Databases = 4);
        Assert.Contains(result.Errors, e => e.Contains("database 5 holds data"));
        Assert.True(Check(Context(used: [0, 5]), s => s.Databases = 6).Ok);
    }

    [Fact]
    public void Fewer_databases_while_Redis_is_not_answering_warns()
    {
        var context = Context();
        context.UsedDatabases = null;
        var result = Check(context, s => s.Databases = 4);
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("can't check which databases"));
    }

    [Fact]
    public void Too_many_clients()
    {
        Assert.Contains(Check(Context(), s => s.MaxClients = 5000).Errors, e => e.StartsWith("Clients"));
    }

    [Fact]
    public void Includes_warn()
    {
        Assert.Contains(Check(Context(Conf + "include extra.conf\n"), _ => { }).Warnings, w => w.Contains("extra.conf"));
    }

    [Fact]
    public void File_Redis_cannot_read_is_an_error()
    {
        var result = Check(Context(Conf + "logfile \"C:\\Redis\\log.txt\n"), _ => { });
        Assert.Contains(result.Errors, e => e.Contains("line 9: logfile"));
    }

    [Fact]
    public void Turning_saving_off_warns_and_puts_dump_rdb_aside()
    {
        var context = Context();
        var s = context.Original.Clone();
        s.Persistence = Persistence.None;
        s.SaveRules = [];
        var result = SettingsReview.Check(context, s, Input(s));
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("dump.rdb is put aside"));

        var plan = SettingsReview.Plan(context, s);
        Assert.Equal([_temp.File("dump.rdb")], plan.SetAside);
        Assert.True(plan.NeedsStopFirst);
        Assert.Contains(plan.Changes, c => c.Setting == "Saving data" && c.NeedsStopFirst);
        Assert.Contains("save \"\"", Encoding.UTF8.GetString(plan.NewBytes));
    }

    [Fact]
    public void Custom_snapshot_file_name_is_put_aside()
    {
        var context = Context(Conf + "dbfilename cache.rdb\n");
        var s = context.Original.Clone();
        s.Persistence = Persistence.None;
        Assert.Equal([_temp.File("cache.rdb")], SettingsReview.Plan(context, s).SetAside);
    }

    private static RedisSettings WithLog(EditorContext context)
    {
        var s = context.Original.Clone();
        s.Persistence = Persistence.SnapshotsAndLog;
        return s;
    }

    [Fact]
    public void Change_log_is_started_from_a_fresh_dump()
    {
        var context = Context(used: [0]);
        var s = WithLog(context);
        var result = SettingsReview.Check(context, s, Input(s));
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("fresh dump.rdb"));
        var plan = SettingsReview.Plan(context, s);
        var seed = Assert.IsType<AppendOnlySeed>(plan.SeedAppendOnly);
        Assert.Equal(_temp.File("dump.rdb"), seed.Snapshot);
        Assert.Equal(_temp.File("appendonlydir"), seed.Folder);
        Assert.Equal("appendonly.aof", seed.FileName);
        Assert.Equal([_temp.File("appendonlydir")], plan.SetAside);
        Assert.False(plan.SaveMustSucceed);
        Assert.False(plan.MayStartEmpty);
        Assert.True(plan.NeedsStopFirst);
        Assert.Contains(plan.Changes, c => c.NeedsStopFirst);
        Assert.Contains("appendonly yes", Encoding.UTF8.GetString(plan.NewBytes));
    }

    [Fact]
    public void Change_log_uses_the_file_names_from_redis_conf()
    {
        var context = Context(Conf + "dbfilename data.rdb\nappenddirname aof\nappendfilename \"log.aof\"\n");
        var seed = SettingsReview.Plan(context, WithLog(context)).SeedAppendOnly!;
        Assert.Equal(_temp.File("data.rdb"), seed.Snapshot);
        Assert.Equal(_temp.File("aof"), seed.Folder);
        Assert.Equal("log.aof.1.base.rdb", seed.BaseFileName);
        Assert.Equal("file log.aof.1.base.rdb seq 1 type b\n", seed.Manifest);
    }

    [Fact]
    public void Without_a_snapshot_schedule_the_save_before_the_stop_must_work()
    {
        var context = Context(Conf.Replace("save 3600 1 300 100 60 10000", "save \"\""));
        var plan = SettingsReview.Plan(context, WithLog(context));
        Assert.True(plan.SaveMustSucceed);
    }

    [Fact]
    public void Change_log_needs_a_known_data_folder()
    {
        var context = Context();
        context.Service.DataFolder = null;
        var s = WithLog(context);
        Assert.Contains(SettingsReview.Check(context, s, Input(s)).Errors, e => e.Contains("data folder") && e.Contains("start empty"));
        Assert.Null(SettingsReview.Plan(context, s).SeedAppendOnly);
    }

    [Fact]
    public void Change_log_already_on_needs_no_seed()
    {
        var context = Context(Conf.Replace("appendonly no", "appendonly yes"), used: [0]);
        var s = context.Original.Clone();
        s.MaxClients = 50;
        Assert.True(SettingsReview.Check(context, s, Input(s)).Ok);
        var plan = SettingsReview.Plan(context, s);
        Assert.Null(plan.SeedAppendOnly);
        Assert.Empty(plan.SetAside);
    }

    [Fact]
    public void Turning_saving_off_lets_Redis_start_empty_and_puts_the_dump_aside()
    {
        var context = Context(used: [0]);
        var s = context.Original.Clone();
        s.Persistence = Persistence.None;
        Assert.Contains(SettingsReview.Check(context, s, Input(s)).Warnings, w => w.Contains("starts empty"));
        var plan = SettingsReview.Plan(context, s);
        Assert.True(plan.MayStartEmpty);
        Assert.Null(plan.SeedAppendOnly);
        Assert.Equal([_temp.File("dump.rdb")], plan.SetAside);
        Assert.True(plan.NeedsStopFirst);
    }

    [Theory]
    [InlineData(80, "below 1024")]
    [InlineData(1023, "below 1024")]
    [InlineData(1024, null)]
    [InlineData(6379, null)]
    [InlineData(49151, null)]
    [InlineData(49152, "at random")]
    [InlineData(65535, "at random")]
    public void Port_warning(int port, string? expected)
    {
        var warning = SettingsReview.PortWarning(port);
        if (expected == null)
            Assert.Null(warning);
        else
            Assert.Contains(expected, warning);
    }

    [Fact]
    public void Port_80_is_allowed_with_a_warning()
    {
        var context = Context();
        var s = context.Original.Clone();
        s.Port = 80;
        var result = SettingsReview.Check(context, s, Input(s));
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("Port 80 is below 1024"));
    }

    [Fact]
    public void Lists_the_changes_for_the_review()
    {
        var context = Context();
        var s = context.Original.Clone();
        s.Port = 6390;
        s.Password = "Another-Password-1";
        s.MaxClients = 500;
        var changes = SettingsReview.Changes(context, context.Original, s);
        Assert.Equal(["Port", "Password", "Clients at most"], changes.Select(c => c.Setting));
        Assert.True(changes[0].NeedsStopFirst);
        Assert.Equal("changed", changes[1].After);
        Assert.False(changes[2].NeedsStopFirst);
        Assert.Empty(SettingsReview.Changes(context, context.Original, context.Original.Clone()));
    }

    [Fact]
    public void Port_in_the_file()
    {
        var context = Context();
        var s = context.Original.Clone();
        s.Port = 6390;
        var plan = SettingsReview.Plan(context, s);
        Assert.Contains("port 6390", Encoding.UTF8.GetString(plan.NewBytes));
        Assert.Null(plan.NewCommandLinePort);
        Assert.Equal(6390, plan.NewPort);
        Assert.Equal("Current-Password-1", plan.NewPassword);
        Assert.Equal("127.0.0.1", plan.NewHost);
    }

    [Fact]
    public void Port_on_the_RedisService_command_line()
    {
        var context = Context(portOnCommandLine: true, servicePort: 6385);
        Assert.Equal(6385, context.CurrentPort);
        var s = context.Original.Clone();
        s.Port = 6390;
        var plan = SettingsReview.Plan(context, s);
        Assert.Contains("port 6379", Encoding.UTF8.GetString(plan.NewBytes));
        Assert.Equal(6390, plan.NewCommandLinePort);
        Assert.Equal(6390, plan.NewPort);
    }

    [Fact]
    public void Port_fixed_by_another_wrapper()
    {
        var context = Context(portOnCommandLine: true, servicePort: 6385, kind: ServiceKind.WinSW);
        Assert.Equal(PortMode.Fixed, context.PortMode);
        var s = context.Original.Clone();
        s.MaxClients = 50;
        var plan = SettingsReview.Plan(context, s);
        Assert.Null(plan.NewCommandLinePort);
        Assert.Equal(6385, plan.NewPort);
        Assert.DoesNotContain(plan.Changes, c => c.Setting == "Port");
    }

    [Fact]
    public void Restoring_a_backup()
    {
        var context = Context();
        var backup = Encoding.UTF8.GetBytes(Conf.Replace("maxmemory 1gb", "maxmemory 2gb"));
        var plan = SettingsReview.RestorePlan(context, backup, "redis.conf.2026-12-01_100000.bak", new DateTime(2026, 12, 1, 10, 0, 0));
        Assert.Equal(backup, plan.NewBytes);
        Assert.Equal("redis.conf.2026-12-01_100000.bak", plan.RestoredFrom);
        Assert.Contains(plan.Changes, c => c.Setting == "Memory limit" && c.After == "2 GB");
        Assert.Contains(plan.Changes, c => c.Setting == "Whole file" && c.After == "backup of 2026-12-01 10:00:00");
        Assert.True(plan.NeedsStopFirst);
    }

    [Fact]
    public void Restoring_a_backup_keeps_the_command_line_port()
    {
        var context = Context(portOnCommandLine: true, servicePort: 6385);
        var plan = SettingsReview.RestorePlan(context, Encoding.UTF8.GetBytes(Conf.Replace("port 6379", "port 7000")), "b", DateTime.Now);
        Assert.Equal(6385, plan.NewPort);
        Assert.DoesNotContain(plan.Changes, c => c.Setting == "Port");
    }

    [Fact]
    public void Restoring_a_backup_with_the_change_log_on_starts_it_from_the_dump()
    {
        var context = Context(used: [0]);
        var plan = SettingsReview.RestorePlan(context, Encoding.UTF8.GetBytes(Conf.Replace("appendonly no", "appendonly yes")), "b", DateTime.Now);
        Assert.NotNull(plan.SeedAppendOnly);
        Assert.True(plan.NeedsStopFirst);
    }

    [Theory]
    [InlineData(new[] { "127.0.0.1", "-::1" }, "127.0.0.1")]
    [InlineData(new[] { "*", "-::*" }, "127.0.0.1")]
    [InlineData(new[] { "0.0.0.0" }, "127.0.0.1")]
    [InlineData(new[] { "192.168.1.20", "127.0.0.2" }, "127.0.0.2")]
    [InlineData(new[] { "192.168.1.20" }, "192.168.1.20")]
    [InlineData(new string[0], "127.0.0.1")]
    public void Connect_host(string[] bind, string expected) => Assert.Equal(expected, SettingsReview.ConnectHost(bind));

    [Fact]
    public void Other_service_memory_limits_are_read_from_their_files()
    {
        var other = _temp.Write("other.conf", "maxmemory 2gb\n");
        Assert.Equal(2L << 30, OtherService.From(new RedisServiceInfo { Name = "x", ConfigFile = other }).MemoryLimit);
        Assert.Equal(-1, OtherService.From(new RedisServiceInfo { Name = "x", ConfigFile = _temp.File("missing.conf") }).MemoryLimit);
        Assert.Equal(-1, OtherService.From(new RedisServiceInfo { Name = "x" }).MemoryLimit);
    }

    [Fact]
    public void Unknown_data_folder_means_nothing_to_put_aside()
    {
        var context = Context();
        context.Service.DataFolder = null;
        var s = context.Original.Clone();
        s.Persistence = Persistence.None;
        Assert.Empty(SettingsReview.Plan(context, s).SetAside);
    }
}

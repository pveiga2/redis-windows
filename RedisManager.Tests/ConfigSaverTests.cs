using System.ServiceProcess;
using System.Text;
using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class ConfigSaverTests : IDisposable
{
    private const string OldText = "port 6379\nmaxclients 100\n";
    private const string NewText = "port 6379\nmaxclients 200\n";

    private readonly TempFolder _temp = new();
    private readonly FakeServiceControl _control = new();
    private readonly string _config;
    private readonly IProgress<string> _progress = new Progress<string>();

    public ConfigSaverTests() => _config = _temp.Write("redis.conf", OldText);

    public void Dispose() => _temp.Dispose();

    private SavePlan Plan(string newText = NewText, bool restart = true, bool stopFirst = false) => new()
    {
        Service = new RedisServiceInfo
        {
            Name = "Redis",
            ConfigFile = _config,
            ConfigFileExists = true,
            DataFolder = _temp.Path,
            Port = 6379,
            ImagePath = "\"C:\\Redis\\RedisService.exe\" run --service-name Redis --port 6379 --dir C:\\Data",
            Description = "Redis in-memory data store, port 6379"
        },
        ConfigFile = _config,
        OriginalBytes = Encoding.UTF8.GetBytes(OldText),
        NewBytes = Encoding.UTF8.GetBytes(newText),
        Changes = [new SettingChange("Clients at most", "100", "200", stopFirst)],
        Restart = restart,
        NewPort = 6379
    };

    private string ConfigText => File.ReadAllText(_config);
    private List<ConfigSaver.Backup> Backups => ConfigSaver.ListBackups(_config);

    private OperationFailedException Fails(SavePlan plan) =>
        Assert.Throws<OperationFailedException>(() => ConfigSaver.Apply(plan, _progress, _control));

    [Fact]
    public void Saves_with_restart()
    {
        var result = ConfigSaver.Apply(Plan(), _progress, _control);
        Assert.Contains("restarted", result.Message);
        Assert.Equal(NewText, ConfigText);
        Assert.Equal(["stop", "start 127.0.0.1:6379"], _control.Calls);
        var backup = Assert.Single(Backups);
        Assert.Equal(OldText, File.ReadAllText(backup.Path));
        Assert.Contains(backup.Path, result.Details);
        Assert.False(File.Exists(_config + ".saving"));
    }

    [Fact]
    public void Saves_without_restart()
    {
        var result = ConfigSaver.Apply(Plan(restart: false), _progress, _control);
        Assert.Contains("until the service is restarted", result.Message);
        Assert.Equal(NewText, ConfigText);
        Assert.Empty(_control.Calls);
    }

    [Fact]
    public void Saves_while_stopped_and_starts_when_asked()
    {
        _control.State = ServiceControllerStatus.Stopped;
        ConfigSaver.Apply(Plan(), _progress, _control);
        Assert.Equal(["start 127.0.0.1:6379"], _control.Calls);
        Assert.Equal(NewText, ConfigText);
    }

    [Fact]
    public void Refuses_when_the_file_was_changed_meanwhile()
    {
        File.WriteAllText(_config, "port 6380\n");
        var ex = Fails(Plan());
        Assert.StartsWith("Nothing was changed", ex.Message);
        Assert.Equal("port 6380\n", ConfigText);
        Assert.Empty(_control.Calls);
        Assert.Empty(Backups);
    }

    [Theory]
    [InlineData(ServiceControllerStatus.StartPending, "starting")]
    [InlineData(ServiceControllerStatus.StopPending, "stopping")]
    [InlineData(ServiceControllerStatus.Paused, "paused")]
    public void Refuses_while_the_service_is_busy(ServiceControllerStatus state, string word)
    {
        _control.State = state;
        var ex = Fails(Plan());
        Assert.StartsWith("Nothing was changed", ex.Message);
        Assert.Contains(word, ex.Message);
        Assert.Equal(OldText, ConfigText);
        Assert.Empty(_control.Calls);
    }

    [Fact]
    public void Refuses_when_the_service_is_gone()
    {
        _control.State = null;
        Assert.Contains("does not exist", Fails(Plan()).Message);
        Assert.Equal(OldText, ConfigText);
    }

    [Fact]
    public void Refuses_a_change_that_needs_a_restart_without_one()
    {
        var ex = Fails(Plan(restart: false, stopFirst: true));
        Assert.StartsWith("Nothing was changed", ex.Message);
        Assert.Equal(OldText, ConfigText);
    }

    [Fact]
    public void Stop_failure_changes_nothing()
    {
        _control.StopFails = new OperationFailedException("Redis has not stopped after 90 s.");
        var ex = Fails(Plan());
        Assert.StartsWith("Nothing was changed, because Redis did not stop", ex.Message);
        Assert.Contains("90 s", ex.Message);
        Assert.Equal(OldText, ConfigText);
        Assert.Empty(Backups);
    }

    [Fact]
    public void Backup_failure_starts_Redis_again()
    {
        _control.CopyPermissionsFails = new UnauthorizedAccessException("Access denied");
        var ex = Fails(Plan());
        Assert.StartsWith("Nothing was changed: the backup of redis.conf could not be made", ex.Message);
        Assert.Contains("started again", ex.Message);
        Assert.Equal(OldText, ConfigText);
        Assert.Equal(["stop", "start 127.0.0.1:6379"], _control.Calls);
    }

    [Fact]
    public void Failed_start_puts_the_previous_file_back_and_starts_Redis_with_it()
    {
        var seen = new List<string>();
        var starts = 0;
        _control.OnStart = _ =>
        {
            seen.Add(ConfigText);
            if (starts++ == 0)
                throw new OperationFailedException("Redis stopped while starting (service exit code 1).", "see the log");
            return new OperationResult("started");
        };
        var plan = Plan();
        plan.NewPort = 6390;
        plan.NewHost = "127.0.0.1";
        var ex = Fails(plan);

        Assert.StartsWith("Redis did not start with the new settings, so they were undone. Redis is running again with the previous settings.", ex.Message);
        Assert.Contains("exit code 1", ex.Details);
        Assert.Contains("see the log", ex.Details);
        Assert.Equal([NewText, OldText], seen);
        Assert.Equal(OldText, ConfigText);
        Assert.Equal(["stop", "start 127.0.0.1:6390", "start 127.0.0.1:6379"], _control.Calls);
        Assert.Single(Backups);
    }

    [Fact]
    public void Failed_start_of_a_stopped_service_leaves_it_stopped_with_the_previous_file()
    {
        _control.State = ServiceControllerStatus.Stopped;
        _control.OnStart = _ =>
        {
            _control.State = ServiceControllerStatus.Stopped;
            throw new OperationFailedException("Redis stopped while starting.");
        };
        var ex = Fails(Plan());
        Assert.Contains("Redis is stopped, with the previous settings.", ex.Message);
        Assert.Equal(OldText, ConfigText);
    }

    [Fact]
    public void Start_warning_counts_as_failure()
    {
        var starts = 0;
        _control.OnStart = _ => starts++ == 0
            ? new OperationResult("started", "The service is running, but Redis does not answer.")
            : new OperationResult("started");
        var ex = Fails(Plan());
        Assert.Contains("undone", ex.Message);
        Assert.Contains("does not answer", ex.Details);
        Assert.Equal(OldText, ConfigText);
        Assert.Equal(["stop", "start 127.0.0.1:6379", "stop", "start 127.0.0.1:6379"], _control.Calls);
    }

    [Fact]
    public void Says_so_plainly_when_the_previous_file_cannot_be_put_back()
    {
        _control.OnStart = _ =>
        {
            // Something replaced redis.conf by a folder: nothing can be written there.
            File.Delete(_config);
            Directory.CreateDirectory(_config);
            throw new OperationFailedException("Redis stopped while starting.");
        };
        var ex = Fails(Plan());
        Assert.Contains("could NOT be put back", ex.Message);
        Assert.Contains("Copy the backup", ex.Message);
        Assert.Contains(Backups[0].Path, ex.Message);
        Assert.DoesNotContain("undone", ex.Message);
        // Not started again: it would run with the unknown file.
        Assert.Equal(["stop", "start 127.0.0.1:6379"], _control.Calls);
    }

    [Fact]
    public void Changes_the_port_on_the_command_line_and_back_if_Redis_does_not_start()
    {
        var plan = Plan();
        plan.NewCommandLinePort = 6390;
        plan.NewPort = 6390;
        var starts = 0;
        _control.OnStart = _ => starts++ == 0 ? throw new OperationFailedException("no") : new OperationResult("started");
        Fails(plan);
        Assert.Equal(plan.Service.ImagePath, _control.CommandLine);
        Assert.Contains(_control.Calls, c => c.Contains("--port 6390"));
    }

    [Fact]
    public void Failed_command_line_change_puts_the_file_back()
    {
        var plan = Plan();
        plan.NewCommandLinePort = 6390;
        _control.SetCommandLineFails = new OperationFailedException("Cannot change the command line of Redis: Access is denied.");
        var ex = Fails(plan);
        Assert.Contains("Nothing was changed", ex.Message);
        Assert.Equal(OldText, ConfigText);
        Assert.Equal("start 127.0.0.1:6379", _control.Calls.Last());
    }

    [Fact]
    public void Puts_old_data_files_aside_and_back()
    {
        var dump = _temp.Write("dump.rdb", "old data");
        var plan = Plan();
        plan.SetAside = [dump, _temp.File("not-there.rdb")];
        var dumpDuringStart = new List<bool>();
        _control.OnStart = _ => { dumpDuringStart.Add(File.Exists(dump)); return new OperationResult("started"); };

        var result = ConfigSaver.Apply(plan, _progress, _control);
        Assert.Equal([false], dumpDuringStart);
        var aside = Assert.Single(Directory.GetFiles(_temp.Path, "dump.rdb.*.old"));
        Assert.Equal("old data", File.ReadAllText(aside));
        Assert.Contains(aside, result.Details);
    }

    [Fact]
    public void Old_data_files_come_back_when_the_change_is_undone()
    {
        var dump = _temp.Write("dump.rdb", "old data");
        var folder = _temp.File("appendonlydir");
        Directory.CreateDirectory(folder);
        var plan = Plan();
        plan.SetAside = [dump, folder];
        var starts = 0;
        _control.OnStart = _ => starts++ == 0 ? throw new OperationFailedException("no") : new OperationResult("started");
        Fails(plan);
        Assert.Equal("old data", File.ReadAllText(dump));
        Assert.True(Directory.Exists(folder));
        Assert.Empty(Directory.GetFileSystemEntries(_temp.Path, "*.old"));
    }

    [Fact]
    public void Data_file_written_again_meanwhile_is_not_overwritten()
    {
        var dump = _temp.Write("dump.rdb", "old data");
        var plan = Plan();
        plan.SetAside = [dump];
        var starts = 0;
        _control.OnStart = _ =>
        {
            if (starts++ > 0)
                return new OperationResult("started");
            File.WriteAllText(dump, "new data");
            throw new OperationFailedException("no");
        };
        var ex = Fails(plan);
        Assert.Equal("new data", File.ReadAllText(dump));
        Assert.Contains("stays at", ex.Details);
        Assert.Single(Directory.GetFiles(_temp.Path, "dump.rdb.*.old"));
    }

    [Fact]
    public void Turns_the_change_log_on_while_Redis_runs_before_stopping()
    {
        var plan = Plan();
        plan.TurnOnAppendOnlyLive = true;
        ConfigSaver.Apply(plan, _progress, _control);
        Assert.Equal(["appendonly on", "stop", "start 127.0.0.1:6379"], _control.Calls);
    }

    [Fact]
    public void Failed_change_log_switch_changes_nothing()
    {
        var plan = Plan();
        plan.TurnOnAppendOnlyLive = true;
        _control.TurnOnAppendOnlyFails = new OperationFailedException("Redis could not write the change log (status: err).");
        var ex = Fails(plan);
        Assert.StartsWith("Nothing was changed: Redis could not write the change log", ex.Message);
        Assert.Equal(["appendonly on", "appendonly off"], _control.Calls);
        Assert.Equal(OldText, ConfigText);
    }

    [Fact]
    public void Change_log_switch_needs_a_running_Redis()
    {
        _control.State = ServiceControllerStatus.Stopped;
        var plan = Plan();
        plan.TurnOnAppendOnlyLive = true;
        Assert.Contains("must be running", Fails(plan).Message);
        Assert.Equal(OldText, ConfigText);
    }

    [Fact]
    public void Change_log_switch_is_undone_when_the_stop_fails()
    {
        var plan = Plan();
        plan.TurnOnAppendOnlyLive = true;
        _control.StopFails = new OperationFailedException("did not stop");
        Fails(plan);
        Assert.Equal(["appendonly on", "stop", "appendonly off"], _control.Calls);
    }

    [Fact]
    public void Keeps_the_newest_backups()
    {
        for (var i = 0; i < ConfigSaver.BackupsKept + 5; i++)
            File.WriteAllText($"{_config}.2026-01-{i + 1:00}_120000.bak", i.ToString());
        File.WriteAllText(_config + ".unrelated.bak", "x");
        ConfigSaver.PruneBackups(_config);
        var backups = Backups;
        Assert.Equal(ConfigSaver.BackupsKept, backups.Count);
        Assert.Equal(new DateTime(2026, 1, 25, 12, 0, 0), backups[0].Time);
        Assert.Equal(new DateTime(2026, 1, 6, 12, 0, 0), backups[^1].Time);
        Assert.True(File.Exists(_config + ".unrelated.bak"));
    }

    [Fact]
    public void Backups_made_in_the_same_second_get_their_own_names()
    {
        var a = ConfigSaver.CreateBackup(_config, _control);
        var b = ConfigSaver.CreateBackup(_config, _control);
        Assert.NotEqual(a, b);
        Assert.Equal(2, Backups.Count);
    }

    [Fact]
    public void Write_keeps_no_temporary_file()
    {
        ConfigSaver.WriteKeepingPermissions(_config, Encoding.UTF8.GetBytes("x"));
        Assert.Equal("x", ConfigText);
        Assert.Single(Directory.GetFiles(_temp.Path));
    }

    [Theory]
    [InlineData("\"C:\\Redis\\RedisService.exe\" run --port 6379 --dir C:\\Data", "\"C:\\Redis\\RedisService.exe\" run --port 6390 --dir C:\\Data")]
    [InlineData("RedisService.exe run --port 6379", "RedisService.exe run --port 6390")]
    [InlineData("RedisService.exe run --port   6379", "RedisService.exe run --port   6390")]
    [InlineData("RedisService.exe run --service-name x--port 6379", null)]
    [InlineData("RedisService.exe run", null)]
    public void Changes_the_port_in_a_command_line(string commandLine, string? expected) =>
        Assert.Equal(expected, ConfigSaver.WithPort(commandLine, 6390));

    [Fact]
    public void Also_changes_the_port_in_the_description()
    {
        var plan = Plan();
        ConfigSaver.ChangeCommandLinePort(plan.Service, 6390, _control);
        Assert.Contains("--port 6390", _control.CommandLine);
    }

    [Fact]
    public void Log_tail_shows_the_newest_log()
    {
        var logs = _temp.File("logs");
        Directory.CreateDirectory(logs);
        File.WriteAllText(Path.Combine(logs, "Redis.out.log"), string.Join("\n", Enumerable.Range(1, 50).Select(i => $"line {i}")));
        var tail = ConfigSaver.LogTail(new RedisServiceInfo { LogFolder = logs }, lines: 3);
        Assert.NotNull(tail);
        Assert.EndsWith("line 48\r\nline 49\r\nline 50", tail);
        Assert.Null(ConfigSaver.LogTail(new RedisServiceInfo { LogFolder = _temp.File("none") }));
    }
}

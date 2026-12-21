using RedisManager.Services;
using Xunit;

namespace RedisManager.Tests;

public class InstallCheckTests : IDisposable
{
    private readonly TempFolder _temp = new();

    public void Dispose() => _temp.Dispose();

    private InstallContext Context(IReadOnlyList<RedisServiceInfo>? services = null, ICollection<int>? listening = null, bool template = true)
    {
        var program = _temp.File("program");
        Directory.CreateDirectory(program);
        return new InstallContext
        {
            ProgramFolder = program,
            RedisServiceExeExists = true,
            ServiceNames = ["Spooler", "Redis"],
            RedisServices = services ?? [],
            ListeningPorts = listening ?? [],
            Template = template ? _temp.Write("program-redis.conf", "port 6379\n") : null
        };
    }

    private InstallRequest Request(Action<InstallRequest>? change = null)
    {
        var request = new InstallRequest
        {
            ServiceName = "Redis6380",
            DisplayName = "Redis 6380",
            Port = 6380,
            ConfigFile = _temp.File(Path.Combine("Redis6380", "redis.conf")),
            DataFolder = _temp.File(Path.Combine("Redis6380", "data")),
            LogFolder = _temp.File(Path.Combine("Redis6380", "logs"))
        };
        change?.Invoke(request);
        return request;
    }

    private CheckResult Check(InstallRequest request, InstallContext context) => InstallCheck.Check(request, context, out _);

    [Fact]
    public void Good_request_passes()
    {
        var result = InstallCheck.Check(Request(), Context(), out var note);
        Assert.True(result.Ok, string.Join("; ", result.Errors));
        Assert.Empty(result.Warnings);
        Assert.StartsWith("Will be created as a copy of", note);
    }

    [Fact]
    public void Program_folder_that_install_can_not_open_up_is_a_warning()
    {
        var root = Path.GetPathRoot(_temp.Path)!;
        var permissions = new FakePermissions();
        permissions.Set(root);
        var context = Context();
        context.ProgramFolderProblem = ServiceAccess.ProgramFolderProblem(root, null, "Redis6380", permissions);
        Assert.Contains("the service would not start", Assert.Single(Check(Request(), context).Warnings));

        // What install grants by itself needs no warning.
        permissions.Set(context.ProgramFolder);
        context.ProgramFolderProblem = ServiceAccess.ProgramFolderProblem(context.ProgramFolder, null, "Redis6380", permissions);
        Assert.NotNull(context.ProgramFolderProblem);
        Assert.Empty(Check(Request(), context).Warnings);
    }

    [Theory]
    [InlineData("", "Enter a service name")]
    [InlineData(" Redis", "start or end with a space")]
    [InlineData("Redis/1", "can't contain")]
    [InlineData("Redis\\1", "can't contain")]
    [InlineData("Re'dis", "can't contain")]
    [InlineData("redis", "already exists")]
    [InlineData("SPOOLER", "already exists")]
    public void Service_name(string name, string expected) =>
        Assert.Contains(Check(Request(r => r.ServiceName = name), Context()).Errors, e => e.Contains(expected));

    [Fact]
    public void Long_service_name() =>
        Assert.NotNull(InstallCheck.ValidateServiceName(new string('a', 81)));

    [Fact]
    public void Display_name_is_needed() =>
        Assert.Contains(Check(Request(r => r.DisplayName = ""), Context()).Errors, e => e.Contains("display name"));

    [Fact]
    public void Port_of_another_Redis_service() =>
        Assert.Contains(Check(Request(), Context(services: [new RedisServiceInfo { Name = "Redis", Port = 6380 }])).Errors, e => e.Contains("\"Redis\""));

    [Fact]
    public void Well_known_port_is_allowed_with_a_warning()
    {
        var result = Check(Request(r => r.Port = 443), Context());
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("Port 443 is below 1024"));
    }

    [Fact]
    public void Port_another_program_listens_on() =>
        Assert.Contains(Check(Request(), Context(listening: [6380])).Errors, e => e.Contains("another program"));

    [Fact]
    public void RedisService_exe_must_be_there()
    {
        var context = Context();
        context.RedisServiceExeExists = false;
        Assert.Contains(Check(Request(), context).Errors, e => e.Contains("RedisService.exe"));
    }

    [Fact]
    public void Relative_paths_are_refused()
    {
        var result = Check(Request(r =>
        {
            r.ConfigFile = "redis.conf";
            r.DataFolder = "";
        }), Context());
        Assert.Contains(result.Errors, e => e.Contains("full path of the config file"));
        Assert.Contains(result.Errors, e => e.Contains("Enter the data folder"));
    }

    [Fact]
    public void Existing_config_file_is_used_as_it_is()
    {
        var config = _temp.Write("existing.conf", "port 6379\n");
        var result = InstallCheck.Check(Request(r => r.ConfigFile = config), Context(), out var note);
        Assert.True(result.Ok);
        Assert.Equal("This file exists and is used as it is.", note);
    }

    [Fact]
    public void Config_file_Redis_cannot_read_is_refused()
    {
        var config = _temp.Write("broken.conf", "port 6379\ndir \"C:\\Redis\\data\n");
        Assert.Contains(Check(Request(r => r.ConfigFile = config), Context()).Errors, e => e.Contains("line 2"));
    }

    [Fact]
    public void Config_file_shared_with_another_service_warns()
    {
        var config = _temp.Write("shared.conf", "port 6379\n");
        var result = Check(Request(r => r.ConfigFile = config), Context(services: [new RedisServiceInfo { Name = "Redis", Port = 6379, ConfigFile = config }]));
        Assert.True(result.Ok);
        Assert.Contains(result.Warnings, w => w.Contains("same config file"));
    }

    [Fact]
    public void Config_path_that_is_a_folder()
    {
        Assert.Contains(Check(Request(r => r.ConfigFile = _temp.Path), Context()).Errors, e => e.Contains("is a folder"));
    }

    [Fact]
    public void Missing_config_without_a_template()
    {
        Assert.Contains(Check(Request(), Context(template: false)).Errors, e => e.Contains("no redis.conf"));
    }

    [Fact]
    public void Data_folder_rules()
    {
        var context = Context();
        Assert.Contains(Check(Request(r => r.DataFolder = context.ProgramFolder), context).Errors, e => e.Contains("other than the program folder"));

        var shared = _temp.File("shared-data");
        Assert.Contains(Check(Request(r => r.DataFolder = shared), Context(services: [new RedisServiceInfo { Name = "Redis", Port = 6379, DataFolder = shared }])).Errors,
            e => e.Contains("must not share a data folder"));

        var used = _temp.File("used-data");
        Directory.CreateDirectory(used);
        File.WriteAllText(Path.Combine(used, "dump.rdb"), "x");
        Assert.Contains(Check(Request(r => r.DataFolder = used), Context()).Warnings, w => w.Contains("already has files"));
    }

    [Fact]
    public void Log_folder_rules()
    {
        var context = Context();
        Assert.Contains(Check(Request(r => r.LogFolder = context.ProgramFolder), context).Errors, e => e.Contains("log folder other than the program folder"));
        Assert.True(Check(Request(r => r.LogFolder = null), context).Ok);
    }

    [Fact]
    public void Local_System_warns() =>
        Assert.Contains(Check(Request(r => r.Account = "LocalSystem"), Context()).Warnings, w => w.Contains("Local System"));

    [Fact]
    public void Install_arguments()
    {
        var args = InstallCheck.Arguments(new InstallRequest
        {
            ServiceName = "Redis6380",
            DisplayName = "Redis 6380",
            Port = 6380,
            ConfigFile = "C:\\ProgramData\\Redis\\Redis6380\\redis.conf",
            DataFolder = "C:\\ProgramData\\Redis\\Redis6380\\data",
            LogFolder = "C:\\ProgramData\\Redis\\Redis6380\\logs",
            StartMode = StartMode.AutomaticDelayed,
            Account = "LocalService"
        });
        Assert.Equal(
        [
            "install", "--service-name", "Redis6380", "--display-name", "Redis 6380",
            "--description", "Redis in-memory data store, port 6380",
            "-c", "C:\\ProgramData\\Redis\\Redis6380\\redis.conf", "--port", "6380",
            "--dir", "C:\\ProgramData\\Redis\\Redis6380\\data", "--start-mode", "delayed-auto",
            "--log-dir", "C:\\ProgramData\\Redis\\Redis6380\\logs", "--account", "LocalService"
        ], args);
    }

    [Theory]
    [InlineData("Automatic", "auto")]
    [InlineData("AutomaticDelayed", "delayed-auto")]
    [InlineData("Manual", "manual")]
    [InlineData("Disabled", "disabled")]
    public void Start_mode_arguments(string mode, string expected) =>
        Assert.Equal(expected, InstallCheck.StartModeArgument(Enum.Parse<StartMode>(mode)));

    [Fact]
    public void Virtual_account_and_no_log_folder_add_no_arguments()
    {
        var args = InstallCheck.Arguments(new InstallRequest { ServiceName = "R", DisplayName = "R", Port = 1, ConfigFile = "c", DataFolder = "d" });
        Assert.DoesNotContain("--log-dir", args);
        Assert.DoesNotContain("--account", args);
    }
}

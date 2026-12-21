using System.Security.AccessControl;
using System.Security.Principal;
using RedisManager.Services;
using RedisService.Native;
using Xunit;
using static RedisManager.Tests.FakePermissions;

namespace RedisManager.Tests;

public class AccessCheckTests : IDisposable
{
    private readonly TempFolder _temp = new();
    private readonly FakePermissions _permissions = new();
    private readonly List<string> _log = [];
    private static readonly ServiceAccount Account = Resolve(@"NT SERVICE\Redis 1");
    private static readonly string Sid = Account.Sid!;

    public void Dispose() => _temp.Dispose();

    private static ServiceAccount Resolve(string? account, bool serviceSid = false, string? found = null) =>
        ServiceAccount.Resolve(account, "Redis 1", serviceSid, _ => found);

    /// <summary>The usual layout; by default only administrators and the account's own folders are allowed.</summary>
    private ServiceFiles Files()
    {
        Directory.CreateDirectory(_temp.File("program"));
        Directory.CreateDirectory(_temp.File("data"));
        Directory.CreateDirectory(_temp.File("logs"));
        foreach (var name in new[] { "RedisService.exe", "redis-server.exe", "msys-2.0.dll", "readme.txt" })
            _temp.Write(Path.Combine("program", name), "");
        _temp.Write("redis.conf", "port 6379\n");
        _permissions.Set(_temp.Path, Allow(Administrators, FullControl));
        return new ServiceFiles
        {
            ProgramFolder = _temp.File("program"),
            ServiceExe = _temp.File(Path.Combine("program", "RedisService.exe")),
            ConfigFile = _temp.File("redis.conf"),
            DataFolder = _temp.File("data"),
            LogFolder = _temp.File("logs"),
            LogName = "Redis 1"
        };
    }

    /// <summary>What a normal install leaves: everything works.</summary>
    private ServiceFiles GoodFiles()
    {
        var files = Files();
        _permissions.Set(files.ProgramFolder!, Allow(Administrators, FullControl), Allow(Users, ReadRun));
        _permissions.Set(files.ConfigFile!, Allow(Administrators, FullControl), Allow(Sid, ReadOnly));
        _permissions.Set(files.DataFolder!, Allow(Administrators, FullControl), Allow(Sid, Modify));
        _permissions.Set(files.LogFolder!, Allow(Administrators, FullControl), Allow(Sid, Modify));
        return files;
    }

    private AccessReport Check(ServiceFiles files, ServiceAccount? account = null) => AccessCheck.Check(files, account ?? Account, _permissions);
    private AccessReport Fix(ServiceFiles files, ServiceAccount? account = null) => AccessCheck.Fix(files, account ?? Account, _permissions, _log.Add);
    private static AccessItem Item(AccessReport report, string what) => report.Items.Single(i => i.What == what);

    // The well-known SID of NT SERVICE\TrustedInstaller.
    [Fact]
    public void Service_sid_is_the_one_Windows_uses() =>
        Assert.Equal("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", ServiceAccount.ServiceSid("TrustedInstaller"));

    [Fact]
    public void Service_sid_ignores_case() => Assert.Equal(ServiceAccount.ServiceSid("REDIS 1"), ServiceAccount.ServiceSid("redis 1"));

    [Theory]
    [InlineData(null, "S-1-5-18")]
    [InlineData("LocalSystem", "S-1-5-18")]
    [InlineData(@"NT AUTHORITY\LocalService", "S-1-5-19")]
    [InlineData(@"nt authority\local service", "S-1-5-19")]
    [InlineData(@"NT AUTHORITY\NetworkService", "S-1-5-20")]
    public void Built_in_accounts(string? name, string sid)
    {
        var account = Resolve(name);
        Assert.Equal(sid, account.Sid);
        Assert.True(account.GroupsKnown);
        Assert.Equal(sid == "S-1-5-18", account.Sids.Contains(Administrators));
    }

    [Fact]
    public void Normal_install_is_fine()
    {
        var report = Check(GoodFiles());
        Assert.All(report.Items, i => Assert.Equal(AccessState.Ok, i.State));
        Assert.Equal(["program folder", "config file", "data folder", "log folder"], report.Items.Select(i => i.What));
        Assert.False(report.CanFix);
        Assert.Empty(_permissions.Grants);
    }

    // The case that started this: a restricted program folder, "access denied" at the start.
    [Fact]
    public void Restricted_program_folder_is_found_and_fixed_with_one_grant()
    {
        var files = GoodFiles();
        _permissions.Set(files.ProgramFolder!, Allow(Administrators, FullControl), Allow("S-1-5-18", FullControl));

        var problem = Assert.Single(Check(files).Problems);
        Assert.Equal(AccessState.Blocked, problem.State);
        Assert.True(problem.CanFix);
        Assert.Equal($@"NT SERVICE\Redis 1 can't read and run the program folder {files.ProgramFolder}. The service can't start.", problem.Describe(Account));

        Assert.False(Fix(files).HasProblems);
        Assert.Equal([$"ReadAndRun {files.ProgramFolder}"], _permissions.Grants);
        Assert.Equal([$@"Granted NT SERVICE\Redis 1 read and run access to {files.ProgramFolder}"], _log);
    }

    [Fact]
    public void Fix_does_nothing_when_nothing_is_missing()
    {
        Assert.False(Fix(GoodFiles()).HasProblems);
        Assert.Empty(_permissions.Grants);
    }

    [Fact]
    public void Everything_blocked_is_fixed_with_the_least_rights()
    {
        var files = Files();
        Assert.Equal(4, Check(files).Problems.Count());
        Assert.False(Fix(files).HasProblems);
        Assert.Equal([$"ReadAndRun {files.ProgramFolder}", $"Read {files.ConfigFile}", $"WriteFolder {files.DataFolder}", $"WriteFolder {files.LogFolder}"], _permissions.Grants);
    }

    // A copied or restored file can have a list of its own although its folder is fine.
    [Fact]
    public void Single_blocked_file_is_named_and_only_it_is_granted()
    {
        var files = GoodFiles();
        var dump = _temp.Write(Path.Combine("data", "dump.rdb"), "");
        _permissions.Set(dump, Allow(Administrators, FullControl), Allow("S-1-1-0", ReadOnly));

        var problem = Assert.Single(Check(files).Problems);
        Assert.Equal([dump], problem.BlockedPaths);
        Assert.Contains("can't read and write dump.rdb in the data folder", problem.Describe(Account));
        Assert.False(Fix(files).HasProblems);
        Assert.Equal([$"WriteFile {dump}"], _permissions.Grants);
    }

    [Fact]
    public void Change_log_folder_and_files_are_checked()
    {
        var files = GoodFiles();
        Directory.CreateDirectory(_temp.File(Path.Combine("data", "appendonlydir")));
        var manifest = _temp.Write(Path.Combine("data", "appendonlydir", "appendonly.aof.manifest"), "");
        _permissions.Set(manifest, Allow(Users, ReadOnly));
        Assert.Equal([manifest], Item(Check(files), "data folder").BlockedPaths);
    }

    // Redis (through MSYS2) writes its files without the execute right.
    [Fact]
    public void File_as_Redis_itself_creates_it_is_fine()
    {
        var files = GoodFiles();
        var dump = _temp.Write(Path.Combine("data", "dump.rdb"), "");
        _permissions.Set(dump, Allow(Sid, 0x1F019F), Allow("S-1-1-0", ReadOnly));
        Assert.False(Check(files).HasProblems);
    }

    [Fact]
    public void Only_the_services_own_log_files_count()
    {
        var files = GoodFiles();
        _permissions.Set(_temp.Write(Path.Combine("logs", "other.log"), ""), Allow(Administrators, FullControl));
        Assert.False(Check(files).HasProblems);
        var own = _temp.Write(Path.Combine("logs", "Redis 1.wrapper.log"), "");
        _permissions.Set(own, Allow(Administrators, FullControl));
        Assert.Equal([own], Item(Check(files), "log folder").BlockedPaths);
    }

    [Fact]
    public void Deny_is_reported_and_never_overridden()
    {
        var files = GoodFiles();
        _permissions.Set(files.ProgramFolder!, Deny(Sid, 0x20), Allow(Users, ReadRun));
        var report = Fix(files);
        var problem = Assert.Single(report.Problems);
        Assert.False(problem.CanFix);
        Assert.Contains("Deny", problem.Note);
        Assert.Empty(_permissions.Grants);
    }

    [Fact]
    public void Deny_after_the_allow_does_not_count()
    {
        var entries = new[] { Allow(Sid, ReadRun), Deny(Users, ReadRun) };
        Assert.Equal(0u, AccessCheck.MissingRights(entries, Account.Sids, ReadRun, out var denied));
        Assert.False(denied);
    }

    [Fact]
    public void Generic_rights_are_understood()
    {
        Assert.Equal(0u, AccessCheck.MissingRights([Allow(Users, 0xA0000000)], Account.Sids, ReadRun, out _));
        Assert.Equal(0u, AccessCheck.MissingRights([Allow(Users, 0x10000000)], Account.Sids, Modify, out _));
    }

    [Fact]
    public void No_permission_list_means_full_access() => Assert.Equal(0u, AccessCheck.MissingRights(null, Account.Sids, FullControl, out _));

    // %ProgramData% works like this: users may create files and own what they create.
    [Fact]
    public void Folder_where_the_creator_owns_its_files_is_fine()
    {
        var files = GoodFiles();
        _permissions.Set(files.DataFolder!, Allow(Users, ReadRun), new AccessEntry(Users, 0x116, true),
            new AccessEntry(CreatorOwner, FullControl, true, appliesHere: false, appliesToNewFiles: true));
        Assert.False(Check(files).HasProblems);
    }

    [Fact]
    public void Folder_where_new_files_can_not_be_changed_is_blocked()
    {
        var files = GoodFiles();
        _permissions.Set(files.DataFolder!, Allow(Users, ReadRun), new AccessEntry(Users, 0x116, true));
        Assert.Equal("data folder", Assert.Single(Check(files).Problems).What);
    }

    [Fact]
    public void Data_in_the_program_folder_is_never_made_writable()
    {
        var files = GoodFiles();
        files.DataFolder = files.ProgramFolder;
        var problem = Assert.Single(Fix(files).Problems);
        Assert.Equal("data folder", problem.What);
        Assert.Contains("must not be able to change them", problem.WhyNotFixed);
        Assert.Empty(_permissions.Grants);
    }

    [Fact]
    public void Data_folder_around_the_program_folder_is_never_made_writable()
    {
        var files = GoodFiles();
        files.DataFolder = _temp.Path;
        Assert.False(Item(Fix(files), "data folder").CanFix);
        Assert.Empty(_permissions.Grants);
    }

    [Fact]
    public void Whole_drive_is_never_granted()
    {
        var root = Path.GetPathRoot(_temp.Path)!;
        _permissions.Set(root, Allow(Administrators, FullControl));
        var problem = Assert.Single(Fix(new ServiceFiles { ProgramFolder = root }).Problems);
        Assert.False(problem.CanFix);
        Assert.Empty(_permissions.Grants);
    }

    [Fact]
    public void Missing_log_folder_is_created_but_missing_data_is_not()
    {
        var files = GoodFiles();
        files.LogFolder = _temp.File("new-logs");
        files.DataFolder = _temp.File("lost-data");
        Assert.All(Check(files).Problems, p => Assert.Equal(AccessState.Missing, p.State));
        var left = Assert.Single(Fix(files).Problems);
        Assert.Equal("data folder", left.What);
        Assert.True(Directory.Exists(files.LogFolder));
        Assert.False(Directory.Exists(files.DataFolder));
    }

    [Fact]
    public void Ordinary_user_may_have_access_through_a_group()
    {
        var files = GoodFiles();
        var user = Resolve(@"CORP\redis", found: "S-1-5-21-1-2-3-1001");
        var report = Check(files, user);
        Assert.False(report.HasProblems); // no warning for something that may well work
        Assert.Equal(AccessState.NotSure, Item(report, "data folder").State);
        Assert.True(report.CanFix);
        Assert.All(Fix(files, user).Items, i => Assert.Equal(AccessState.Ok, i.State));
    }

    [Fact]
    public void Unknown_account_network_path_and_unreadable_permissions_are_not_sure()
    {
        var files = GoodFiles();
        Assert.All(Check(files, Resolve(@"CORP\gone")).Items, i => Assert.Equal(AccessState.NotSure, i.State));

        _permissions.NetworkPaths.Add(files.DataFolder!);
        _permissions.Unreadable.Add(files.ConfigFile!);
        var report = Fix(files);
        Assert.Equal(AccessState.NotSure, Item(report, "data folder").State);
        Assert.Equal(AccessState.NotSure, Item(report, "config file").State);
        Assert.False(report.CanFix);
        Assert.Empty(_permissions.Grants);
    }

    [Fact]
    public void Own_service_sid_counts_for_shared_accounts()
    {
        var files = GoodFiles();
        Assert.True(Check(files, Resolve(@"NT AUTHORITY\LocalService")).HasProblems);
        Assert.False(Check(files, Resolve(@"NT AUTHORITY\LocalService", serviceSid: true)).HasProblems);
    }

    [Fact]
    public void Redis_log_file_in_its_own_folder_is_checked()
    {
        var files = GoodFiles();
        Directory.CreateDirectory(_temp.File("redis-log"));
        files.RedisLogFile = _temp.File(Path.Combine("redis-log", "redis.log"));
        Assert.Equal("Redis log folder", Assert.Single(Check(files).Problems).What);
        Assert.False(Fix(files).HasProblems);
    }

    private RedisServiceInfo Service(ServiceFiles files) => new()
    {
        Name = "Redis 1", Account = @"NT SERVICE\Redis 1", Kind = ServiceKind.RedisService, ProgramFolder = files.ProgramFolder,
        ExePath = files.ServiceExe, ConfigFile = files.ConfigFile, DataFolder = files.DataFolder, LogFolder = files.LogFolder, LogName = files.LogName
    };

    [Fact]
    public void Manager_fix_reports_success_and_what_it_granted()
    {
        var service = Service(Files());
        var result = ServiceAccess.Fix(service, _permissions, new Progress<string>());
        Assert.Null(result.Warning);
        Assert.False(service.HasAccessProblem);
        Assert.Equal(4, result.Details!.Split('\n').Length);
    }

    [Fact]
    public void Manager_fix_says_when_Windows_refuses()
    {
        _permissions.RefuseChanges = true;
        var service = Service(Files());
        var result = ServiceAccess.Fix(service, _permissions, new Progress<string>());
        Assert.True(service.HasAccessProblem);
        Assert.Contains("can't read and run", result.Warning);
        Assert.Contains("Could not change the permissions", result.Details);
    }

    [Fact]
    public void Services_of_unknown_programs_are_not_judged() =>
        Assert.Null(ServiceAccess.Check(new RedisServiceInfo { Name = "RedisInsight", Kind = ServiceKind.Other, ProgramFolder = _temp.Path }, _permissions));

    [Fact]
    public void Add_checks_the_program_folder_for_a_service_that_does_not_exist_yet()
    {
        var files = GoodFiles();
        Assert.Null(ServiceAccess.ProgramFolderProblem(files.ProgramFolder!, null, "Redis 1", _permissions));
        _permissions.Set(files.ProgramFolder!, Allow(Administrators, FullControl));
        Assert.True(ServiceAccess.ProgramFolderProblem(files.ProgramFolder!, null, "Redis 1", _permissions)!.CanFix);
        Assert.Null(ServiceAccess.ProgramFolderProblem(files.ProgramFolder!, "LocalSystem", "Redis 1", _permissions));
    }

    // The real thing, on a temporary folder and for a service that doesn't exist: nothing is installed.
    [WindowsFact]
    public void Windows_permissions_are_read_and_granted()
    {
        var files = Files();
        var account = ServiceAccount.Resolve(@"NT SERVICE\RedisManagerTests", "RedisManagerTests", false, WindowsPermissions.LookUpSid);
        var folder = new DirectoryInfo(_temp.Path);
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        folder.SetAccessControl(security);

        var windows = WindowsPermissions.Instance;
        Assert.Equal(4, AccessCheck.Check(files, account, windows).Problems.Count());
        var after = AccessCheck.Fix(files, account, windows, _log.Add);
        Assert.All(after.Items, i => Assert.Equal(AccessState.Ok, i.State));
        Assert.Equal(4, _log.Count);
        // The programs can be run but not changed.
        Assert.NotEqual(0u, AccessCheck.MissingRights(windows.Read(files.ServiceExe!), account.Sids, 0x2, out _));
    }

    // MSYS2 writes lists that .NET calls "not canonical" (an allow before a deny) and refuses to extend.
    [WindowsFact]
    public void Windows_list_in_unusual_order_can_be_extended()
    {
        var file = _temp.Write("dump.rdb", "");
        var me = WindowsIdentity.GetCurrent().User!;
        var acl = new RawAcl(2, 3);
        acl.InsertAce(0, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 0x1F01FF, me, false, null));
        acl.InsertAce(1, new CommonAce(AceFlags.None, AceQualifier.AccessDenied, 0x2, new SecurityIdentifier("S-1-5-32-546"), false, null));
        var raw = new RawSecurityDescriptor(ControlFlags.DiscretionaryAclPresent | ControlFlags.DiscretionaryAclProtected, null, null, null, acl);
        var bytes = new byte[raw.BinaryLength];
        raw.GetBinaryForm(bytes, 0);
        var security = new FileSecurity();
        security.SetSecurityDescriptorBinaryForm(bytes, AccessControlSections.Access);
        new FileInfo(file).SetAccessControl(security);

        IPermissions windows = WindowsPermissions.Instance;
        windows.Allow(file, Sid, AccessNeed.WriteFile);
        var entries = windows.Read(file)!;
        Assert.Equal(3, entries.Count);
        Assert.Equal(0u, AccessCheck.MissingRights(entries, Account.Sids, AccessCheck.RequiredRights(AccessNeed.WriteFile), out _));
    }
}

using System.Security.Cryptography;
using System.Text;

namespace RedisService.Native;

/// <summary>What a service account has to be able to do with a file or folder.</summary>
public enum AccessNeed
{
    /// <summary>Read a file.</summary>
    Read,
    /// <summary>Read and start programs ("Read &amp; execute").</summary>
    ReadAndRun,
    /// <summary>Create, change and replace files in a folder.</summary>
    WriteFolder,
    /// <summary>Read, change and replace an existing file.</summary>
    WriteFile
}

public enum AccessState
{
    Ok,
    /// <summary>The account lacks rights it needs.</summary>
    Blocked,
    /// <summary>The file or folder does not exist.</summary>
    Missing,
    /// <summary>It can't be worked out from here (network path, unreadable permissions, unknown groups).</summary>
    NotSure
}

/// <summary>One entry of a file's or folder's permission list, without Windows types so it can be tested anywhere.</summary>
public sealed class AccessEntry(string sid, uint mask, bool allow, bool appliesHere = true, bool appliesToNewFiles = false)
{
    public string Sid { get; } = sid;
    public uint Mask { get; } = mask;
    public bool Allow { get; } = allow;
    /// <summary>False for entries that only count for things created inside the folder.</summary>
    public bool AppliesHere { get; } = appliesHere;
    /// <summary>Files created in the folder inherit the entry.</summary>
    public bool AppliesToNewFiles { get; } = appliesToNewFiles;
}

/// <summary>Reads and extends permission lists: Windows for real, a fake in the tests.</summary>
public interface IPermissions
{
    /// <summary>The entries in the order Windows checks them, or null if there is no list (everyone may do everything).</summary>
    IReadOnlyList<AccessEntry>? Read(string path);

    /// <summary>
    /// Adds one "allow" entry for the account and keeps all others. On a folder it also counts
    /// for everything below. Creates the folder of a <see cref="AccessNeed.WriteFolder"/> if needed.
    /// </summary>
    void Allow(string path, string sid, AccessNeed need);

    bool IsNetworkPath(string path);
}

/// <summary>The account a service runs as, with the groups Windows puts it in.</summary>
public sealed class ServiceAccount
{
    private const string Everyone = "S-1-1-0", AuthenticatedUsers = "S-1-5-11", ThisOrganization = "S-1-5-15", Local = "S-1-2-0",
        ConsoleLogon = "S-1-2-1", Service = "S-1-5-6", Users = "S-1-5-32-545", Administrators = "S-1-5-32-544", AllServices = "S-1-5-80-0";

    public string Name { get; private set; } = "";
    /// <summary>The account's own SID, or null if Windows doesn't know the account.</summary>
    public string? Sid { get; private set; }
    public HashSet<string> Sids { get; } = new(StringComparer.OrdinalIgnoreCase);
    /// <summary>False for ordinary user accounts: they can be in groups not looked up here.</summary>
    public bool GroupsKnown { get; private set; }

    /// <param name="account">As Windows stores it for a service ("ObjectName"); empty means LocalSystem.</param>
    /// <param name="serviceSid">The service has its own SID besides its account's (sc sidtype).</param>
    /// <param name="lookUp">Asks Windows for the SID of an ordinary account; null if there is none.</param>
    public static ServiceAccount Resolve(string? account, string serviceName, bool serviceSid, Func<string, string?> lookUp)
    {
        var name = string.IsNullOrWhiteSpace(account) ? "LocalSystem" : account!.Trim();
        var result = new ServiceAccount { Name = name, GroupsKnown = true };
        string[] common = [Everyone, AuthenticatedUsers, ThisOrganization, Local, ConsoleLogon, Service, Users];

        switch (name.ToLowerInvariant())
        {
            case "localsystem" or @".\localsystem" or @"nt authority\system":
                result.Sid = "S-1-5-18";
                common = [Everyone, AuthenticatedUsers, Administrators];
                break;
            case "localservice" or @"nt authority\localservice" or @"nt authority\local service":
                result.Sid = "S-1-5-19";
                break;
            case "networkservice" or @"nt authority\networkservice" or @"nt authority\network service":
                result.Sid = "S-1-5-20";
                break;
            default:
                if (name.StartsWith(@"NT SERVICE\", StringComparison.OrdinalIgnoreCase))
                {
                    result.Sid = ServiceSid(name.Substring(11));
                    result.Sids.Add(AllServices);
                }
                else
                {
                    result.Sid = lookUp(name);
                    result.GroupsKnown = false;
                }
                break;
        }

        result.Sids.UnionWith(common);
        if (result.Sid != null)
            result.Sids.Add(result.Sid);
        if (serviceSid)
        {
            result.Sids.Add(ServiceSid(serviceName));
            result.Sids.Add(AllServices);
        }
        return result;
    }

    /// <summary>
    /// The SID of NT SERVICE\&lt;name&gt;. Windows derives it from the service name (SHA-1 of the
    /// upper-case UTF-16 name), so it is known before the service exists; see "sc showsid".
    /// </summary>
    public static string ServiceSid(string serviceName)
    {
        using var sha1 = SHA1.Create();
        var hash = sha1.ComputeHash(Encoding.Unicode.GetBytes(serviceName.ToUpperInvariant()));
        var sid = new StringBuilder("S-1-5-80");
        for (var i = 0; i < hash.Length; i += 4)
            sid.Append('-').Append((uint)(hash[i] | hash[i + 1] << 8 | hash[i + 2] << 16 | hash[i + 3] << 24));
        return sid.ToString();
    }
}

/// <summary>The files and folders one Redis service uses. Null means not used or not known.</summary>
public sealed class ServiceFiles
{
    public string? ProgramFolder { get; set; }
    /// <summary>The program Windows starts; usually in the program folder.</summary>
    public string? ServiceExe { get; set; }
    public string? ConfigFile { get; set; }
    public string? DataFolder { get; set; }
    public string? LogFolder { get; set; }
    /// <summary>The log files' name prefix: only &lt;name&gt;.*log* files are the service's own.</summary>
    public string? LogName { get; set; }
    /// <summary>redis.conf "logfile".</summary>
    public string? RedisLogFile { get; set; }
}

/// <summary>The check of one folder (with the service's files in it) or file.</summary>
public sealed class AccessItem
{
    /// <summary>"program folder", "data folder", ...</summary>
    public string What { get; internal set; } = "";
    public string Path { get; internal set; } = "";
    public AccessNeed Need { get; internal set; }
    /// <summary>What doesn't work without this access, as a sentence.</summary>
    public string Consequence { get; internal set; } = "";
    public AccessState State { get; internal set; }
    /// <summary>The folder or files that are blocked; can be files inside <see cref="Path"/> only.</summary>
    public List<string> BlockedPaths { get; } = [];
    /// <summary>More about the state, as a sentence, or null.</summary>
    public string? Note { get; internal set; }
    /// <summary>Why access can't be granted automatically, as a sentence; null if it can (or needn't be).</summary>
    public string? WhyNotFixed { get; internal set; }

    public bool IsProblem => State is AccessState.Blocked or AccessState.Missing;
    public bool CanFix => State != AccessState.Ok && WhyNotFixed == null;

    public string NeedText => TextOf(Need);

    internal static string TextOf(AccessNeed need) => need switch
    {
        AccessNeed.Read => "read",
        AccessNeed.ReadAndRun => "read and run",
        _ => "read and write"
    };

    /// <summary>The problem as one or more sentences, for people who don't know Windows permissions.</summary>
    public string Describe(ServiceAccount account)
    {
        var files = BlockedPaths.Where(p => p != Path).Select(p => System.IO.Path.GetFileName(p)).ToList();
        var where = State == AccessState.Blocked && files.Count > 0 && files.Count == BlockedPaths.Count
            ? $"{string.Join(", ", files.Take(3))}{(files.Count > 3 ? $" and {files.Count - 3} more" : "")} in the {What} {Path}"
            : $"the {What} {Path}";
        var text = State switch
        {
            AccessState.Ok => $"{account.Name} can {NeedText} {where}.",
            AccessState.Missing => $"The {What} {Path} does not exist. {Consequence}",
            AccessState.NotSure => $"{account.Name} may not be able to {NeedText} {where}.",
            _ => $"{account.Name} can't {NeedText} {where}. {Consequence}"
        };
        return State == AccessState.Missing || Note == null ? text : $"{text} {Note}";
    }
}

public sealed class AccessReport(ServiceAccount account, List<AccessItem> items)
{
    public ServiceAccount Account { get; } = account;
    public List<AccessItem> Items { get; } = items;
    public IEnumerable<AccessItem> Problems => Items.Where(i => i.IsProblem);
    public bool HasProblems => Items.Any(i => i.IsProblem);
    public bool CanFix => Items.Any(i => i.CanFix);
}

/// <summary>
/// Works out whether a service's account can use the files and folders Redis
/// needs, and grants what is missing. The check only reads permissions. The
/// fix only ever adds entries: it removes nothing, leaves "Deny" entries in
/// force, and gives no write access to the program files.
/// </summary>
public static class AccessCheck
{
    private const string CreatorOwner = "S-1-3-0";
    private const int MaxFiles = 200;

    // Windows file access rights.
    private const uint ReadRights = 0x120089;        // FILE_GENERIC_READ
    private const uint ReadRunRights = 0x1200A9;     // ... and FILE_GENERIC_EXECUTE: "Read & execute"
    private const uint CreateRights = 0x6;           // write/append data = add files/folders
    private const uint DeleteRight = 0x10000;
    private const uint DeleteChildRight = 0x40;

    /// <summary>
    /// The rights that must be there. For writing this is less than "Modify": Redis itself creates
    /// its files without the execute right, and those must not count as blocked.
    /// </summary>
    public static uint RequiredRights(AccessNeed need) => need switch
    {
        AccessNeed.Read => ReadRights,
        AccessNeed.ReadAndRun => ReadRunRights,
        AccessNeed.WriteFolder => ReadRunRights | CreateRights,
        _ => ReadRights | CreateRights | DeleteRight // delete: Redis and the log rotation replace files by renaming
    };

    /// <summary>The rights the account lacks (0: none); <paramref name="denied"/>: a "Deny" entry is the reason.</summary>
    public static uint MissingRights(IReadOnlyList<AccessEntry>? entries, ICollection<string> sids, uint wanted, out bool denied)
    {
        denied = false;
        if (entries == null)
            return 0;
        return Evaluate(entries.Where(e => e.AppliesHere && sids.Contains(e.Sid)), wanted, out denied);
    }

    // As Windows does it: the first entry that mentions a right decides it.
    private static uint Evaluate(IEnumerable<AccessEntry> entries, uint wanted, out bool denied)
    {
        uint open = wanted, refused = 0;
        foreach (var entry in entries)
        {
            var mask = Specific(entry.Mask) & open;
            if (!entry.Allow)
                refused |= mask;
            open &= ~mask;
        }
        denied = refused != 0;
        return open | refused;
    }

    /// <summary>Replaces the generic rights (GENERIC_READ, ...) by what they mean for files.</summary>
    private static uint Specific(uint mask)
    {
        if ((mask & 0x80000000) != 0) mask |= 0x120089;
        if ((mask & 0x40000000) != 0) mask |= 0x120116;
        if ((mask & 0x20000000) != 0) mask |= 0x1200A0;
        if ((mask & 0x10000000) != 0) mask |= 0x1F01FF;
        return mask;
    }

    public static AccessReport Check(ServiceFiles files, ServiceAccount account, IPermissions permissions)
    {
        var items = new List<AccessItem>();
        foreach (var target in Targets(files))
        {
            CheckTarget(target, files, account, permissions);
            items.Add(target.Item);
        }
        return new AccessReport(account, items);
    }

    /// <summary>
    /// Grants what the check finds missing, one entry at a time, and only where
    /// a grant made just before (inherited from the folder) doesn't cover it.
    /// Returns the state afterwards.
    /// </summary>
    public static AccessReport Fix(ServiceFiles files, ServiceAccount account, IPermissions permissions, Action<string> report)
    {
        foreach (var target in Targets(files))
        {
            CheckTarget(target, files, account, permissions);
            if (!target.Item.CanFix || account.Sid == null)
                continue;
            foreach (var part in target.Parts())
            {
                try
                {
                    if (Exists(part.Path) && Missing(part, account, permissions, out var denied) is var missing && (missing == 0 || denied))
                        continue;
                    permissions.Allow(part.Path, account.Sid, part.Need);
                    report($"Granted {account.Name} {AccessItem.TextOf(part.Need)} access to {part.Path}");
                }
                catch (Exception ex)
                {
                    report($"Could not change the permissions of {part.Path}: {ex.Message}");
                }
            }
        }
        return Check(files, account, permissions);
    }

    private sealed class Part(string path, AccessNeed need)
    {
        public string Path { get; } = path;
        public AccessNeed Need { get; } = need;
    }

    private sealed class Target(AccessItem item, Func<List<Part>> children)
    {
        public AccessItem Item { get; } = item;
        /// <summary>The folder or file itself, then the service's files in it.</summary>
        public IEnumerable<Part> Parts() => new[] { new Part(Item.Path, Item.Need) }.Concat(Directory.Exists(Item.Path) ? children() : []);
    }

    private static List<Target> Targets(ServiceFiles files)
    {
        var targets = new List<Target>();
        void Add(string? path, string what, AccessNeed need, string consequence, Func<string, List<Part>>? children = null)
        {
            if (string.IsNullOrWhiteSpace(path))
                return;
            targets.Add(new Target(new AccessItem { What = what, Path = path!, Need = need, Consequence = consequence },
                () => children?.Invoke(path!) ?? []));
        }

        Add(files.ProgramFolder, "program folder", AccessNeed.ReadAndRun, "The service can't start.", folder =>
            Files(folder, name => Is(name, "RedisService.exe") || Is(name, "redis-server.exe") || Is(name, "redis-cli.exe")
                                  || name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase), AccessNeed.ReadAndRun));
        if (files.ServiceExe != null && !SamePath(ParentOf(files.ServiceExe), files.ProgramFolder))
            Add(files.ServiceExe, "service program", AccessNeed.ReadAndRun, "The service can't start.");
        Add(files.ConfigFile, "config file", AccessNeed.Read, "Redis can't start.");
        Add(files.DataFolder, "data folder", AccessNeed.WriteFolder, "Redis can't start, or can't save its data.", DataFiles);
        Add(files.LogFolder, "log folder", AccessNeed.WriteFolder, "The service can't write its log files.", folder =>
            Files(folder, name => files.LogName != null && name.StartsWith(files.LogName + ".", StringComparison.OrdinalIgnoreCase)
                                  && name.ContainsLog(), AccessNeed.WriteFile));
        if (files.RedisLogFile is { } log && ParentOf(log) is { } logFolder && !SamePath(logFolder, files.LogFolder) && !SamePath(logFolder, files.DataFolder))
            Add(logFolder, "Redis log folder", AccessNeed.WriteFolder, "Redis can't start, because it can't open its log file.",
                _ => File.Exists(log) ? [new Part(log, AccessNeed.WriteFile)] : []);
        return targets;
    }

    private static List<Part> DataFiles(string folder)
    {
        var parts = Files(folder, name => name.EndsWith(".rdb", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".aof", StringComparison.OrdinalIgnoreCase), AccessNeed.WriteFile);
        var changeLog = System.IO.Path.Combine(folder, "appendonlydir");
        if (Directory.Exists(changeLog))
        {
            parts.Add(new Part(changeLog, AccessNeed.WriteFolder));
            parts.AddRange(Files(changeLog, _ => true, AccessNeed.WriteFile));
        }
        return parts;
    }

    private static List<Part> Files(string folder, Func<string, bool> wanted, AccessNeed need)
    {
        try
        {
            return Directory.EnumerateFiles(folder).Where(f => wanted(System.IO.Path.GetFileName(f)))
                .Take(MaxFiles).Select(f => new Part(f, need)).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return []; // the check of the folder itself says what is wrong
        }
    }

    private static void CheckTarget(Target target, ServiceFiles files, ServiceAccount account, IPermissions permissions)
    {
        var item = target.Item;
        if (permissions.IsNetworkPath(item.Path))
        {
            item.State = AccessState.NotSure;
            item.Note = "It is on the network. Services often can't reach network drives, and this can't be checked from here.";
            item.WhyNotFixed = "Use a folder on a local disk.";
            return;
        }
        if (account.Sid == null)
        {
            item.State = AccessState.NotSure;
            item.Note = $"Windows does not know the account {account.Name}.";
            item.WhyNotFixed = "Check the account of the service in the Services console.";
            return;
        }

        item.WhyNotFixed = WhyNotGranted(item, files);
        if (!Exists(item.Path))
        {
            item.State = AccessState.Missing;
            item.Note = "It does not exist.";
            // A missing log folder is simply created. Missing data or programs mean that something else is wrong.
            if (item.What is not ("log folder" or "Redis log folder"))
                item.WhyNotFixed = "Check that the path is right and the drive is connected.";
            return;
        }

        var anyDenied = false;
        foreach (var part in target.Parts())
        {
            try
            {
                if (Missing(part, account, permissions, out var denied) == 0)
                    continue;
                item.BlockedPaths.Add(part.Path);
                anyDenied |= denied;
            }
            catch (FileNotFoundException)
            {
                // Redis replaced the file meanwhile.
            }
            catch (Exception ex)
            {
                item.State = AccessState.NotSure;
                item.Note = $"The permissions of {part.Path} can't be read: {ex.Message}";
                item.WhyNotFixed = "Look at its Security tab in Explorer.";
                return;
            }
        }

        if (item.BlockedPaths.Count == 0)
        {
            item.State = AccessState.Ok;
            item.WhyNotFixed = null;
            return;
        }
        if (anyDenied)
        {
            item.State = AccessState.Blocked;
            item.Note = "A \"Deny\" entry in its permissions blocks the account.";
            item.WhyNotFixed = "Someone set the \"Deny\" entry on purpose, so it is not overridden. Ask the administrator who manages this folder.";
        }
        else if (!account.GroupsKnown)
        {
            item.State = AccessState.NotSure;
            item.Note = $"{account.Name} has no access of its own; it may have it through a group.";
        }
        else
        {
            item.State = AccessState.Blocked;
        }
    }

    private static uint Missing(Part part, ServiceAccount account, IPermissions permissions, out bool denied)
    {
        var entries = permissions.Read(part.Path);
        var missing = MissingRights(entries, account.Sids, RequiredRights(part.Need), out denied);
        if (missing == DeleteRight && ParentOf(part.Path) is { } parent
            && MissingRights(permissions.Read(parent), account.Sids, DeleteChildRight, out _) == 0)
        {
            denied = false;
            return 0; // the folder allows deleting what is in it
        }

        if (missing == 0 && part.Need == AccessNeed.WriteFolder && entries != null)
        {
            // Files the account creates here must be usable by it later. They get the folder's inheritable
            // entries, "CREATOR OWNER" meaning the account; without any, Windows gives the creator full access.
            var inherited = entries.Where(e => e.AppliesToNewFiles).ToList();
            if (inherited.Count > 0)
            {
                missing = Evaluate(inherited.Where(e => e.Sid == CreatorOwner || account.Sids.Contains(e.Sid)), RequiredRights(AccessNeed.WriteFile), out denied);
                if (missing == DeleteRight && MissingRights(entries, account.Sids, DeleteChildRight, out _) == 0)
                    missing = 0;
            }
        }
        return missing;
    }

    /// <summary>Why the missing access must not simply be granted, or null if it may be.</summary>
    private static string? WhyNotGranted(AccessItem item, ServiceFiles files)
    {
        if (item.Need is AccessNeed.Read)
            return null; // one file
        if (item.Need == AccessNeed.WriteFolder && files.ProgramFolder != null && IsSameOrInside(files.ProgramFolder, item.Path))
            return "The Redis programs are in this folder too, and the service must not be able to change them. Use a separate folder.";
        if (Directory.Exists(item.Path) && IsSharedFolder(item.Path))
            return "This is a whole drive or a Windows folder, so the access would cover far more than Redis. Move Redis to a folder of its own.";
        return null;
    }

    /// <summary>A drive root, the Windows folder or anything in it, or Program Files and the like themselves.</summary>
    private static bool IsSharedFolder(string folder)
    {
        if (ParentOf(System.IO.Path.GetFullPath(folder).TrimEnd('\\', '/')) is null or "")
            return true;
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (windows.Length > 0 && IsSameOrInside(folder, windows))
            return true;
        return new[]
        {
            Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.CommonApplicationData, Environment.SpecialFolder.UserProfile
        }.Any(f => SamePath(Environment.GetFolderPath(f), folder));
    }

    private static bool IsSameOrInside(string path, string folder)
    {
        try
        {
            var inner = System.IO.Path.GetFullPath(path).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
            var outer = System.IO.Path.GetFullPath(folder).TrimEnd('\\', '/') + System.IO.Path.DirectorySeparatorChar;
            return inner.StartsWith(outer, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static bool SamePath(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && IsSameOrInside(a!, b!) && IsSameOrInside(b!, a!);

    private static string? ParentOf(string path)
    {
        try { return System.IO.Path.GetDirectoryName(path); }
        catch (Exception) { return null; }
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

    private static bool Is(string name, string other) => name.Equals(other, StringComparison.OrdinalIgnoreCase);

    private static bool ContainsLog(this string name) => name.IndexOf(".log", StringComparison.OrdinalIgnoreCase) >= 0;
}

using RedisService.Native;

namespace RedisManager.Tests;

/// <summary>
/// Pretend permission lists for real (temporary) files: a file or folder
/// without a list of its own has the inheritable entries of its folder.
/// </summary>
internal sealed class FakePermissions : IPermissions
{
    public const uint FullControl = 0x1F01FF, Modify = 0x1301BF, ReadRun = 0x1200A9, ReadOnly = 0x120089;
    public const string Administrators = "S-1-5-32-544", Users = "S-1-5-32-545", CreatorOwner = "S-1-3-0";

    private readonly Dictionary<string, List<AccessEntry>> _own = [];
    private readonly Dictionary<string, List<AccessEntry>> _added = [];

    /// <summary>Every grant, as "need path".</summary>
    public List<string> Grants { get; } = [];
    public HashSet<string> NetworkPaths { get; } = [];
    public HashSet<string> Unreadable { get; } = [];
    public bool RefuseChanges { get; set; }

    /// <summary>Gives a path a list of its own that inherits nothing.</summary>
    public void Set(string path, params AccessEntry[] entries) => _own[path] = [.. entries];

    /// <summary>An entry for a folder and everything in it (or one file).</summary>
    public static AccessEntry Allow(string sid, uint mask) => new(sid, mask, allow: true, appliesHere: true, appliesToNewFiles: true);
    public static AccessEntry Deny(string sid, uint mask) => new(sid, mask, allow: false, appliesHere: true, appliesToNewFiles: true);

    public IReadOnlyList<AccessEntry>? Read(string path)
    {
        if (Unreadable.Contains(path))
            throw new UnauthorizedAccessException("Access is denied.");
        var entries = new List<AccessEntry>(_own.GetValueOrDefault(path) ?? []);
        entries.AddRange(_added.GetValueOrDefault(path) ?? []);
        if (!_own.ContainsKey(path) && Path.GetDirectoryName(path) is { Length: > 0 } parent)
            entries.AddRange((Read(parent) ?? []).Where(e => e.AppliesToNewFiles).Select(e => new AccessEntry(e.Sid, e.Mask, e.Allow, true, true)));
        return entries;
    }

    void IPermissions.Allow(string path, string sid, AccessNeed need)
    {
        if (RefuseChanges)
            throw new UnauthorizedAccessException("Attempted to perform an unauthorized operation.");
        if (need == AccessNeed.WriteFolder)
            Directory.CreateDirectory(path);
        Grants.Add($"{need} {path}");
        if (!_added.TryGetValue(path, out var added))
            _added[path] = added = [];
        added.Add(Allow(sid, need switch { AccessNeed.Read => ReadOnly, AccessNeed.ReadAndRun => ReadRun, _ => Modify }));
    }

    public bool IsNetworkPath(string path) => NetworkPaths.Contains(path);
}

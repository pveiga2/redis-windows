namespace RedisManager.Services;

/// <summary>One line of the review list: a setting, its old and new value.</summary>
internal sealed class SettingChange(string setting, string before, string after, bool needsStopFirst = false)
{
    public string Setting { get; } = setting;
    public string Before { get; } = before;
    public string After { get; } = after;
    /// <summary>
    /// RedisService reads the address, port and password from redis.conf when
    /// it stops Redis. If they change while Redis runs with the old ones, that
    /// stop would fail: such changes are written only while Redis is stopped.
    /// </summary>
    public bool NeedsStopFirst { get; } = needsStopFirst;
}

/// <summary>What to write and how to apply it; made by the settings window.</summary>
internal sealed class SavePlan
{
    public RedisServiceInfo Service { get; set; } = null!;
    public string ConfigFile { get; set; } = "";
    /// <summary>The file as it was read; if it changed on disk meanwhile, nothing is written.</summary>
    public byte[] OriginalBytes { get; set; } = [];
    public byte[] NewBytes { get; set; } = [];
    public List<SettingChange> Changes { get; set; } = [];
    /// <summary>A new port for the service's command line (--port), or null.</summary>
    public int? NewCommandLinePort { get; set; }
    /// <summary>Restart a running service (or start a stopped one) so Redis uses the new settings.</summary>
    public bool Restart { get; set; }
    /// <summary>Where Redis listens and its password after the change, to check it answers.</summary>
    public string NewHost { get; set; } = "127.0.0.1";
    public int NewPort { get; set; }
    public string? NewPassword { get; set; }
    /// <summary>Set when restoring a backup: shown in the result.</summary>
    public string? RestoredFrom { get; set; }

    /// <summary>
    /// Set when the change log (append-only file) is turned on. Started with
    /// "appendonly yes" and no change log yet, Redis ignores dump.rdb and
    /// starts empty; so while Redis is stopped, the change log is started
    /// from the dump.rdb Redis has just written.
    /// </summary>
    public AppendOnlySeed? SeedAppendOnly { get; set; }

    /// <summary>
    /// Redis has no snapshot schedule now (save ""), so stopping it doesn't
    /// write dump.rdb: the SAVE before the stop must work, or nothing is changed.
    /// </summary>
    public bool SaveMustSucceed { get; set; }

    /// <summary>The new settings empty Redis on purpose (saving turned off): Redis may come back without keys.</summary>
    public bool MayStartEmpty { get; set; }

    /// <summary>
    /// Data files Redis must not load with the new settings (an old dump.rdb
    /// once saving is off, an old change log folder): renamed to
    /// "&lt;name&gt;.&lt;date&gt;.old" while Redis is stopped, never deleted.
    /// </summary>
    public List<string> SetAside { get; set; } = [];

    public bool NeedsStopFirst => Changes.Any(c => c.NeedsStopFirst) || NewCommandLinePort != null || SetAside.Count > 0 || SeedAppendOnly != null;
}

/// <summary>Where the change log goes and what it starts from.</summary>
internal sealed class AppendOnlySeed(string snapshot, string folder, string fileName)
{
    /// <summary>dump.rdb (redis.conf "dbfilename" in the data folder).</summary>
    public string Snapshot { get; } = snapshot;
    /// <summary>The change log folder (redis.conf "appenddirname" in the data folder).</summary>
    public string Folder { get; } = folder;
    /// <summary>The change log's base name (redis.conf "appendfilename"), such as appendonly.aof.</summary>
    public string FileName { get; } = fileName;

    /// <summary>The first file of the change log: a copy of dump.rdb.</summary>
    public string BaseFileName => FileName + ".1.base.rdb";
    public string ManifestFileName => FileName + ".manifest";

    /// <summary>
    /// Redis's list of change log files (since Redis 7): one base file in
    /// snapshot format. Redis adds the file for new changes when it starts.
    /// </summary>
    public string Manifest => $"file {BaseFileName} seq 1 type b\n";
}

using System.Globalization;

namespace RedisManager.Services;

/// <summary>One snapshot rule: save after so many seconds if at least so many keys changed.</summary>
internal readonly struct SaveRule(int seconds, int changes) : IEquatable<SaveRule>
{
    public int Seconds { get; } = seconds;
    public int Changes { get; } = changes;
    public bool Equals(SaveRule other) => Seconds == other.Seconds && Changes == other.Changes;
    public override bool Equals(object? obj) => obj is SaveRule other && Equals(other);
    public override int GetHashCode() => Seconds * 397 ^ Changes;
}

/// <summary>Who may connect: the "bind" line.</summary>
internal enum NetworkAccess
{
    /// <summary>bind 127.0.0.1 -::1 (the shipped redis.conf).</summary>
    ThisPcOnly,
    /// <summary>bind * -::* : every address of this PC, also ones added later.</summary>
    AllAddresses,
    /// <summary>Loopback plus chosen addresses of this PC.</summary>
    ChosenAddresses,
    /// <summary>Anything else (or no bind line): kept as it is.</summary>
    Custom
}

/// <summary>What Redis keeps on disk.</summary>
internal enum Persistence
{
    /// <summary>save "" and appendonly no: a pure cache, empty after every restart.</summary>
    None,
    /// <summary>RDB snapshots (dump.rdb), appendonly no.</summary>
    Snapshots,
    /// <summary>Snapshots plus the append-only file.</summary>
    SnapshotsAndLog,
    /// <summary>Append-only file without snapshot rules: kept as it is.</summary>
    LogOnly
}

/// <summary>
/// The settings the editor offers, read from and written to a redis.conf.
/// Anything not listed here is never touched.
/// </summary>
internal sealed class RedisSettings
{
    public const int MaxClientsLimit = 2000;
    public const int MinMemoryMb = 16;
    public const int MinPasswordLength = 16;

    public static readonly SaveRule[] DefaultSaveRules = [new(3600, 1), new(300, 100), new(60, 10000)];

    public static readonly string[] Policies =
    [
        "noeviction", "allkeys-lru", "allkeys-lfu", "allkeys-lrm", "allkeys-random",
        "volatile-lru", "volatile-lfu", "volatile-lrm", "volatile-random", "volatile-ttl"
    ];

    public static readonly string[] LogLevels = ["warning", "notice", "verbose", "debug"];

    public NetworkAccess Access { get; set; }
    /// <summary>The bind arguments as in the file (for Custom, and to show them).</summary>
    public List<string> BindArguments { get; set; } = [];
    /// <summary>For ChosenAddresses: the addresses besides loopback.</summary>
    public List<string> ChosenAddresses { get; set; } = [];
    public bool ProtectedModeOff { get; set; }

    public int Port { get; set; } = 6379;
    /// <summary>Seconds a client may be idle before Redis closes it; 0 = never.</summary>
    public int IdleTimeoutSeconds { get; set; }

    public string? Password { get; set; }
    /// <summary>The file has ACL users ("user" lines or "aclfile"): the password is managed there.</summary>
    public bool UsesAcl { get; set; }

    /// <summary>Memory limit in bytes; 0 = no limit.</summary>
    public long MaxMemoryBytes { get; set; }
    public string MaxMemoryText { get; set; } = "";
    public string Policy { get; set; } = "noeviction";

    public Persistence Persistence { get; set; }
    public List<SaveRule> SaveRules { get; set; } = [];

    public int MaxClients { get; set; } = 10000;
    /// <summary>How many numbered databases (0 to n-1) Redis offers; Redis's default is 16.</summary>
    public int Databases { get; set; } = 16;
    public string LogLevel { get; set; } = "notice";
    /// <summary>The "logfile" value; empty = standard output (RedisService's log files).</summary>
    public string LogFile { get; set; } = "";

    /// <summary>The snapshot file in the data folder ("dbfilename"; read only).</summary>
    public string DbFileName { get; set; } = "dump.rdb";
    /// <summary>The change log's folder in the data folder ("appenddirname"; read only).</summary>
    public string AppendDirName { get; set; } = "appendonlydir";
    /// <summary>The change log's base name ("appendfilename"; read only).</summary>
    public string AppendFileName { get; set; } = "appendonly.aof";

    /// <summary>The change log (append-only file) is on.</summary>
    public bool AppendOnly => Persistence is Persistence.SnapshotsAndLog or Persistence.LogOnly;

    /// <summary>Other files that redis.conf includes: settings there can override these.</summary>
    public List<string> Includes { get; set; } = [];

    public RedisSettings Clone()
    {
        var copy = (RedisSettings)MemberwiseClone();
        copy.BindArguments = [.. BindArguments];
        copy.ChosenAddresses = [.. ChosenAddresses];
        copy.SaveRules = [.. SaveRules];
        copy.Includes = [.. Includes];
        return copy;
    }

    public static RedisSettings Read(RedisConfigFile file)
    {
        var settings = new RedisSettings();

        var bind = file.Last("bind")?.Arguments.ToList();
        settings.BindArguments = bind ?? [];
        settings.Access = ClassifyBind(bind, out var chosen);
        settings.ChosenAddresses = chosen;
        settings.ProtectedModeOff = Value(file, "protected-mode")?.Equals("no", StringComparison.OrdinalIgnoreCase) == true;

        settings.Port = int.TryParse(Value(file, "port"), NumberStyles.None, CultureInfo.InvariantCulture, out var port) ? port : 6379;
        settings.IdleTimeoutSeconds = int.TryParse(Value(file, "timeout"), NumberStyles.None, CultureInfo.InvariantCulture, out var timeout) ? timeout : 0;

        var password = Value(file, "requirepass");
        settings.Password = string.IsNullOrEmpty(password) ? null : password;
        settings.UsesAcl = file.Has("user") || file.Has("aclfile");

        var maxMemory = Value(file, "maxmemory");
        settings.MaxMemoryText = maxMemory ?? "";
        settings.MaxMemoryBytes = maxMemory != null && TryParseMemory(maxMemory, out var bytes) ? bytes : 0;
        settings.Policy = Value(file, "maxmemory-policy")?.ToLowerInvariant() ?? "noeviction";

        settings.SaveRules = ReadSaveRules(file, out var saveLines);
        var aof = Value(file, "appendonly")?.Equals("yes", StringComparison.OrdinalIgnoreCase) == true;
        // No "save" line at all: Redis uses its built-in default schedule.
        if (saveLines == 0)
            settings.SaveRules = [.. DefaultSaveRules];
        settings.Persistence = settings.SaveRules.Count == 0
            ? (aof ? Persistence.LogOnly : Persistence.None)
            : (aof ? Persistence.SnapshotsAndLog : Persistence.Snapshots);

        settings.Databases = int.TryParse(Value(file, "databases"), NumberStyles.None, CultureInfo.InvariantCulture, out var databases) && databases > 0 ? databases : 16;
        settings.MaxClients = int.TryParse(Value(file, "maxclients"), NumberStyles.None, CultureInfo.InvariantCulture, out var clients) ? clients : 10000;
        settings.LogLevel = Value(file, "loglevel")?.ToLowerInvariant() ?? "notice";
        settings.LogFile = Value(file, "logfile") ?? "";
        settings.DbFileName = Value(file, "dbfilename") is { Length: > 0 } dbFile ? dbFile : "dump.rdb";
        settings.AppendDirName = Value(file, "appenddirname") is { Length: > 0 } appendDir ? appendDir : "appendonlydir";
        settings.AppendFileName = Value(file, "appendfilename") is { Length: > 0 } appendFile ? appendFile : "appendonly.aof";
        settings.Includes = file.All("include").Select(d => d.Value).ToList();
        return settings;
    }

    private static string? Value(RedisConfigFile file, string name)
    {
        var directive = file.Last(name);
        return directive == null || directive.Arguments.Count == 0 ? null : directive.Arguments[0];
    }

    private static List<SaveRule> ReadSaveRules(RedisConfigFile file, out int lines)
    {
        var rules = new List<SaveRule>();
        var all = file.All("save");
        lines = all.Count;
        foreach (var directive in all)
        {
            // save "" (or save with no rules) clears the rules set so far.
            if (directive.Arguments.Count == 0 || directive.Arguments.Count == 1 && directive.Arguments[0].Length == 0)
            {
                rules.Clear();
                continue;
            }
            for (var i = 0; i + 1 < directive.Arguments.Count; i += 2)
            {
                if (int.TryParse(directive.Arguments[i], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                    && int.TryParse(directive.Arguments[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var changes))
                    rules.Add(new SaveRule(seconds, changes));
            }
        }
        return rules;
    }

    public static readonly string[] LoopbackBind = ["127.0.0.1", "-::1"];
    public static readonly string[] AllBind = ["*", "-::*"];

    private static NetworkAccess ClassifyBind(List<string>? bind, out List<string> chosen)
    {
        chosen = [];
        if (bind == null || bind.Count == 0)
            return NetworkAccess.Custom; // Redis then listens on every address
        var plain = bind.Select(b => b.TrimStart('-')).ToList();
        if (plain.All(a => a is "127.0.0.1" or "::1") && plain.Contains("127.0.0.1"))
            return NetworkAccess.ThisPcOnly;
        if (plain.Any(a => a is "*" or "0.0.0.0") && plain.All(a => a is "*" or "0.0.0.0" or "::*" or "::"))
            return NetworkAccess.AllAddresses;
        if (plain.Contains("127.0.0.1") && plain.All(a => System.Net.IPAddress.TryParse(a, out var ip) && ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork || a == "::1"))
        {
            chosen = plain.Where(a => a is not "127.0.0.1" and not "::1").ToList();
            return NetworkAccess.ChosenAddresses;
        }
        return NetworkAccess.Custom;
    }

    /// <summary>The bind arguments for the chosen access.</summary>
    public List<string> BindFor()
    {
        return Access switch
        {
            NetworkAccess.ThisPcOnly => [.. LoopbackBind],
            NetworkAccess.AllAddresses => [.. AllBind],
            NetworkAccess.ChosenAddresses => ["127.0.0.1", "-::1", .. ChosenAddresses],
            _ => BindArguments
        };
    }

    /// <summary>True when Redis can be reached from other PCs with these settings.</summary>
    public bool ReachableFromNetwork => Access switch
    {
        NetworkAccess.ThisPcOnly => false,
        NetworkAccess.Custom => BindArguments.Count == 0
            || BindArguments.Select(b => b.TrimStart('-')).Any(a => !a.StartsWith("127.", StringComparison.Ordinal) && a != "::1" && a != "localhost"),
        _ => true
    };

    /// <summary>
    /// Writes the settings that differ from <paramref name="original"/> into
    /// the file. Settings that were not changed keep their lines untouched.
    /// </summary>
    public void WriteChanges(RedisSettings original, RedisConfigFile file, bool writePort)
    {
        if (Access != original.Access || !BindFor().SequenceEqual(original.BindFor()))
        {
            if (Access != NetworkAccess.Custom)
                file.Set("bind", BindFor().ToArray());
        }
        if (writePort && Port != original.Port)
            file.Set("port", Port.ToString(CultureInfo.InvariantCulture));
        if (IdleTimeoutSeconds != original.IdleTimeoutSeconds)
            file.Set("timeout", IdleTimeoutSeconds.ToString(CultureInfo.InvariantCulture));

        if (!UsesAcl && Password != original.Password)
        {
            if (Password == null)
                file.Remove("requirepass");
            else
                file.Set("requirepass", Password);
        }

        if (MaxMemoryBytes != original.MaxMemoryBytes)
        {
            if (MaxMemoryBytes == 0)
                file.Set("maxmemory", "0");
            else
                file.Set("maxmemory", FormatMemory(MaxMemoryBytes));
        }
        if (Policy != original.Policy)
            file.Set("maxmemory-policy", Policy);

        if (Persistence != original.Persistence || !SaveRules.SequenceEqual(original.SaveRules))
        {
            switch (Persistence)
            {
                case Persistence.None:
                    file.SetSaveRules([]);
                    file.Set("appendonly", "no");
                    break;
                case Persistence.Snapshots:
                    file.SetSaveRules(SaveRules);
                    file.Set("appendonly", "no");
                    break;
                case Persistence.SnapshotsAndLog:
                    file.SetSaveRules(SaveRules);
                    file.Set("appendonly", "yes");
                    break;
            }
        }

        if (Databases != original.Databases)
            file.Set("databases", Databases.ToString(CultureInfo.InvariantCulture));
        if (MaxClients != original.MaxClients)
            file.Set("maxclients", MaxClients.ToString(CultureInfo.InvariantCulture));
        if (LogLevel != original.LogLevel)
            file.Set("loglevel", LogLevel);
    }

    /// <summary>
    /// Reads a Redis memory size: 1k = 1000, 1kb = 1024, likewise m/mb and
    /// g/gb (case doesn't matter), plain numbers are bytes.
    /// </summary>
    public static bool TryParseMemory(string text, out long bytes)
    {
        bytes = 0;
        text = text.Trim().ToLowerInvariant();
        var suffixes = new[] { "gb", "mb", "kb", "g", "m", "k", "b" };
        var factors = new[] { 1L << 30, 1L << 20, 1L << 10, 1_000_000_000L, 1_000_000L, 1_000L, 1L };
        long factor = 1;
        for (var u = 0; u < suffixes.Length; u++)
        {
            var suffix = suffixes[u];
            var value = factors[u];
            if (text.EndsWith(suffix, StringComparison.Ordinal))
            {
                factor = value;
                text = text.Substring(0, text.Length - suffix.Length);
                break;
            }
        }
        if (!long.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            return false;
        try
        {
            bytes = checked(number * factor);
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }

    /// <summary>Whole gigabytes as "4gb", else megabytes as "512mb".</summary>
    public static string FormatMemory(long bytes) =>
        bytes % (1L << 30) == 0 ? $"{bytes >> 30}gb" : $"{(bytes + (1L << 20) - 1) >> 20}mb";

    /// <summary>"4 GB", "512 MB", "1.5 GB" for people.</summary>
    public static string DescribeMemory(long bytes)
    {
        if (bytes <= 0)
            return "no limit";
        if (bytes >= 1L << 30)
        {
            var gb = bytes / (double)(1L << 30);
            return (Math.Abs(gb - Math.Round(gb)) < 0.01 ? Math.Round(gb).ToString(CultureInfo.InvariantCulture) : gb.ToString("0.#", CultureInfo.InvariantCulture)) + " GB";
        }
        return $"{Math.Round(bytes / (double)(1L << 20)).ToString(CultureInfo.InvariantCulture)} MB";
    }

    public static string DescribeAccess(RedisSettings s) => s.Access switch
    {
        NetworkAccess.ThisPcOnly => "This PC only",
        NetworkAccess.AllAddresses => "This PC and the network (all addresses)",
        NetworkAccess.ChosenAddresses => "This PC and the network (" + string.Join(", ", s.ChosenAddresses) + ")",
        _ => s.BindArguments.Count == 0 ? "Custom: no bind line (all addresses)" : "Custom: bind " + string.Join(" ", s.BindArguments)
    };

    public static string DescribePolicy(string policy) => policy switch
    {
        "noeviction" => "Remove nothing; refuse new data with an error",
        "allkeys-lru" => "Remove the keys used least recently",
        "allkeys-lfu" => "Remove the keys used least often",
        "allkeys-lrm" => "Remove the keys changed least recently",
        "allkeys-random" => "Remove random keys",
        "volatile-lru" => "Remove keys with an expiry time, used least recently",
        "volatile-lfu" => "Remove keys with an expiry time, used least often",
        "volatile-lrm" => "Remove keys with an expiry time, changed least recently",
        "volatile-random" => "Remove random keys with an expiry time",
        "volatile-ttl" => "Remove keys with an expiry time, the ones expiring soonest first",
        _ => policy
    };

    public static string DescribePersistence(RedisSettings s) => s.Persistence switch
    {
        Persistence.None => "Don't save (data is lost at every restart)",
        Persistence.Snapshots => "Snapshots" + (s.SaveRules.SequenceEqual(DefaultSaveRules) ? "" : " (custom schedule)"),
        Persistence.SnapshotsAndLog => "Snapshots and change log",
        _ => "Change log only (custom)"
    };

    /// <summary>"after 1 h if at least 1 change; ..." for a save schedule.</summary>
    public static string DescribeSaveRules(IEnumerable<SaveRule> rules) =>
        string.Join("; ", rules.Select(r =>
            $"after {DescribeSeconds(r.Seconds)} if at least {r.Changes.ToString("N0", CultureInfo.InvariantCulture)} change{(r.Changes == 1 ? "" : "s")}"));

    public static string DescribeSeconds(int seconds) =>
        seconds % 3600 == 0 ? $"{seconds / 3600} h" : seconds % 60 == 0 ? $"{seconds / 60} min" : $"{seconds} s";

    public static string DescribeLogLevel(string level) => level switch
    {
        "warning" => "Warnings and errors only",
        "notice" => "Normal (recommended)",
        "verbose" => "Detailed",
        "debug" => "Everything (debugging only; very large logs)",
        "nothing" => "Nothing",
        _ => level
    };

    /// <summary>
    /// Characters allowed in a typed password: letters, digits and a few
    /// symbols that need no quoting in redis.conf, a Laravel .env file or a
    /// connection URL.
    /// </summary>
    public const string PasswordSymbols = "-_.~!@%*+=:,";

    public static string? CheckPassword(string password)
    {
        if (password.Length < MinPasswordLength)
            return $"The password must be at least {MinPasswordLength} characters long.";
        var bad = password.Where(c => !(c is >= 'a' and <= 'z' || c is >= 'A' and <= 'Z' || c is >= '0' and <= '9' || PasswordSymbols.IndexOf(c) >= 0)).Distinct().ToList();
        if (bad.Count > 0)
            return "The password may only contain letters A-Z, digits and " + string.Join(" ", PasswordSymbols.ToCharArray()) +
                   ". Not allowed: " + string.Join(" ", bad.Select(c => c == ' ' ? "space" : c.ToString())) + ".";
        return null;
    }

    /// <summary>32 random letters and digits from the system's secure random generator.</summary>
    public static string GeneratePassword()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789";
        var result = new char[32];
        using var random = System.Security.Cryptography.RandomNumberGenerator.Create();
        var buffer = new byte[1];
        for (var i = 0; i < result.Length;)
        {
            random.GetBytes(buffer);
            // Reject values that would make some letters more likely.
            if (buffer[0] >= 256 - 256 % alphabet.Length)
                continue;
            result[i++] = alphabet[buffer[0] % alphabet.Length];
        }
        return new string(result);
    }
}

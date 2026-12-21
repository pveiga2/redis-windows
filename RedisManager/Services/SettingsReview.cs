using System.Globalization;

namespace RedisManager.Services;

/// <summary>Where a service's port is set: in redis.conf, on RedisService's command line (--port), or on another wrapper's command line.</summary>
internal enum PortMode { InConfig, OnCommandLine, Fixed }

/// <summary>Another Redis service on this PC, as far as the settings checks care.</summary>
internal sealed class OtherService(string name, int? port, long memoryLimit)
{
    public string Name { get; } = name;
    public int? Port { get; } = port;
    /// <summary>Its memory limit in bytes: 0 = none, -1 = unknown.</summary>
    public long MemoryLimit { get; } = memoryLimit;

    public static OtherService From(RedisServiceInfo service)
    {
        long limit;
        try
        {
            limit = service.ConfigFile == null || !File.Exists(service.ConfigFile)
                ? -1
                : RedisSettings.Read(RedisConfigFile.Load(service.ConfigFile)).MaxMemoryBytes;
        }
        catch (Exception)
        {
            limit = -1;
        }
        return new OtherService(service.Name, service.Port, limit);
    }
}

/// <summary>Errors (Save stays off) and warnings, for the message band.</summary>
internal sealed class CheckResult
{
    public List<string> Errors { get; } = [];
    public List<string> Warnings { get; } = [];
    public bool Ok => Errors.Count == 0;
}

/// <summary>Everything the settings checks need to know besides the settings themselves.</summary>
internal sealed class EditorContext
{
    public RedisServiceInfo Service { get; set; } = null!;
    /// <summary>redis.conf as it was read.</summary>
    public byte[] OriginalBytes { get; set; } = [];
    public RedisConfigFile File { get; set; } = null!;
    public RedisSettings Original { get; set; } = null!;
    public PortMode PortMode { get; set; }
    public IReadOnlyList<OtherService> Others { get; set; } = [];
    public ICollection<int> ListeningPorts { get; set; } = [];
    /// <summary>This PC's memory in bytes; 0 if unknown.</summary>
    public long TotalMemory { get; set; }
    /// <summary>The databases that hold keys now; null when Redis doesn't answer.</summary>
    public IReadOnlyList<int>? UsedDatabases { get; set; }
    /// <summary>Redis answers CONFIG GET (CONFIG is not renamed or disabled).</summary>
    public bool ConfigCommandWorks { get; set; }
    /// <summary>Lines Redis would refuse (see <see cref="RedisConfigFile.Problems"/>).</summary>
    public List<string> FileProblems { get; set; } = [];

    public static EditorContext Create(RedisServiceInfo service, byte[] configBytes, IReadOnlyList<OtherService> others,
        ICollection<int> listeningPorts, long totalMemory, IReadOnlyList<int>? usedDatabases, bool configCommandWorks)
    {
        var file = RedisConfigFile.Parse(configBytes);
        return new EditorContext
        {
            Service = service,
            OriginalBytes = configBytes,
            File = file,
            Original = RedisSettings.Read(file),
            PortMode = !service.PortOnCommandLine ? PortMode.InConfig
                : service.Kind == ServiceKind.RedisService ? PortMode.OnCommandLine
                : PortMode.Fixed,
            Others = others,
            ListeningPorts = listeningPorts,
            TotalMemory = totalMemory,
            UsedDatabases = usedDatabases,
            ConfigCommandWorks = configCommandWorks,
            FileProblems = file.Problems()
        };
    }

    /// <summary>The port Redis listens on now (command line or redis.conf).</summary>
    public int CurrentPort => Service.PortOnCommandLine && Service.Port is int p ? p : Original.Port;

    /// <summary>A file or folder in the data folder, or null if the data folder is unknown.</summary>
    public string? DataPath(string name)
    {
        if (string.IsNullOrEmpty(Service.DataFolder))
            return null;
        try { return Path.Combine(Service.DataFolder, name); }
        catch (ArgumentException) { return null; }
    }
}

/// <summary>What the settings window shows that is not a setting itself.</summary>
internal sealed class EditorInput
{
    /// <summary>"This PC and the network" is chosen but no address is ticked.</summary>
    public bool NetworkWithoutAddress { get; set; }
    public bool PasswordOn { get; set; }
    public string PasswordText { get; set; } = "";
    public string ConfirmText { get; set; } = "";
    public bool LimitMemory { get; set; }
}

/// <summary>
/// The rules of the settings window: what is an error (Save stays off), what
/// deserves a warning, what the review lists, and how the change is applied.
/// Kept apart from the window so they can be tested.
/// </summary>
internal static class SettingsReview
{
    public static CheckResult Check(EditorContext context, RedisSettings s, EditorInput input)
    {
        var result = new CheckResult();
        var errors = result.Errors;
        var warnings = result.Warnings;
        var original = context.Original;

        if (context.FileProblems.Count > 0)
            errors.Add("redis.conf has lines with quotes Redis can't read, so Redis would not start with it: " +
                       string.Join("; ", context.FileProblems) + ". Correct them in Notepad (Open in Notepad), then open the settings again.");

        // Connections
        if (input.NetworkWithoutAddress)
            errors.Add("Connections: tick at least one address that other computers should use, or choose \"This PC only\".");
        if (s.ReachableFromNetwork && s.Password == null && !s.UsesAcl)
            errors.Add("Connections: Redis can be reached from the network, so it needs a password. Set one on the Password tab.");
        if (s.ReachableFromNetwork && s.Access != original.Access)
            warnings.Add($"Other computers can connect once Windows Firewall allows port {s.Port}; Redis Manager doesn't change the firewall.");
        var portChanged = s.Port != context.CurrentPort;
        if (portChanged)
        {
            var owner = context.Others.FirstOrDefault(o => o.Port == s.Port);
            if (owner != null)
                errors.Add($"Port {s.Port} is already used by the Redis service \"{owner.Name}\".");
            else if (context.ListeningPorts.Contains(s.Port))
                errors.Add($"Port {s.Port}: another program on this PC listens on it right now, so Redis could not start. Choose another port.");
            warnings.Add($"Change REDIS_PORT to {s.Port} in the website's .env file too.");
        }

        // Password
        if (input.PasswordOn && !original.UsesAcl)
        {
            var changed = s.Password != original.Password;
            if (input.PasswordText.Length == 0)
                errors.Add("Password: enter a password, or untick \"Require a password\".");
            else if (changed && RedisSettings.CheckPassword(input.PasswordText) is { } problem)
                errors.Add("Password: " + problem);
            else if (input.PasswordText != input.ConfirmText)
                errors.Add("Password: the two passwords are not the same.");
            else if (!changed && RedisSettings.CheckPassword(input.PasswordText) != null)
                warnings.Add($"The current password is weak (shorter than {RedisSettings.MinPasswordLength} characters or unusual characters). Consider generating a new one.");
            if (changed && errors.Count == 0)
                warnings.Add("Change REDIS_PASSWORD in the website's .env file to the new password at the same time.");
        }
        else if (!original.UsesAcl && original.Password != null)
        {
            warnings.Add("Redis will accept connections without a password.");
        }

        // Memory
        var total = context.TotalMemory;
        if (input.LimitMemory)
        {
            if (s.MaxMemoryBytes < (long)RedisSettings.MinMemoryMb << 20)
                errors.Add($"Memory: the limit must be at least {RedisSettings.MinMemoryMb} MB.");
            else if (total > 0 && s.MaxMemoryBytes > total)
                errors.Add($"Memory: the limit is more than this PC has ({RedisSettings.DescribeMemory(total)}).");
            else if (total > 0)
            {
                var all = s.MaxMemoryBytes + context.Others.Where(o => o.MemoryLimit > 0).Sum(o => o.MemoryLimit);
                if (all > total * 3 / 4)
                    warnings.Add($"All Redis services together may use {RedisSettings.DescribeMemory(all)}, more than 3/4 of this PC's {RedisSettings.DescribeMemory(total)}. Windows and the website need memory too.");
                if (s.Persistence != Persistence.None && s.MaxMemoryBytes * 2 > total * 9 / 10)
                    warnings.Add("Each snapshot needs a second copy of the data in memory on Windows. With this limit, a snapshot may fail when Redis is full.");
            }
        }
        else
        {
            warnings.Add("No memory limit: Redis may use all the memory of this PC. A limit is recommended.");
        }

        // Saving data
        if (s.Persistence == Persistence.None && original.Persistence != Persistence.None)
            warnings.Add($"Redis will not save any data: after every restart it starts empty, and users are logged out if sessions are stored in it. The current {original.DbFileName} is put aside (renamed, not deleted), so Redis can't load old data from it later.");
        if (AppendOnlyProblem(context, original, s) is { } appendOnly)
            errors.Add(appendOnly);
        else if (TurnsOnAppendOnly(original, s) && context.ConfigCommandWorks)
            warnings.Add("Redis first writes all its data into the change log; with much data that takes a while.");

        // General
        var highestUsed = context.UsedDatabases is { Count: > 0 } ? context.UsedDatabases.Max() : -1;
        if (highestUsed >= s.Databases)
            errors.Add($"Databases: database {highestUsed} holds data now, so Redis needs at least {highestUsed + 1}. With fewer, Redis would refuse to start, because its saved data uses that number.");
        else if (s.Databases < original.Databases && context.UsedDatabases == null)
            warnings.Add($"Redis isn't answering now, so Redis Manager can't check which databases hold data. If saved data uses database {s.Databases} or higher, Redis won't start, and the previous settings are put back.");
        if (s.Databases < original.Databases && errors.Count == 0)
            warnings.Add($"Apps must only use databases 0 to {s.Databases - 1} (in Laravel: REDIS_DB and REDIS_CACHE_DB in .env). A higher number gives them an error.");
        if (s.MaxClients > RedisSettings.MaxClientsLimit)
            errors.Add($"Clients: at most {RedisSettings.MaxClientsLimit:N0} on Windows (this build serves about 2,040 connections at once).");

        if (original.Includes.Count > 0)
            warnings.Add($"redis.conf includes other files ({string.Join(", ", original.Includes)}); settings in them may override the ones here.");
        return result;
    }

    private static bool TurnsOnAppendOnly(RedisSettings before, RedisSettings after) => !before.AppendOnly && after.AppendOnly;

    /// <summary>
    /// Why the change log can't be turned on safely now, or null. Started with
    /// "appendonly yes" and no change log yet, Redis ignores dump.rdb and
    /// starts empty; so the log is turned on while Redis runs (CONFIG SET),
    /// which needs a running Redis whose CONFIG command works, unless there
    /// is no data to lose.
    /// </summary>
    public static string? AppendOnlyProblem(EditorContext context, RedisSettings before, RedisSettings after)
    {
        if (!TurnsOnAppendOnly(before, after) || context.ConfigCommandWorks)
            return null;
        const string why = "Started with the change log on, Redis reads only the change log, which doesn't exist yet, and ignores the saved snapshot: it would start EMPTY.";
        if (context.UsedDatabases != null)
        {
            if (context.UsedDatabases.Count == 0)
                return null; // Redis runs and holds no data: nothing to lose
            return $"Saving data: the change log can't be turned on without losing the data now in Redis. {why} " +
                   "Redis Manager turns it on safely only with Redis's CONFIG command, which this redis.conf renames or turns off. Keep the current choice, or ask an administrator.";
        }
        var snapshot = context.DataPath(before.DbFileName);
        if (snapshot == null)
            return $"Saving data: Redis isn't answering and its data folder is unknown, so Redis Manager can't check for saved data. {why} Start the service first.";
        if (File.Exists(snapshot))
            return $"Saving data: start the service first. {why} With Redis running, Redis Manager turns the log on without losing the data in {snapshot}.";
        return null; // no data to lose
    }

    /// <summary>The list for the review: what changes, from what to what.</summary>
    public static List<SettingChange> Changes(EditorContext context, RedisSettings before, RedisSettings after)
    {
        var list = new List<SettingChange>();
        void Add(string setting, string a, string b, bool stopFirst = false)
        {
            if (a != b)
                list.Add(new SettingChange(setting, a, b, stopFirst));
        }
        Add("Who can connect", RedisSettings.DescribeAccess(before), RedisSettings.DescribeAccess(after), stopFirst: true);
        if (context.PortMode != PortMode.Fixed)
            Add("Port", context.CurrentPort.ToString(CultureInfo.InvariantCulture), after.Port.ToString(CultureInfo.InvariantCulture), stopFirst: true);
        Add("Close idle connections after", DescribeTimeout(before.IdleTimeoutSeconds), DescribeTimeout(after.IdleTimeoutSeconds));
        if (!before.UsesAcl && before.Password != after.Password)
            list.Add(new SettingChange("Password", before.Password == null ? "none" : "set", after.Password == null ? "none" : before.Password == null ? "set" : "changed", true));
        Add("Memory limit", RedisSettings.DescribeMemory(before.MaxMemoryBytes), RedisSettings.DescribeMemory(after.MaxMemoryBytes));
        Add("When the limit is reached", RedisSettings.DescribePolicy(before.Policy), RedisSettings.DescribePolicy(after.Policy));
        // Turning saving off puts dump.rdb aside, which needs Redis stopped.
        Add("Saving data", RedisSettings.DescribePersistence(before), RedisSettings.DescribePersistence(after),
            stopFirst: after.Persistence == Persistence.None && before.Persistence != Persistence.None);
        Add("Number of databases", before.Databases.ToString(CultureInfo.InvariantCulture), after.Databases.ToString(CultureInfo.InvariantCulture));
        Add("Clients at most", before.MaxClients.ToString("N0", CultureInfo.InvariantCulture), after.MaxClients.ToString("N0", CultureInfo.InvariantCulture));
        Add("Log detail", RedisSettings.DescribeLogLevel(before.LogLevel), RedisSettings.DescribeLogLevel(after.LogLevel));
        return list;
    }

    /// <summary>The plan for saving settings changed in the window.</summary>
    public static SavePlan Plan(EditorContext context, RedisSettings settings)
    {
        var file = context.File.Clone();
        settings.WriteChanges(context.Original, file, writePort: context.PortMode == PortMode.InConfig);
        var plan = NewPlan(context, file.ToBytes(), settings, Changes(context, context.Original, settings));
        plan.NewCommandLinePort = context.PortMode == PortMode.OnCommandLine && settings.Port != context.CurrentPort ? settings.Port : null;
        plan.NewPort = context.PortMode == PortMode.Fixed ? context.CurrentPort : settings.Port;
        return plan;
    }

    /// <summary>The plan for putting a backup back as the whole redis.conf.</summary>
    public static SavePlan RestorePlan(EditorContext context, byte[] backupBytes, string backupPath, DateTime backupTime)
    {
        var restored = RedisSettings.Read(RedisConfigFile.Parse(backupBytes));
        // A port on the command line wins over the file: the backup can't change it.
        if (context.PortMode != PortMode.InConfig)
            restored.Port = context.CurrentPort;
        var changes = Changes(context, context.Original, restored);
        changes.Add(new SettingChange("Whole file", "current redis.conf", $"backup of {backupTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)}",
            needsStopFirst: true));
        var plan = NewPlan(context, backupBytes, restored, changes);
        plan.NewPort = context.PortMode == PortMode.InConfig ? restored.Port : context.CurrentPort;
        plan.RestoredFrom = backupPath;
        return plan;
    }

    private static SavePlan NewPlan(EditorContext context, byte[] newBytes, RedisSettings settings, List<SettingChange> changes)
    {
        var original = context.Original;
        var plan = new SavePlan
        {
            Service = context.Service,
            ConfigFile = context.Service.ConfigFile!,
            OriginalBytes = context.OriginalBytes,
            NewBytes = newBytes,
            Changes = changes,
            NewHost = ConnectHost(settings.BindFor()),
            NewPassword = settings.UsesAcl ? context.Service.Password : settings.Password
        };

        if (TurnsOnAppendOnly(original, settings))
        {
            if (context.ConfigCommandWorks)
                plan.TurnOnAppendOnlyLive = true;
            // Else nothing is lost (see AppendOnlyProblem); an old change log
            // left in the data folder would bring back old data.
            else if (context.DataPath(settings.AppendDirName) is { } oldLog)
                plan.SetAside.Add(oldLog);
        }
        if (settings.Persistence == Persistence.None && original.Persistence != Persistence.None
            && context.DataPath(original.DbFileName) is { } snapshot)
            plan.SetAside.Add(snapshot);
        return plan;
    }

    /// <summary>The address to check Redis on, from the bind addresses (as RedisService picks it).</summary>
    public static string ConnectHost(IEnumerable<string> bind)
    {
        var addresses = bind.Select(b => b.TrimStart('-')).Where(a => a.Length > 0).ToList();
        if (addresses.Count == 0 || addresses.Any(a => a is "*" or "0.0.0.0" or "::*" or "::"))
            return "127.0.0.1";
        return addresses.FirstOrDefault(a => a.StartsWith("127.", StringComparison.Ordinal)) ?? addresses[0];
    }

    public static string DescribeTimeout(int seconds) => seconds == 0 ? "never" : $"{seconds} s";
}

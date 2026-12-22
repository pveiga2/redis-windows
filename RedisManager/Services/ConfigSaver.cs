using System.Globalization;
using System.ServiceProcess;
using System.Text.RegularExpressions;

namespace RedisManager.Services;

/// <summary>
/// Saves a changed redis.conf safely: checks nobody changed the file
/// meanwhile, stops Redis first when the change needs it, keeps a dated
/// backup, writes the file, restarts, checks Redis answers, and puts the
/// backup back if Redis doesn't come up with the new settings. Whatever
/// fails, the message says plainly what state things are in.
/// </summary>
internal static class ConfigSaver
{
    public const int BackupsKept = 20;
    private const string BackupTimeFormat = "yyyy-MM-dd_HHmmss";

    public static OperationResult Apply(SavePlan plan, IProgress<string> progress, IServiceControl control)
    {
        var service = plan.Service;
        progress.Report("Checking that redis.conf was not changed meanwhile...");
        var current = File.ReadAllBytes(plan.ConfigFile);
        if (!current.SequenceEqual(plan.OriginalBytes))
            throw new OperationFailedException(
                $"Nothing was changed: {plan.ConfigFile} was changed by someone else after you opened the settings. Close the settings window and open it again to see the current values.");

        var status = control.Status(service.Name)
            ?? throw new OperationFailedException($"Nothing was changed: the service {service.Name} does not exist any more. Click Refresh.");
        if (status != ServiceControllerStatus.Running && status != ServiceControllerStatus.Stopped)
            throw new OperationFailedException(
                $"Nothing was changed: {service.Name} is {Describe(status)} right now. Wait until it has finished, click Refresh, and save again.");
        var wasRunning = status == ServiceControllerStatus.Running;
        if (wasRunning && !plan.Restart && plan.NeedsStopFirst)
            throw new OperationFailedException(
                "Nothing was changed: these settings can only be changed together with a restart (the service reads the address, port and password from redis.conf to stop Redis, and old data files can only be put aside while Redis is stopped).");

        // 1. While Redis still runs: how many keys it holds (to check it
        // doesn't come back empty), and, before the change log is started
        // from dump.rdb, a fresh dump.rdb.
        long? keysBefore = null;
        if (wasRunning && plan.Restart)
            keysBefore = control.KeyCount(service);
        if (wasRunning && plan.SeedAppendOnly != null)
        {
            progress.Report("Redis is saving all its data to dump.rdb...");
            var saveProblem = control.Save(service);
            if (saveProblem != null && plan.SaveMustSucceed && keysBefore != 0)
                throw new OperationFailedException(
                    $"Nothing was changed: Redis could not save its data before turning on the change log ({saveProblem}). Without that save, the data in Redis would be lost.");
        }

        // Undoes what was done so far, for the "nothing was changed" errors below.
        var stopped = false;
        void UndoBeforeWrite()
        {
            if (stopped)
                TryStart(control, service, progress); // starts with the unchanged redis.conf
        }

        // 2. Stop, with the settings Redis runs with now: RedisService reads
        // them from the file it is about to replace.
        if (wasRunning && plan.Restart)
        {
            try
            {
                control.Stop(service, progress);
            }
            catch (Exception ex)
            {
                UndoBeforeWrite();
                throw new OperationFailedException($"Nothing was changed, because {service.Name} did not stop. {Describe(ex)}", (ex as OperationFailedException)?.Details);
            }
            stopped = true;
        }

        // 3. Backup.
        progress.Report("Making a backup of redis.conf...");
        string backup;
        try
        {
            backup = CreateBackup(plan.ConfigFile, control);
        }
        catch (Exception ex)
        {
            UndoBeforeWrite();
            throw new OperationFailedException(
                $"Nothing was changed: the backup of redis.conf could not be made ({Describe(ex)}){(stopped ? $" {service.Name} was started again with its settings." : "")}");
        }

        // 4. Old data files out of the way, then the new file and command line.
        var setAside = new List<KeyValuePair<string, string>>();
        string? seeded = null;
        string? oldImagePath = null;
        try
        {
            foreach (var path in plan.SetAside)
            {
                var target = SetAside(path);
                if (target != null)
                {
                    progress.Report($"Putting {Path.GetFileName(path)} aside as {Path.GetFileName(target)}...");
                    setAside.Add(new KeyValuePair<string, string>(path, target));
                }
            }
            if (plan.SeedAppendOnly is { } seed && File.Exists(seed.Snapshot))
            {
                progress.Report($"Starting the change log from {Path.GetFileName(seed.Snapshot)}...");
                SeedAppendOnly(seed);
                seeded = seed.Folder;
            }
            progress.Report("Writing redis.conf...");
            WriteKeepingPermissions(plan.ConfigFile, plan.NewBytes);
            if (plan.NewCommandLinePort is int newPort)
            {
                progress.Report($"Changing the service's port to {newPort}...");
                oldImagePath = ChangeCommandLinePort(service, newPort, control);
            }
        }
        catch (Exception ex)
        {
            // Half-written change: put the old file, command line and data files back.
            var restoreError = TryRestore(plan.ConfigFile, plan.OriginalBytes, service, oldImagePath, control);
            var notBack = PutBack(setAside, seeded);
            if (restoreError == null)
                UndoBeforeWrite();
            throw new OperationFailedException(
                restoreError == null
                    ? $"The settings could not be saved: {Describe(ex)} Nothing was changed.{(stopped ? $" {service.Name} was started again with its settings." : "")}"
                    : $"The settings could not be saved ({Describe(ex)}), and the previous redis.conf could not be put back either ({restoreError}). " +
                      $"Copy the backup {backup} over {plan.ConfigFile} by hand before starting {service.Name}.",
                notBack);
        }
        PruneBackups(plan.ConfigFile);

        var changeList = string.Join("\r\n", plan.Changes.Select(c => $"  {c.Setting}: {c.Before}  ->  {c.After}"));
        var details = (plan.RestoredFrom != null ? $"Restored from {plan.RestoredFrom}.\r\n" : "") +
                      $"Backup of the previous redis.conf: {backup}\r\n" +
                      string.Concat(setAside.Select(p => $"Put aside (Redis must not load it with the new settings): {p.Key} -> {p.Value}\r\n")) +
                      (seeded != null ? $"Change log started from {plan.SeedAppendOnly!.Snapshot}: {seeded}\r\n" : "") +
                      $"\r\nChanged:\r\n{changeList}";

        if (!plan.Restart)
        {
            return new OperationResult(
                wasRunning
                    ? "Settings saved. Redis keeps using the old ones until the service is restarted."
                    : "Settings saved. Redis uses them when the service starts.",
                null, details);
        }

        // 5. Start with the new settings and check that Redis answers.
        var updated = WithConnection(service, plan.NewHost, plan.NewPort, plan.NewPassword);
        string? failure = null;
        string? startDetails = null;
        try
        {
            var started = control.Start(updated, progress);
            if (started.Warning != null)
                failure = started.Warning;
        }
        catch (OperationFailedException ex)
        {
            failure = ex.Message;
            startDetails = ex.Details;
        }
        catch (Exception ex)
        {
            failure = Describe(ex);
        }

        // Redis answers; check it didn't come up empty (a key or two may
        // expire during the restart, so only "none at all" counts).
        if (failure == null && keysBefore > 0 && !plan.MayStartEmpty)
        {
            var keysAfter = control.KeyCount(updated);
            if (keysAfter == 0)
                failure = $"Redis started without any keys; before the restart it had {keysBefore:N0}.";
        }

        if (failure == null)
        {
            return new OperationResult(
                $"Settings saved and {service.Name} restarted; Redis answers on port {plan.NewPort}.", null, details);
        }

        // 6. Redis did not come up with the new settings: undo.
        progress.Report("Redis did not start with the new settings; putting the previous redis.conf back...");
        var log = LogTail(updated);
        try
        {
            if (control.Status(service.Name) is not ServiceControllerStatus.Stopped and not null)
                control.Stop(updated, progress);
        }
        catch (Exception)
        {
            // Reported below through the start result.
        }
        var restoreFailure = TryRestore(plan.ConfigFile, plan.OriginalBytes, service, oldImagePath, control);
        var dataNotBack = PutBack(setAside, seeded);
        var report =
            $"What went wrong: {failure}\r\n" +
            (startDetails != null ? startDetails + "\r\n" : "") +
            (log != null ? $"\r\nLast lines of the Redis log:\r\n{log}\r\n" : "") +
            (dataNotBack != null ? $"\r\n{dataNotBack}\r\n" : "") +
            $"\r\nThe settings that were tried:\r\n{changeList}";

        if (restoreFailure != null)
        {
            throw new OperationFailedException(
                $"Redis did not start with the new settings, and the previous redis.conf could NOT be put back ({restoreFailure}). " +
                $"{service.Name} is stopped. Copy the backup {backup} over {plan.ConfigFile} by hand, then start the service.",
                report);
        }

        string undone;
        if (wasRunning)
        {
            try
            {
                var restarted = control.Start(service, progress);
                undone = restarted.Warning == null
                    ? $"{service.Name} is running again with the previous settings."
                    : $"{service.Name} was started again with the previous settings, but: {restarted.Warning}";
            }
            catch (Exception ex)
            {
                undone = $"{service.Name} could not be started again with the previous settings either: {Describe(ex)}";
            }
        }
        else
        {
            undone = $"{service.Name} is stopped, with the previous settings.";
        }

        throw new OperationFailedException(
            $"Redis did not start with the new settings, so they were undone. {undone}",
            report + $"\r\n\r\nThe file with the new settings was not kept; the previous one was backed up to {backup}.");
    }

    private static string Describe(Exception ex) => ex is OperationFailedException ? ex.Message : ErrorText.Describe(ex);

    private static string Describe(ServiceControllerStatus status) => status switch
    {
        ServiceControllerStatus.StartPending => "starting",
        ServiceControllerStatus.StopPending => "stopping",
        ServiceControllerStatus.Paused => "paused",
        ServiceControllerStatus.PausePending => "pausing",
        ServiceControllerStatus.ContinuePending => "resuming",
        _ => status.ToString().ToLowerInvariant()
    };

    private static void TryStart(IServiceControl control, RedisServiceInfo service, IProgress<string> progress)
    {
        try { control.Start(service, progress); }
        catch (Exception) { /* the caller reports the original error */ }
    }

    /// <summary>Puts the previous file and command line back; returns what failed, or null.</summary>
    private static string? TryRestore(string configFile, byte[] original, RedisServiceInfo service, string? oldImagePath, IServiceControl control)
    {
        string? failure = null;
        try
        {
            // A write that failed may have left the file as it was.
            if (!File.Exists(configFile) || !File.ReadAllBytes(configFile).SequenceEqual(original))
                WriteKeepingPermissions(configFile, original);
        }
        catch (Exception ex)
        {
            failure = ErrorText.Describe(ex);
        }
        if (oldImagePath != null)
        {
            // The description too: it may name the port.
            try { control.SetCommandLine(service.Name, oldImagePath, service.Description.Length > 0 ? service.Description : null); }
            catch (Exception ex) { failure = (failure != null ? failure + " " : "") + $"The service's command line could not be put back: {Describe(ex)}"; }
        }
        return failure;
    }

    /// <summary>
    /// Renames a data file or folder Redis must not load to
    /// "&lt;name&gt;.&lt;date&gt;.old". Returns the new path, or null if there was nothing.
    /// </summary>
    public static string? SetAside(string path)
    {
        var isFile = File.Exists(path);
        if (!isFile && !Directory.Exists(path))
            return null;
        var stamp = DateTime.Now.ToString(BackupTimeFormat, CultureInfo.InvariantCulture);
        var target = $"{path}.{stamp}.old";
        for (var i = 2; File.Exists(target) || Directory.Exists(target); i++)
            target = $"{path}.{stamp}-{i}.old";
        if (isFile)
            File.Move(path, target);
        else
            Directory.Move(path, target);
        return target;
    }

    /// <summary>
    /// Undoes <see cref="SeedAppendOnly"/> (the change log made here is put
    /// aside, not deleted) and moves set-aside files back where nothing took
    /// their place; returns a note about what couldn't be, or null.
    /// </summary>
    private static string? PutBack(List<KeyValuePair<string, string>> setAside, string? seeded)
    {
        var notes = new List<string>();
        if (seeded != null)
        {
            try { SetAside(seeded); }
            catch (Exception ex) { notes.Add($"The change log made from dump.rdb, {seeded}, could not be put aside: {ErrorText.Describe(ex)}"); }
        }
        foreach (var pair in Enumerable.Reverse(setAside))
        {
            try
            {
                if (File.Exists(pair.Key) || Directory.Exists(pair.Key))
                    notes.Add($"{pair.Key} exists again, so the previous one stays at {pair.Value}.");
                else if (File.Exists(pair.Value))
                    File.Move(pair.Value, pair.Key);
                else
                    Directory.Move(pair.Value, pair.Key);
            }
            catch (Exception ex)
            {
                notes.Add($"{pair.Value} could not be renamed back to {pair.Key}: {ErrorText.Describe(ex)}");
            }
        }
        return notes.Count == 0 ? null : string.Join("\r\n", notes);
    }

    /// <summary>
    /// Starts the change log from dump.rdb, without Redis: a new change log
    /// folder holding a copy of dump.rdb as its base file and Redis's list of
    /// files (the manifest). Redis loads the base file at start, as it loads a
    /// change log it wrote itself (aof-use-rdb-preamble), then logs new changes.
    /// The folder must not exist yet (an old one is put aside first).
    /// </summary>
    public static void SeedAppendOnly(AppendOnlySeed seed)
    {
        if (Directory.Exists(seed.Folder) || File.Exists(seed.Folder))
            throw new IOException($"{seed.Folder} already exists.");
        var temp = seed.Folder + ".new";
        if (Directory.Exists(temp))
            Directory.Delete(temp, recursive: true);
        Directory.CreateDirectory(temp);
        File.Copy(seed.Snapshot, Path.Combine(temp, seed.BaseFileName));
        File.WriteAllText(Path.Combine(temp, seed.ManifestFileName), seed.Manifest, new System.Text.UTF8Encoding(false));
        // Complete or not there at all.
        Directory.Move(temp, seed.Folder);
    }

    private static RedisServiceInfo WithConnection(RedisServiceInfo service, string host, int port, string? password) => new()
    {
        Name = service.Name,
        DisplayName = service.DisplayName,
        Kind = service.Kind,
        ProgramFolder = service.ProgramFolder,
        ConfigFile = service.ConfigFile,
        ConfigFileExists = service.ConfigFileExists,
        DataFolder = service.DataFolder,
        LogFolder = service.LogFolder,
        RedisLogFile = service.RedisLogFile,
        ShutdownTimeoutSeconds = service.ShutdownTimeoutSeconds,
        Host = host,
        Port = port,
        Password = password
    };

    /// <summary>
    /// Replaces the file's content in place, so its owner and permissions
    /// (the service account was given access at install) stay as they are.
    /// Written to a temporary file first, so a full disk can't leave half a file.
    /// </summary>
    public static void WriteKeepingPermissions(string path, byte[] bytes)
    {
        var temp = path + ".saving";
        File.WriteAllBytes(temp, bytes);
        try
        {
            File.Replace(temp, path, null, ignoreMetadataErrors: true);
        }
        catch (PlatformNotSupportedException)
        {
            File.Copy(temp, path, overwrite: true);
            File.Delete(temp);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    /// <summary>Copies redis.conf to redis.conf.yyyy-MM-dd_HHmmss.bak with the same permissions (it may hold a password).</summary>
    public static string CreateBackup(string configFile, IServiceControl control)
    {
        var stamp = DateTime.Now.ToString(BackupTimeFormat, CultureInfo.InvariantCulture);
        var backup = $"{configFile}.{stamp}.bak";
        for (var i = 2; File.Exists(backup); i++)
            backup = $"{configFile}.{stamp}-{i}.bak";
        File.Copy(configFile, backup);
        control.CopyPermissions(configFile, backup);
        return backup;
    }

    public sealed class Backup(string path, DateTime time, long size)
    {
        public string Path { get; } = path;
        public DateTime Time { get; } = time;
        public long Size { get; } = size;
    }

    /// <summary>Backups made by this editor, newest first.</summary>
    public static List<Backup> ListBackups(string configFile)
    {
        var folder = Path.GetDirectoryName(configFile);
        var name = Path.GetFileName(configFile);
        var list = new List<Backup>();
        if (folder == null || !Directory.Exists(folder))
            return list;
        var pattern = new Regex("^" + Regex.Escape(name) + @"\.(\d{4}-\d{2}-\d{2}_\d{6})(-\d+)?\.bak$", RegexOptions.IgnoreCase);
        foreach (var file in Directory.EnumerateFiles(folder, name + ".*.bak"))
        {
            var match = pattern.Match(Path.GetFileName(file));
            if (!match.Success || !DateTime.TryParseExact(match.Groups[1].Value, BackupTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
                continue;
            long size;
            try { size = new FileInfo(file).Length; }
            catch (Exception) { continue; }
            list.Add(new Backup(file, time, size));
        }
        return list.OrderByDescending(b => b.Time).ThenByDescending(b => b.Path, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static void PruneBackups(string configFile)
    {
        foreach (var old in ListBackups(configFile).Skip(BackupsKept))
        {
            try { File.Delete(old.Path); }
            catch (Exception) { /* kept; harmless */ }
        }
    }

    /// <summary>
    /// Sets a new --port on a RedisService service's command line (and in its
    /// description, if that names the port). Returns the old command line.
    /// </summary>
    public static string ChangeCommandLinePort(RedisServiceInfo service, int port, IServiceControl control)
    {
        var oldPath = service.ImagePath;
        var newPath = WithPort(oldPath, port)
            ?? throw new OperationFailedException($"The command line of {service.Name} has no --port to change.");
        string? description = null;
        if (service.Port is int oldPort && service.Description.Length > 0)
        {
            var portWord = new Regex($@"\bport {oldPort}\b");
            if (portWord.IsMatch(service.Description))
                description = portWord.Replace(service.Description, $"port {port}");
        }
        control.SetCommandLine(service.Name, newPath, description);
        return oldPath;
    }

    /// <summary>The command line with its --port value changed, or null if it has none.</summary>
    public static string? WithPort(string commandLine, int port)
    {
        var pattern = new Regex(@"(?<=(^|\s)--port\s+)\d+(?=\s|$)");
        return pattern.IsMatch(commandLine) ? pattern.Replace(commandLine, port.ToString(CultureInfo.InvariantCulture), 1) : null;
    }

    /// <summary>The last lines Redis wrote: its logfile, or RedisService's &lt;name&gt;.out.log / .err.log.</summary>
    public static string? LogTail(RedisServiceInfo service, int lines = 20)
    {
        var candidates = new List<string>();
        if (service.RedisLogFile != null)
            candidates.Add(service.RedisLogFile);
        if (service.LogFolder != null && Directory.Exists(service.LogFolder))
        {
            try
            {
                candidates.AddRange(new DirectoryInfo(service.LogFolder).GetFiles("*.log")
                    .Where(f => f.Name.EndsWith(".out.log", StringComparison.OrdinalIgnoreCase) || f.Name.EndsWith(".err.log", StringComparison.OrdinalIgnoreCase))
                    .OrderByDescending(f => f.LastWriteTimeUtc)
                    .Select(f => f.FullName));
            }
            catch (Exception)
            {
                // No log to show.
            }
        }
        var newest = candidates.Where(File.Exists)
            .OrderByDescending(f => { try { return File.GetLastWriteTimeUtc(f); } catch (Exception) { return DateTime.MinValue; } })
            .FirstOrDefault();
        if (newest == null)
            return null;
        try
        {
            using var stream = new FileStream(newest, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            // The end of the file is enough.
            if (stream.Length > 64 * 1024)
                stream.Seek(-64 * 1024, SeekOrigin.End);
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd().Replace("\r\n", "\n").TrimEnd('\n').Split('\n');
            return $"({newest})\r\n" + string.Join("\r\n", text.Skip(Math.Max(0, text.Length - lines)));
        }
        catch (Exception)
        {
            return null;
        }
    }
}

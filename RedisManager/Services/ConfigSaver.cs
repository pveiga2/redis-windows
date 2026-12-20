using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using System.Text.RegularExpressions;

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

    public bool NeedsStopFirst => Changes.Any(c => c.NeedsStopFirst) || NewCommandLinePort != null;
}

/// <summary>
/// Saves a changed redis.conf safely: checks nobody changed the file
/// meanwhile, stops Redis first when the change needs it, keeps a dated
/// backup, writes the file, restarts, checks Redis answers, and puts the
/// backup back if Redis doesn't come up with the new settings.
/// </summary>
internal static class ConfigSaver
{
    public const int BackupsKept = 20;
    private const string BackupTimeFormat = "yyyy-MM-dd_HHmmss";

    public static OperationResult Apply(SavePlan plan, IProgress<string> progress)
    {
        var service = plan.Service;
        progress.Report("Checking that redis.conf was not changed meanwhile...");
        var current = File.ReadAllBytes(plan.ConfigFile);
        if (!current.SequenceEqual(plan.OriginalBytes))
            throw new OperationFailedException(
                $"Nothing was changed: {plan.ConfigFile} was changed by someone else after you opened the settings. Close the settings window and open it again to see the current values.");

        var wasRunning = IsRunning(service.Name);
        if (wasRunning && !plan.Restart && plan.NeedsStopFirst)
            throw new OperationFailedException(
                "Nothing was changed: the address, port or password can only be changed together with a restart, because the service reads them from redis.conf to stop Redis.");
        var stopped = false;
        if (wasRunning && plan.Restart)
        {
            // Stopped with the settings Redis runs with now: RedisService
            // reads them from the file it is about to replace.
            try
            {
                ServiceOperations.Stop(service, progress);
            }
            catch (OperationFailedException ex)
            {
                throw new OperationFailedException($"Nothing was changed, because {service.Name} did not stop. {ex.Message}", ex.Details);
            }
            stopped = true;
        }

        progress.Report("Making a backup of redis.conf...");
        var backup = CreateBackup(plan.ConfigFile);
        string? oldImagePath = null;
        try
        {
            progress.Report("Writing redis.conf...");
            WriteKeepingPermissions(plan.ConfigFile, plan.NewBytes);
            if (plan.NewCommandLinePort is int newPort)
            {
                progress.Report($"Changing the service's port to {newPort}...");
                oldImagePath = ChangeCommandLinePort(service, newPort);
            }
        }
        catch (Exception ex)
        {
            // Half-written change: put the old file and command line back.
            TryRestore(plan.ConfigFile, plan.OriginalBytes, service, oldImagePath);
            if (stopped)
                TryStart(service, progress);
            throw new OperationFailedException($"The settings could not be saved: {ServiceOperations.Describe(ex)} Nothing was changed.", ex.Message);
        }
        PruneBackups(plan.ConfigFile);

        var changeList = string.Join("\r\n", plan.Changes.Select(c => $"  {c.Setting}: {c.Before}  ->  {c.After}"));
        var details = (plan.RestoredFrom != null ? $"Restored from {plan.RestoredFrom}.\r\n" : "") +
                      $"Backup of the previous redis.conf: {backup}\r\n\r\nChanged:\r\n{changeList}";

        if (!plan.Restart)
        {
            return new OperationResult(
                wasRunning
                    ? "Settings saved. Redis keeps using the old ones until the service is restarted."
                    : "Settings saved. Redis uses them when the service starts.",
                null, details);
        }

        var updated = WithConnection(service, plan.NewHost, plan.NewPort, plan.NewPassword);
        string? failure = null;
        string? startDetails = null;
        try
        {
            var started = ServiceOperations.Start(updated, progress);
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
            failure = ServiceOperations.Describe(ex);
        }

        if (failure == null)
        {
            return new OperationResult(
                $"Settings saved and {service.Name} restarted; Redis answers on port {plan.NewPort}.", null, details);
        }

        // Redis did not come up with the new settings: undo.
        progress.Report("Redis did not start with the new settings; putting the previous redis.conf back...");
        var log = LogTail(updated);
        try
        {
            if (IsRunning(service.Name) || IsPending(service.Name))
                ServiceOperations.Stop(updated, progress);
        }
        catch (Exception)
        {
            // Reported below through the start result.
        }
        TryRestore(plan.ConfigFile, plan.OriginalBytes, service, oldImagePath);
        string undone;
        if (wasRunning)
        {
            try
            {
                var restarted = ServiceOperations.Start(service, progress);
                undone = restarted.Warning == null
                    ? $"{service.Name} is running again with the previous settings."
                    : $"{service.Name} was started again with the previous settings, but: {restarted.Warning}";
            }
            catch (Exception ex)
            {
                undone = $"{service.Name} could not be started again with the previous settings either: {ServiceOperations.Describe(ex)}";
            }
        }
        else
        {
            undone = $"{service.Name} is stopped, with the previous settings.";
        }

        throw new OperationFailedException(
            $"Redis did not start with the new settings, so they were undone. {undone}",
            $"What went wrong: {failure}\r\n" +
            (startDetails != null ? startDetails + "\r\n" : "") +
            (log != null ? $"\r\nLast lines of the Redis log:\r\n{log}\r\n" : "") +
            $"\r\nThe settings that were tried:\r\n{changeList}\r\n\r\nThe file with the new settings was not kept; the previous one was backed up to {backup}.");
    }

    private static void TryStart(RedisServiceInfo service, IProgress<string> progress)
    {
        try { ServiceOperations.Start(service, progress); }
        catch (Exception) { /* the caller reports the original error */ }
    }

    private static void TryRestore(string configFile, byte[] original, RedisServiceInfo service, string? oldImagePath)
    {
        try { WriteKeepingPermissions(configFile, original); }
        catch (Exception) { /* the backup is still there */ }
        if (oldImagePath != null)
        {
            try { SetImagePath(service.Name, oldImagePath, null); }
            catch (Exception) { /* reported by the next start */ }
        }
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

    private static bool IsRunning(string name)
    {
        using var controller = new ServiceController(name);
        controller.Refresh();
        return controller.Status == ServiceControllerStatus.Running;
    }

    private static bool IsPending(string name)
    {
        using var controller = new ServiceController(name);
        controller.Refresh();
        return controller.Status is ServiceControllerStatus.StartPending or ServiceControllerStatus.StopPending;
    }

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
    public static string CreateBackup(string configFile)
    {
        var stamp = DateTime.Now.ToString(BackupTimeFormat, CultureInfo.InvariantCulture);
        var backup = $"{configFile}.{stamp}.bak";
        for (var i = 2; File.Exists(backup); i++)
            backup = $"{configFile}.{stamp}-{i}.bak";
        File.Copy(configFile, backup);
        try
        {
            var security = File.GetAccessControl(configFile);
            security.SetAccessRuleProtection(true, true);
            File.SetAccessControl(backup, security);
        }
        catch (Exception)
        {
            // Keeps the folder's permissions, as the file itself had when created.
        }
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

    private static void PruneBackups(string configFile)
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
    private static string ChangeCommandLinePort(RedisServiceInfo service, int port)
    {
        var oldPath = service.ImagePath;
        var pattern = new Regex(@"(?<=(^|\s)--port\s+)\d+(?=\s|$)");
        if (!pattern.IsMatch(oldPath))
            throw new OperationFailedException($"The command line of {service.Name} has no --port to change.");
        var newPath = pattern.Replace(oldPath, port.ToString(CultureInfo.InvariantCulture), 1);
        string? description = null;
        if (service.Port is int oldPort && service.Description.Length > 0)
        {
            var portWord = new Regex($@"\bport {oldPort}\b");
            if (portWord.IsMatch(service.Description))
                description = portWord.Replace(service.Description, $"port {port}");
        }
        SetImagePath(service.Name, newPath, description);
        return oldPath;
    }

    private static void SetImagePath(string name, string imagePath, string? description)
    {
        using var manager = NativeMethods.OpenManager();
        using var handle = NativeMethods.Open(manager, name, NativeMethods.SERVICE_CHANGE_CONFIG | NativeMethods.SERVICE_QUERY_CONFIG);
        if (!NativeMethods.ChangeServiceConfig(handle, NativeMethods.SERVICE_NO_CHANGE, NativeMethods.SERVICE_NO_CHANGE, NativeMethods.SERVICE_NO_CHANGE,
                imagePath, null, IntPtr.Zero, null, null, null, null))
            throw new OperationFailedException($"Cannot change the command line of {name}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        if (description != null)
        {
            var info = new NativeMethods.SERVICE_DESCRIPTION { lpDescription = description };
            NativeMethods.ChangeServiceConfig2(handle, NativeMethods.SERVICE_CONFIG_DESCRIPTION, ref info); // the description is cosmetic
        }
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

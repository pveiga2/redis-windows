using RedisService.Native;

namespace RedisManager.Services;

/// <summary>
/// Whether a service's Windows account can use its program, config, data and
/// log files, and the one-click fix. The rules are in AccessCheck, which
/// RedisService.exe install uses too.
/// </summary>
internal static class ServiceAccess
{
    public static ServiceFiles FilesOf(RedisServiceInfo service) => new()
    {
        ProgramFolder = service.ProgramFolder,
        ServiceExe = service.ExePath,
        ConfigFile = service.ConfigFile,
        DataFolder = service.DataFolder,
        LogFolder = service.LogFolder,
        LogName = service.LogName,
        RedisLogFile = service.RedisLogFile
    };

    private static ServiceAccount AccountOf(RedisServiceInfo service) =>
        ServiceAccount.Resolve(service.Account, service.Name, service.HasServiceSid, WindowsPermissions.LookUpSid);

    /// <summary>Reads the permissions; changes nothing. Null for services whose files aren't known.</summary>
    public static AccessReport? Check(RedisServiceInfo service, IPermissions permissions)
    {
        if (service.Kind == ServiceKind.Other)
            return null;
        try
        {
            return AccessCheck.Check(FilesOf(service), AccountOf(service), permissions);
        }
        catch (Exception)
        {
            return null; // the check must never hide the service itself
        }
    }

    /// <summary>
    /// What install finds in the program folder for a service that may not
    /// exist yet; null if the account may read and run it.
    /// </summary>
    public static AccessItem? ProgramFolderProblem(string programFolder, string? account, string serviceName, IPermissions permissions)
    {
        try
        {
            var resolved = ServiceAccount.Resolve(account ?? $@"NT SERVICE\{serviceName}", serviceName, false, WindowsPermissions.LookUpSid);
            return AccessCheck.Check(new ServiceFiles { ProgramFolder = programFolder }, resolved, permissions).Problems.FirstOrDefault();
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>Grants what is missing, checks again and says what is left.</summary>
    public static OperationResult Fix(RedisServiceInfo service, IPermissions permissions, IProgress<string> progress)
    {
        progress.Report($"Fixing the access of {service.Name} to its files...");
        var log = new List<string>();
        var after = AccessCheck.Fix(FilesOf(service), AccountOf(service), permissions, log.Add);
        service.Access = after;

        var details = log.Count > 0 ? string.Join("\r\n", log) : "No permissions were changed.";
        var left = after.Items.Where(i => i.State != AccessState.Ok).ToList();
        if (left.Count == 0)
            return new OperationResult($"{after.Account.Name} can now use all files of {service.Name}.", null, details);
        return new OperationResult(
            log.Count > 0 ? $"Some of the access of {service.Name} was fixed." : $"The access of {service.Name} could not be fixed.",
            string.Join("\r\n", left.Select(i => Explain(i, after.Account))), details);
    }

    /// <summary>The problem, and what to do about it if the fix can't help.</summary>
    public static string Explain(AccessItem item, ServiceAccount account) =>
        item.Describe(account) + (item.WhyNotFixed != null ? " " + item.WhyNotFixed : "");

    /// <summary>For the message of a failed start: the access problems, or "" if there are none.</summary>
    public static string StartHint(RedisServiceInfo service)
    {
        var report = Check(service, WindowsPermissions.Instance);
        if (report == null || !report.HasProblems)
            return "";
        return "\r\n\r\n" + string.Join("\r\n", report.Problems.Select(i => Explain(i, report.Account)))
            + (report.Problems.Any(i => i.CanFix) ? "\r\n\r\nTo fix this, select the service and click Access... in Redis Manager." : "");
    }
}

using RedisService.Native;

namespace RedisManager.Services;

/// <summary>What the Add dialog asks RedisService.exe to install.</summary>
internal sealed class InstallRequest
{
    public string ServiceName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public int Port { get; set; }
    /// <summary>redis.conf for this service. Created from <see cref="ConfigTemplate"/> if it doesn't exist.</summary>
    public string ConfigFile { get; set; } = "";
    public string? ConfigTemplate { get; set; }
    public string DataFolder { get; set; } = "";
    /// <summary>Wrapper and Redis output log folder, or null for none.</summary>
    public string? LogFolder { get; set; }
    public StartMode StartMode { get; set; } = StartMode.Automatic;
    /// <summary>RedisService --account value; null for the service's own virtual account.</summary>
    public string? Account { get; set; }
    /// <summary>Start the service right after installing it (always for automatic ones).</summary>
    public bool StartNow { get; set; }
}

/// <summary>What the Add checks need to know about this PC.</summary>
internal sealed class InstallContext
{
    /// <summary>The folder with RedisManager.exe, RedisService.exe and redis-server.exe.</summary>
    public string ProgramFolder { get; set; } = "";
    public bool RedisServiceExeExists { get; set; }
    /// <summary>The names of all services on this PC (any case).</summary>
    public ICollection<string> ServiceNames { get; set; } = [];
    public IReadOnlyList<RedisServiceInfo> RedisServices { get; set; } = [];
    public ICollection<int> ListeningPorts { get; set; } = [];
    /// <summary>The redis.conf a new config file is copied from, or null if there is none.</summary>
    public string? Template { get; set; }
    /// <summary>What keeps the new service's account from running the programs, or null.</summary>
    public AccessItem? ProgramFolderProblem { get; set; }
}

/// <summary>The checks of the Add dialog and the RedisService.exe install arguments; kept apart from the window so they can be tested.</summary>
internal static class InstallCheck
{
    public static string StartModeArgument(StartMode mode) => mode switch
    {
        StartMode.Automatic => "auto",
        StartMode.AutomaticDelayed => "delayed-auto",
        StartMode.Manual => "manual",
        StartMode.Disabled => "disabled",
        _ => "auto"
    };

    public static List<string> Arguments(InstallRequest request)
    {
        var args = new List<string>
        {
            "install",
            "--service-name", request.ServiceName,
            "--display-name", request.DisplayName,
            "--description", $"Redis in-memory data store, port {request.Port}",
            "-c", request.ConfigFile,
            "--port", request.Port.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "--dir", request.DataFolder,
            "--start-mode", StartModeArgument(request.StartMode)
        };
        if (!string.IsNullOrWhiteSpace(request.LogFolder))
            args.AddRange(["--log-dir", request.LogFolder!]);
        if (request.Account != null)
            args.AddRange(["--account", request.Account]);
        return args;
    }

    /// <summary>Checks a new service name; returns the problem, or null if it is fine.</summary>
    public static string? ValidateServiceName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "Enter a service name.";
        if (name.Length > 80)
            return "Use at most 80 characters for the service name.";
        if (name.IndexOfAny(['/', '\\', '"', '\'']) >= 0 || name.Any(char.IsControl))
            return "The service name can't contain / \\ \" ' or control characters.";
        if (name.Trim() != name)
            return "The service name can't start or end with a space.";
        return null;
    }

    /// <summary>Checks the request; <paramref name="configNote"/> says what happens with the config file.</summary>
    public static CheckResult Check(InstallRequest request, InstallContext context, out string configNote)
    {
        var result = new CheckResult();
        var errors = result.Errors;
        var warnings = result.Warnings;
        configNote = "";

        if (!context.RedisServiceExeExists)
            errors.Add($"RedisService.exe is not in {context.ProgramFolder}. Run Redis Manager from the folder of the with-Service package.");

        if (ValidateServiceName(request.ServiceName) is { } nameError)
            errors.Add(nameError);
        else if (context.ServiceNames.Any(n => n.Equals(request.ServiceName, StringComparison.OrdinalIgnoreCase)))
            errors.Add($"A service named \"{request.ServiceName}\" already exists.");
        if (request.DisplayName.Length == 0)
            errors.Add("Enter a display name.");

        var portOwner = context.RedisServices.FirstOrDefault(s => s.Port == request.Port);
        if (portOwner != null)
            errors.Add($"Port {request.Port} is already used by the Redis service \"{portOwner.Name}\".");
        else if (context.ListeningPorts.Contains(request.Port))
            errors.Add($"Port {request.Port}: another program on this PC listens on it right now, so Redis could not start. Choose another port.");
        else if (SettingsReview.PortWarning(request.Port) is { } portWarning)
            warnings.Add(portWarning);

        CheckPath("config file", request.ConfigFile, errors);
        if (Path.IsPathRooted(request.ConfigFile))
        {
            if (File.Exists(request.ConfigFile))
            {
                configNote = "This file exists and is used as it is.";
                var sharing = context.RedisServices.FirstOrDefault(s => RedisPaths.SamePath(s.ConfigFile, request.ConfigFile));
                if (sharing != null)
                    warnings.Add($"\"{sharing.Name}\" uses the same config file. That works (port and data folder are set per service), but a change to the file affects both.");
                try
                {
                    if (RedisConfigFile.Load(request.ConfigFile).Problems() is { Count: > 0 } lines)
                        errors.Add($"The config file has lines with quotes Redis can't read, so Redis would not start with it: {string.Join("; ", lines)}.");
                }
                catch (Exception ex)
                {
                    errors.Add($"The config file can't be read: {ErrorText.Describe(ex)}");
                }
            }
            else if (Directory.Exists(request.ConfigFile))
            {
                errors.Add("The config file path is a folder; add a file name such as redis.conf.");
            }
            else if (context.Template != null)
            {
                configNote = $"Will be created as a copy of {context.Template}.";
            }
            else
            {
                errors.Add($"The config file does not exist, and there is no redis.conf in {context.ProgramFolder} to copy it from.");
            }
        }

        CheckPath("data folder", request.DataFolder, errors);
        if (RedisPaths.SamePath(request.DataFolder, context.ProgramFolder))
            errors.Add("Use a data folder other than the program folder: the service account must not be able to change the program files.");
        var dataOwner = context.RedisServices.FirstOrDefault(s => RedisPaths.SamePath(s.DataFolder, request.DataFolder));
        if (dataOwner != null)
            errors.Add($"\"{dataOwner.Name}\" already keeps its data in {request.DataFolder}; two Redis servers must not share a data folder.");
        else if (Path.IsPathRooted(request.DataFolder) && HasEntries(request.DataFolder))
            warnings.Add($"{request.DataFolder} already has files in it. If it holds dump.rdb or appendonly files, the new service loads that data.");

        if (request.LogFolder != null)
        {
            CheckPath("log folder", request.LogFolder, errors);
            if (RedisPaths.SamePath(request.LogFolder, context.ProgramFolder))
                errors.Add("Use a log folder other than the program folder.");
        }

        // What install can grant is only announced; what it can't would stop the service from starting.
        if (context.ProgramFolderProblem is { CanFix: false } problem)
            warnings.Add($"The service's account can't {problem.NeedText} the {problem.What} {problem.Path}, so the service would not start. {problem.Note} {problem.WhyNotFixed}".Replace("  ", " "));

        if (request.Account == "LocalSystem")
            warnings.Add("Local System can do anything on this PC; a Redis security hole would then be one for the whole PC. Use it only if the default account can't work.");
        return result;
    }

    private static void CheckPath(string what, string path, List<string> errors)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            errors.Add($"Enter the {what}.");
            return;
        }
        if (!Path.IsPathRooted(path) || path.StartsWith(@"\", StringComparison.Ordinal) && !path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            errors.Add($"Enter the full path of the {what}, starting with a drive letter (for example C:\\).");
            return;
        }
        try
        {
            _ = Path.GetFullPath(path);
        }
        catch (Exception)
        {
            errors.Add($"The {what} \"{path}\" is not a valid path.");
        }
    }

    private static bool HasEntries(string folder)
    {
        try
        {
            return Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any();
        }
        catch (Exception)
        {
            return false;
        }
    }
}

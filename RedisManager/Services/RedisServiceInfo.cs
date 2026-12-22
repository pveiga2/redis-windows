using System.ServiceProcess;
using RedisService.Native;

namespace RedisManager.Services;

/// <summary>How a Redis service runs redis-server.</summary>
internal enum ServiceKind
{
    /// <summary>RedisService.exe from this project: can be added and removed here.</summary>
    RedisService,
    /// <summary>A WinSW wrapper whose XML starts redis-server.exe.</summary>
    WinSW,
    /// <summary>redis-server.exe registered as a service directly (old ports).</summary>
    RedisServer,
    /// <summary>Has "redis" in its name or command line, wrapper unknown.</summary>
    Other
}

internal enum StartMode { Automatic, AutomaticDelayed, Manual, Disabled, Unknown }

internal enum Health { NotChecked, Responding, NeedsPassword, NotResponding }

/// <summary>
/// One Redis service as read from Windows (registry and Service Control
/// Manager) and from its redis.conf. Read-only snapshot.
/// </summary>
internal sealed class RedisServiceInfo
{
    public string Name { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public string Description { get; set; } = "";

    public ServiceControllerStatus? Status { get; set; }
    public int ProcessId { get; set; }
    public int Win32ExitCode { get; set; }
    public int ServiceSpecificExitCode { get; set; }

    public StartMode StartMode { get; set; } = StartMode.Unknown;
    public string Account { get; set; } = "";

    public string ImagePath { get; set; } = "";
    /// <summary>The service's program (RedisService.exe, the WinSW exe, ...).</summary>
    public string? ExePath { get; set; }
    public string? ExeVersion { get; set; }
    /// <summary>The product name in that program's version details.</summary>
    public string? ExeProduct { get; set; }
    /// <summary>
    /// The version of RedisService.exe to show. Up to release 8.12.2 it carried the
    /// Redis version, which looks newer than 1.0.0 but is older, so that is said.
    /// </summary>
    public string ExeVersionText =>
        ExeVersion is { Length: > 0 } version && ExeProduct?.StartsWith($"Redis {version} ", StringComparison.Ordinal) == true
            ? $"(older than version 1.0.0, from release {version})"
            : ExeVersion ?? "";
    /// <summary>The version of the redis-server.exe this service runs, from its version details; null if it has none.</summary>
    public string? RedisVersion { get; set; }
    public ServiceKind Kind { get; set; }

    /// <summary>The folder with redis-server.exe and redis-cli.exe.</summary>
    public string? ProgramFolder { get; set; }
    public string? ConfigFile { get; set; }
    public bool ConfigFileExists { get; set; }
    public string Host { get; set; } = "127.0.0.1";
    public int? Port { get; set; }
    /// <summary>requirepass from redis.conf, only used to check that Redis answers.</summary>
    public string? Password { get; set; }
    public string? DataFolder { get; set; }
    /// <summary>The wrapper's log folder (RedisService --log-dir, WinSW logpath).</summary>
    public string? LogFolder { get; set; }
    /// <summary>The name prefix of the wrapper's log files (RedisService --log-name, the WinSW exe's name).</summary>
    public string? LogName { get; set; }
    /// <summary>redis.conf "logfile", resolved to a Windows path.</summary>
    public string? RedisLogFile { get; set; }
    /// <summary>Seconds Redis gets to save and exit on stop (RedisService --shutdown-timeout).</summary>
    public int? ShutdownTimeoutSeconds { get; set; }

    /// <summary>The port is set on the service's command line (--port), which overrides redis.conf.</summary>
    public bool PortOnCommandLine { get; set; }
    /// <summary>The data folder is set on the service's command line (--dir), which overrides redis.conf.</summary>
    public bool DirOnCommandLine { get; set; }
    /// <summary>--loglevel on the service's command line (overrides redis.conf), or null.</summary>
    public string? LogLevelOnCommandLine { get; set; }

    /// <summary>The service has its own SID (sc sidtype) besides its account's.</summary>
    public bool HasServiceSid { get; set; }
    /// <summary>What the service's account may do with its files; null if not checked.</summary>
    public AccessReport? Access { get; set; }

    public Health Health { get; set; } = Health.NotChecked;
    /// <summary>Why some details could not be read, or null.</summary>
    public string? Problem { get; set; }

    public bool IsRunning => Status == ServiceControllerStatus.Running;
    public bool IsStopped => Status == ServiceControllerStatus.Stopped;

    /// <summary>The service stopped with an error code: it crashed or failed to start.</summary>
    public bool StoppedWithError => IsStopped && ((Win32ExitCode != 0 && Win32ExitCode != 1077) || ServiceSpecificExitCode != 0);

    public string KindText => Kind switch
    {
        ServiceKind.RedisService => "RedisService",
        ServiceKind.WinSW => "WinSW",
        ServiceKind.RedisServer => "redis-server",
        _ => "Other"
    };

    public string StatusText => Status switch
    {
        ServiceControllerStatus.Running => "Running",
        ServiceControllerStatus.Stopped => StoppedWithError ? "Stopped (failed)" : "Stopped",
        ServiceControllerStatus.StartPending => "Starting",
        ServiceControllerStatus.StopPending => "Stopping",
        ServiceControllerStatus.Paused => "Paused",
        ServiceControllerStatus.PausePending => "Pausing",
        ServiceControllerStatus.ContinuePending => "Resuming",
        _ => "Unknown"
    };

    public string StartModeText => StartModeName(StartMode);

    public static string StartModeName(StartMode mode) => mode switch
    {
        StartMode.Automatic => "Automatic",
        StartMode.AutomaticDelayed => "Automatic (delayed)",
        StartMode.Manual => "Manual",
        StartMode.Disabled => "Disabled",
        _ => "Unknown"
    };

    public string HealthText => Health switch
    {
        Health.Responding => "Responding",
        Health.NeedsPassword => "Responding (password)",
        Health.NotResponding => IsRunning ? "Not responding" : "",
        _ => ""
    };

    public bool HasAccessProblem => Access?.HasProblems == true;

    public string ExitCodeText =>
        ServiceSpecificExitCode != 0 ? $"service exit code {ServiceSpecificExitCode}"
        : Win32ExitCode != 0 ? $"{new System.ComponentModel.Win32Exception(Win32ExitCode).Message} (code {Win32ExitCode})"
        : "none";
}

using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;

namespace RedisService.Logging;

/// <summary>
/// Events the service writes to the Windows Event Log (Application log,
/// source "Redis"), so monitoring can alert on them by event ID. Registering
/// the source needs an administrator, so "install" does it; the service
/// account itself can only write to a source that already exists.
/// </summary>
public static class ServiceEvents
{
    public const string Source = "Redis";
    public const string DefaultLogName = "Application";

    /// <summary>Logger category for these events. In service mode it reaches the
    /// Event Log at Information level; other categories only from Warning up.</summary>
    public const string Category = "RedisService.Events";

    public static readonly EventId Started = new(1000, "RedisStarted");
    public static readonly EventId Stopped = new(1001, "RedisStopped");
    public static readonly EventId ExitedUnexpectedly = new(1002, "RedisExitedUnexpectedly");
    public static readonly EventId StartFailed = new(1003, "RedisStartFailed");
    public static readonly EventId ForceKilled = new(1004, "RedisForceKilled");

    /// <summary>
    /// The log the source is registered in, or null if it isn't registered
    /// (or this account can't tell).
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static string? RegisteredLogName()
    {
        try
        {
            return EventLog.SourceExists(Source) ? EventLog.LogNameFromSourceName(Source, ".") : null;
        }
        catch (Exception)
        {
            // Without the source, SourceExists searches every log and throws
            // for logs a non-administrator can't read (Security).
            return null;
        }
    }

    /// <summary>
    /// Registers the source in the Application log unless it exists. Needs an
    /// administrator. Returns the log it is registered in.
    /// </summary>
    [SupportedOSPlatform("windows")]
    public static string EnsureSource()
    {
        if (EventLog.SourceExists(Source))
            return EventLog.LogNameFromSourceName(Source, ".");

        EventLog.CreateEventSource(new EventSourceCreationData(Source, DefaultLogName));
        return DefaultLogName;
    }
}

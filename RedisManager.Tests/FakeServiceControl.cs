using System.ServiceProcess;
using RedisManager.Services;

namespace RedisManager.Tests;

/// <summary>
/// A pretend Windows service for <see cref="ConfigSaver"/>: records every call
/// and can be told to fail at any step. Start can look at the files as they
/// are at that moment, as Redis would.
/// </summary>
internal sealed class FakeServiceControl : IServiceControl
{
    public ServiceControllerStatus? State { get; set; } = ServiceControllerStatus.Running;
    public List<string> Calls { get; } = [];

    /// <summary>Called on each start with the service as passed; throw to make the start fail.</summary>
    public Func<RedisServiceInfo, OperationResult>? OnStart { get; set; }
    public Exception? StopFails { get; set; }
    public Exception? SetCommandLineFails { get; set; }
    public Exception? CopyPermissionsFails { get; set; }
    /// <summary>What KeyCount answers: before the first start, and after it.</summary>
    public long? KeysBefore { get; set; } = 5;
    public long? KeysAfter { get; set; } = 5;
    /// <summary>What Save answers (null: saved); OnSave runs first, to write dump.rdb as Redis would.</summary>
    public string? SaveFails { get; set; }
    public Action? OnSave { get; set; }
    private bool _started;
    public string? CommandLine { get; private set; }
    /// <summary>Every description that was set, in order.</summary>
    public List<string> Descriptions { get; } = [];

    public ServiceControllerStatus? Status(string name) => State;

    public OperationResult Start(RedisServiceInfo service, IProgress<string> progress)
    {
        Calls.Add($"start {service.Host}:{service.Port}");
        _started = true;
        var result = OnStart?.Invoke(service) ?? new OperationResult("started");
        State = ServiceControllerStatus.Running;
        return result;
    }

    public OperationResult Stop(RedisServiceInfo service, IProgress<string> progress)
    {
        Calls.Add("stop");
        if (StopFails != null)
            throw StopFails;
        State = ServiceControllerStatus.Stopped;
        return new OperationResult("stopped");
    }

    public void SetCommandLine(string name, string commandLine, string? description)
    {
        Calls.Add($"command line {commandLine}");
        if (SetCommandLineFails != null)
            throw SetCommandLineFails;
        CommandLine = commandLine;
        if (description != null)
            Descriptions.Add(description);
    }

    public void CopyPermissions(string original, string copy)
    {
        if (CopyPermissionsFails != null)
            throw CopyPermissionsFails;
    }

    public long? KeyCount(RedisServiceInfo service) => _started ? KeysAfter : KeysBefore;

    public string? Save(RedisServiceInfo service)
    {
        Calls.Add("save");
        OnSave?.Invoke();
        return SaveFails;
    }
}

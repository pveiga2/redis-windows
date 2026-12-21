using System.ServiceProcess;

namespace RedisManager.Services;

/// <summary>
/// What saving settings needs from Windows and from the running Redis.
/// <see cref="WindowsServiceControl"/> is the real one; the tests use a fake
/// that can fail at every step, to check that a failed save always puts the
/// previous settings back.
/// </summary>
internal interface IServiceControl
{
    /// <summary>The service's state now; null if it doesn't exist (any more).</summary>
    ServiceControllerStatus? Status(string name);

    /// <summary>Starts the service and checks Redis answers (<see cref="ServiceOperations.Start"/>).</summary>
    OperationResult Start(RedisServiceInfo service, IProgress<string> progress);

    /// <summary>Stops the service; Redis saves according to the redis.conf it runs with.</summary>
    OperationResult Stop(RedisServiceInfo service, IProgress<string> progress);

    /// <summary>Changes the service's command line (and description, if not null).</summary>
    void SetCommandLine(string name, string commandLine, string? description);

    /// <summary>Gives <paramref name="copy"/> the same permissions as <paramref name="original"/> (best effort).</summary>
    void CopyPermissions(string original, string copy);

    /// <summary>CONFIG SET appendonly yes on the running Redis, waiting until the log is written.</summary>
    void TurnOnAppendOnly(RedisServiceInfo service, IProgress<string> progress);

    /// <summary>Undoes <see cref="TurnOnAppendOnly"/> (best effort).</summary>
    void TurnOffAppendOnly(RedisServiceInfo service);
}

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace RedisManager.Services;

/// <summary>
/// Start, stop, restart, start type and remove. Every call blocks while
/// Windows works, with a time limit, so callers run it on a background thread;
/// progress reports what is going on. Nothing is ever force-killed: a service
/// that does not stop in time is left to Windows and reported.
/// </summary>
internal static class ServiceOperations
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(90);
    private const int ERROR_SERVICE_ALREADY_RUNNING = 1056;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(300);

    public static OperationResult Start(RedisServiceInfo service, IProgress<string> progress)
    {
        using var controller = new ServiceController(service.Name);
        controller.Refresh();
        if (controller.Status == ServiceControllerStatus.StopPending)
        {
            progress.Report($"Waiting for {service.Name} to finish stopping...");
            WaitFor(service, ServiceControllerStatus.Stopped, StopTimeout(service), progress, "stopping");
            controller.Refresh();
        }

        // Already starting (for example just installed as automatic): only wait.
        if (controller.Status is ServiceControllerStatus.Stopped or ServiceControllerStatus.Paused)
        {
            progress.Report($"Starting {service.Name}...");
            try
            {
                if (controller.Status == ServiceControllerStatus.Paused)
                    controller.Continue();
                else
                    controller.Start();
            }
            catch (InvalidOperationException ex) when ((ex.InnerException as Win32Exception)?.NativeErrorCode == ERROR_SERVICE_ALREADY_RUNNING)
            {
                // Started by someone else meanwhile: fine.
            }
            catch (InvalidOperationException ex)
            {
                throw new OperationFailedException($"Windows could not start {service.Name}: {Describe(ex)}{StartHint(service)}", StartHelp(service));
            }
        }

        WaitFor(service, ServiceControllerStatus.Running, StartTimeout, progress, "starting");

        // Running only means the wrapper is up: check that Redis answers.
        if (service.Port is int port)
        {
            progress.Report($"{service.Name} is running; checking that Redis answers on port {port}...");
            var deadline = DateTime.UtcNow.AddSeconds(15);
            do
            {
                var health = RedisProbe.Check(service.Host, port, service.Password, TimeSpan.FromSeconds(1));
                if (health != Health.NotResponding)
                    return new OperationResult($"{service.Name} started; Redis answers on port {port}.");
                Thread.Sleep(500);
            } while (DateTime.UtcNow < deadline);
            return new OperationResult($"{service.Name} started.",
                $"The service is running, but Redis does not answer on {service.Host}:{port} yet. If that stays so, check the log files and the Event Viewer.");
        }
        return new OperationResult($"{service.Name} started.");
    }

    public static OperationResult Stop(RedisServiceInfo service, IProgress<string> progress)
    {
        using var controller = new ServiceController(service.Name);
        controller.Refresh();
        if (controller.Status == ServiceControllerStatus.Stopped)
            return new OperationResult($"{service.Name} is already stopped.");

        // A stop sent while a RedisService service is still starting can get
        // lost: Windows accepts it, .NET's service code ignores it, and Windows
        // then refuses every further stop. So let the start finish first.
        if (controller.Status == ServiceControllerStatus.StartPending)
        {
            progress.Report($"Waiting for {service.Name} to finish starting...");
            try
            {
                WaitFor(service, ServiceControllerStatus.Running, StartTimeout, progress, "starting");
            }
            catch (OperationFailedException)
            {
                // It stopped by itself or hangs: the status now decides.
            }
            controller.Refresh();
            if (controller.Status == ServiceControllerStatus.Stopped)
                return new OperationResult($"{service.Name} is already stopped.");
        }

        if (controller.Status != ServiceControllerStatus.StopPending)
        {
            var dependents = SafeDependents(controller);
            progress.Report(dependents.Length > 0
                ? $"Stopping {service.Name} and the services that depend on it ({string.Join(", ", dependents)})..."
                : $"Stopping {service.Name}...");
            try
            {
                // Also stops the services that depend on it, as services.msc does.
                controller.Stop();
            }
            catch (InvalidOperationException ex)
            {
                throw new OperationFailedException($"Windows could not stop {service.Name}: {Describe(ex)}");
            }
        }

        WaitFor(service, ServiceControllerStatus.Stopped, StopTimeout(service), progress, "stopping");
        return new OperationResult($"{service.Name} stopped.");
    }

    public static OperationResult Restart(RedisServiceInfo service, IProgress<string> progress)
    {
        Stop(service, progress);
        var started = Start(service, progress);
        return new OperationResult($"{service.Name} restarted.", started.Warning);
    }

    /// <summary>Changes the start type, as in services.msc.</summary>
    public static OperationResult SetStartMode(RedisServiceInfo service, StartMode mode)
    {
        var startType = mode switch
        {
            StartMode.Automatic or StartMode.AutomaticDelayed => NativeMethods.SERVICE_AUTO_START,
            StartMode.Manual => NativeMethods.SERVICE_DEMAND_START,
            StartMode.Disabled => NativeMethods.SERVICE_DISABLED,
            _ => throw new ArgumentOutOfRangeException(nameof(mode))
        };

        using var manager = NativeMethods.OpenManager();
        using var handle = NativeMethods.Open(manager, service.Name, NativeMethods.SERVICE_CHANGE_CONFIG | NativeMethods.SERVICE_QUERY_CONFIG);
        if (!NativeMethods.ChangeServiceConfig(handle, NativeMethods.SERVICE_NO_CHANGE, startType, NativeMethods.SERVICE_NO_CHANGE,
                null, null, IntPtr.Zero, null, null, null, null))
            throw new OperationFailedException($"Cannot change the start type of {service.Name}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");

        if (startType == NativeMethods.SERVICE_AUTO_START)
        {
            var delayed = new NativeMethods.SERVICE_DELAYED_AUTO_START_INFO { fDelayedAutostart = mode == StartMode.AutomaticDelayed ? 1 : 0 };
            if (!NativeMethods.ChangeServiceConfig2(handle, NativeMethods.SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref delayed))
                throw new OperationFailedException($"Cannot change the delayed start of {service.Name}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        }
        return new OperationResult($"{service.Name} now starts: {RedisServiceInfo.StartModeName(mode)}.");
    }

    /// <summary>
    /// Stops the service (Redis saves according to redis.conf), then removes it
    /// from Windows: with "RedisService.exe uninstall" for RedisService
    /// services, directly through the Service Control Manager for others.
    /// Data, config and log files are never deleted.
    /// </summary>
    public static OperationResult Remove(RedisServiceInfo service, IProgress<string> progress)
    {
        try
        {
            Stop(service, progress);
        }
        catch (OperationFailedException ex)
        {
            throw new OperationFailedException($"{service.Name} was not removed, because it did not stop. {ex.Message}", ex.Details);
        }

        progress.Report($"Removing {service.Name}...");
        if (service.Kind == ServiceKind.RedisService && service.ExePath != null && File.Exists(service.ExePath))
        {
            var result = CommandRunner.Run(service.ExePath, ["uninstall", "--service-name", service.Name], TimeSpan.FromMinutes(2));
            if (result.ExitCode != 0)
                throw new OperationFailedException($"RedisService.exe could not remove {service.Name} (exit code {result.ExitCode}).", result.Output);
            return new OperationResult($"{service.Name} removed. Its data, config and log files are still there.", null, result.Output);
        }

        using var manager = NativeMethods.OpenManager();
        using var handle = NativeMethods.Open(manager, service.Name, NativeMethods.DELETE);
        if (!NativeMethods.DeleteService(handle))
        {
            var error = Marshal.GetLastWin32Error();
            if (error == NativeMethods.ERROR_SERVICE_MARKED_FOR_DELETE)
                throw new OperationFailedException($"{service.Name} is already marked for removal. Windows removes it once nothing has it open: close the Services console (services.msc) and Event Viewer, or restart Windows.");
            throw new OperationFailedException($"Windows could not remove {service.Name}: {new Win32Exception(error).Message}");
        }
        return new OperationResult($"{service.Name} removed. Its data, config and log files are still there.");
    }

    /// <summary>
    /// How long a stop may take: Redis saves its data first. RedisService
    /// kills Redis after its shutdown timeout (default 60 s), so wait that
    /// long plus a margin; for other wrappers, 2 minutes.
    /// </summary>
    public static TimeSpan StopTimeout(RedisServiceInfo service) =>
        TimeSpan.FromSeconds((service.ShutdownTimeoutSeconds ?? 90) + 30);

    private static void WaitFor(RedisServiceInfo service, ServiceControllerStatus target, TimeSpan timeout,
        IProgress<string> progress, string doing)
    {
        var started = DateTime.UtcNow;
        using var manager = NativeMethods.OpenManager();
        var lastReport = DateTime.MinValue;
        while (true)
        {
            var current = new RedisServiceInfo { Name = service.Name };
            try
            {
                ServiceScanner.ReadStatus(manager, current);
            }
            catch (InvalidOperationException) when (target == ServiceControllerStatus.Stopped)
            {
                return; // removed meanwhile: as stopped as it gets
            }

            if (current.Status == target)
                return;

            var elapsed = DateTime.UtcNow - started;
            if (target == ServiceControllerStatus.Running && current.Status == ServiceControllerStatus.Stopped)
            {
                throw new OperationFailedException(
                    $"{service.Name} stopped while starting ({current.ExitCodeText}).{StartHint(service)}", StartHelp(service));
            }
            if (elapsed > timeout)
            {
                throw new OperationFailedException(target == ServiceControllerStatus.Stopped
                    ? $"{service.Name} has not stopped after {(int)elapsed.TotalSeconds} s and is still {current.StatusText.ToLowerInvariant()}. Windows keeps stopping it; nothing was killed. Refresh in a while, and see the log files if it stays so."
                    : $"{service.Name} has not finished starting after {(int)elapsed.TotalSeconds} s (status: {current.StatusText}). Refresh in a while, and see the log files and the Event Viewer if it stays so.");
            }

            if (DateTime.UtcNow - lastReport > TimeSpan.FromSeconds(1))
            {
                lastReport = DateTime.UtcNow;
                var seconds = (int)elapsed.TotalSeconds;
                progress.Report(target == ServiceControllerStatus.Stopped && seconds >= 3
                    ? $"Stopping {service.Name}: Redis saves its data before it exits ({seconds} s)..."
                    : $"{char.ToUpperInvariant(doing[0])}{doing.Substring(1)} {service.Name} ({seconds} s)...");
            }
            Thread.Sleep(PollInterval);
        }
    }

    /// <summary>What most likely kept a service, which is stopped now, from starting; "" if nothing is known.</summary>
    private static string StartHint(RedisServiceInfo service)
    {
        var port = service.Port is int number && ServiceSetup.ListeningPorts().Contains(number)
            ? $"\r\n\r\nPort {number} is already used by another program, which is the likely reason. Every Redis service needs a port of its own."
            : "";
        return port + ServiceAccess.StartHint(service);
    }

    private static string StartHelp(RedisServiceInfo service)
    {
        var where = new List<string>();
        if (service.LogFolder != null)
            where.Add($"the log files in {service.LogFolder}");
        if (service.RedisLogFile != null)
            where.Add($"the Redis log {service.RedisLogFile}");
        where.Add("Event Viewer (Windows Logs > Application, source \"Redis\"; and System, source \"Service Control Manager\")");
        var text = "Look for the reason in " + string.Join(", ", where) + ".";
        if (!service.ConfigFileExists && service.ConfigFile != null)
            text += $"\r\nThe config file {service.ConfigFile} does not exist.";
        return text;
    }

    private static string[] SafeDependents(ServiceController controller)
    {
        try
        {
            return controller.DependentServices.Where(d => d.Status != ServiceControllerStatus.Stopped).Select(d => d.ServiceName).ToArray();
        }
        catch (Exception)
        {
            return [];
        }
    }

    /// <summary>ServiceController wraps the Windows error; show both parts.</summary>
    public static string Describe(Exception ex) => ErrorText.Describe(ex);
}

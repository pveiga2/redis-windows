// From redis-windows (https://github.com/redis-windows/redis-windows, Apache License 2.0); changed since, see NOTICE.
using System.ComponentModel;
using System.Runtime.InteropServices;

namespace RedisService.Native;

/// <summary>
/// Windows service manager (via P/Invoke)
/// </summary>
public static class ServiceManager
{
    #region P/Invoke declarations

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenSCManager(
        string? lpMachineName,
        string? lpDatabaseName,
        uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr CreateService(
        IntPtr hSCManager,
        string lpServiceName,
        string? lpDisplayName,
        uint dwDesiredAccess,
        uint dwServiceType,
        uint dwStartType,
        uint dwErrorControl,
        string lpBinaryPathName,
        string? lpLoadOrderGroup,
        string? lpdwTagId,
        string? lpDependencies,
        string? lpServiceStartName,
        string? lpPassword);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr OpenService(
        IntPtr hSCManager,
        string lpServiceName,
        uint dwDesiredAccess);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DeleteService(IntPtr hService);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool CloseServiceHandle(IntPtr hSCObject);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool StartService(
        IntPtr hService,
        uint dwNumServiceArgs,
        string? lpServiceArgVectors);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool ControlService(
        IntPtr hService,
        uint dwControl,
        ref SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatus(
        IntPtr hService,
        ref SERVICE_STATUS lpServiceStatus);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ChangeServiceConfig2(
        IntPtr hService,
        uint dwInfoLevel,
        ref SERVICE_DESCRIPTION lpInfo);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ChangeServiceConfig2(
        IntPtr hService,
        uint dwInfoLevel,
        ref SERVICE_FAILURE_ACTIONS lpInfo);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ChangeServiceConfig2(
        IntPtr hService,
        uint dwInfoLevel,
        ref SERVICE_FAILURE_ACTIONS_FLAG lpInfo);

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool ChangeServiceConfig2(
        IntPtr hService,
        uint dwInfoLevel,
        ref SERVICE_DELAYED_AUTO_START_INFO lpInfo);

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_DELAYED_AUTO_START_INFO
    {
        public int fDelayedAutostart;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SERVICE_DESCRIPTION
    {
        public string? lpDescription;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct SERVICE_FAILURE_ACTIONS
    {
        public uint dwResetPeriod;
        public string? lpRebootMsg;
        public string? lpCommand;
        public uint cActions;
        public IntPtr lpsaActions;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SC_ACTION
    {
        public uint Type;
        public uint Delay;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_FAILURE_ACTIONS_FLAG
    {
        public int fFailureActionsOnNonCrashFailures;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct SERVICE_STATUS
    {
        public uint dwServiceType;
        public uint dwCurrentState;
        public uint dwControlsAccepted;
        public uint dwWin32ExitCode;
        public uint dwServiceSpecificExitCode;
        public uint dwCheckPoint;
        public uint dwWaitHint;
    }

    #endregion

    #region Constants

    // Access rights
    private const uint SC_MANAGER_ALL_ACCESS = 0xF003F;
    private const uint SERVICE_ALL_ACCESS = 0xF01FF;

    // Service type
    private const uint SERVICE_WIN32_OWN_PROCESS = 0x10;

    // Start type
    private const uint SERVICE_AUTO_START = 0x2;
    private const uint SERVICE_DEMAND_START = 0x3;
    private const uint SERVICE_DISABLED = 0x4;

    // Error control
    private const uint SERVICE_ERROR_NORMAL = 0x1;

    // Service control
    private const uint SERVICE_CONTROL_STOP = 0x1;

    // Service state
    private const uint SERVICE_STOPPED = 0x1;
    private const uint SERVICE_START_PENDING = 0x2;
    private const uint SERVICE_STOP_PENDING = 0x3;
    private const uint SERVICE_RUNNING = 0x4;

    // ChangeServiceConfig2 info levels
    private const uint SERVICE_CONFIG_DESCRIPTION = 1;
    private const uint SERVICE_CONFIG_FAILURE_ACTIONS = 2;
    private const uint SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;
    private const uint SERVICE_CONFIG_FAILURE_ACTIONS_FLAG = 4;

    // Recovery action types
    private const uint SC_ACTION_RESTART = 1;

    // Error codes
    private const int ERROR_SERVICE_EXISTS = 1073;
    private const int ERROR_SERVICE_DOES_NOT_EXIST = 1060;
    private const int ERROR_SERVICE_MARKED_FOR_DELETE = 1072;

    #endregion

    /// <summary>
    /// Restart delays used when none are given: 5 s, 10 s, then 30 s for
    /// every later failure.
    /// </summary>
    public static readonly int[] DefaultRestartDelaysSeconds = [5, 10, 30];

    /// <summary>
    /// Install a Windows service
    /// </summary>
    /// <param name="startMode">auto, delayed-auto, manual or disabled.</param>
    /// <param name="restartDelaysSeconds">Delays before each restart after a
    /// failure (the last one repeats); null for the defaults, empty for none.</param>
    public static void InstallService(
        string serviceName,
        string binaryPath,
        string? displayName = null,
        string? description = null,
        string startMode = "auto",
        string? account = null,
        string? password = null,
        IReadOnlyList<int>? restartDelaysSeconds = null)
    {
        var scManager = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
        if (scManager == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open the Service Control Manager. Run as Administrator.");
        }

        try
        {
            var startType = startMode.ToLowerInvariant() switch
            {
                "auto" or "delayed-auto" => SERVICE_AUTO_START,
                "manual" => SERVICE_DEMAND_START,
                "disabled" => SERVICE_DISABLED,
                _ => throw new ArgumentException($"Unknown start mode '{startMode}'")
            };

            var service = CreateService(
                scManager,
                serviceName,
                displayName ?? serviceName,
                SERVICE_ALL_ACCESS,
                SERVICE_WIN32_OWN_PROCESS,
                startType,
                SERVICE_ERROR_NORMAL,
                binaryPath,
                null,
                null,
                null,
                account,
                password);

            if (service == IntPtr.Zero)
            {
                var error = Marshal.GetLastWin32Error();
                if (error == ERROR_SERVICE_EXISTS)
                {
                    throw new InvalidOperationException($"Service '{serviceName}' already exists");
                }
                throw new Win32Exception(error, "Failed to create the service");
            }

            try
            {
                // Set the service description (optional)
                if (!string.IsNullOrEmpty(description))
                {
                    SetServiceDescription(service, description);
                }

                if (startMode.Equals("delayed-auto", StringComparison.OrdinalIgnoreCase))
                {
                    SetDelayedAutoStart(service);
                }

                var delays = restartDelaysSeconds ?? DefaultRestartDelaysSeconds;
                if (delays.Count > 0)
                {
                    SetRestartOnFailure(service, delays);
                }
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(scManager);
        }
    }

    /// <summary>
    /// Uninstall a Windows service
    /// </summary>
    public static void UninstallService(string serviceName)
    {
        var scManager = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
        if (scManager == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open the Service Control Manager. Run as Administrator.");
        }

        try
        {
            var service = OpenService(scManager, serviceName, SERVICE_ALL_ACCESS);
            if (service == IntPtr.Zero)
            {
                var error = Marshal.GetLastWin32Error();
                if (error == ERROR_SERVICE_DOES_NOT_EXIST)
                {
                    throw new InvalidOperationException($"Service '{serviceName}' does not exist");
                }
                throw new Win32Exception(error, "Failed to open the service");
            }

            try
            {
                // Try to stop the service first
                var stopped = StopService(service);

                if (!DeleteService(service))
                {
                    var error = Marshal.GetLastWin32Error();
                    if (error == ERROR_SERVICE_MARKED_FOR_DELETE)
                    {
                        throw new InvalidOperationException($"Service '{serviceName}' is marked for deletion. Restart the system to finish removing it.");
                    }
                    throw new Win32Exception(error, "Failed to delete the service");
                }

                if (!stopped)
                {
                    throw new InvalidOperationException($"Service '{serviceName}' did not stop, so it is still running. It is marked for deletion: Windows removes it when it ends, or at the next restart of the computer.");
                }
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(scManager);
        }
    }

    /// <summary>
    /// Start a service
    /// </summary>
    public static void StartServiceByName(string serviceName)
    {
        var scManager = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
        if (scManager == IntPtr.Zero)
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Cannot open the Service Control Manager");
        }

        try
        {
            var service = OpenService(scManager, serviceName, SERVICE_ALL_ACCESS);
            if (service == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to open the service");
            }

            try
            {
                if (!StartService(service, 0, null))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to start the service");
                }
            }
            finally
            {
                CloseServiceHandle(service);
            }
        }
        finally
        {
            CloseServiceHandle(scManager);
        }
    }

    /// <summary>
    /// Stop a service. Returns whether it has stopped (false: Windows can't
    /// stop it, or it takes too long).
    /// </summary>
    private static bool StopService(IntPtr service)
    {
        var status = new SERVICE_STATUS();

        // A stop sent while the service is still starting can get lost: Windows
        // accepts it, .NET's service code ignores it, and Windows then refuses
        // every further stop (RedisService.exe before 1.0.0; see
        // RedisServiceLifetime). So let the start finish first (up to 60 s).
        for (int i = 0; i < 300; i++)
        {
            if (!QueryServiceStatus(service, ref status) || status.dwCurrentState != SERVICE_START_PENDING)
                break;

            Thread.Sleep(200);
        }

        if (!ControlService(service, SERVICE_CONTROL_STOP, ref status))
        {
            var error = Marshal.GetLastWin32Error();
            // The service may already be stopped
            if (error != 1062) // ERROR_SERVICE_NOT_ACTIVE
            {
                // Ignore the stop failure and go on with the delete
            }
        }

        // Wait for the service to stop. 15 s are enough to see that nothing is
        // happening; a service that is stopping gets as long as Redis may take
        // to save its data.
        for (int i = 0; i < 30 || (status.dwCurrentState == SERVICE_STOP_PENDING && i < 600); i++)
        {
            if (!QueryServiceStatus(service, ref status))
                break;

            if (status.dwCurrentState == SERVICE_STOPPED)
                return true;

            Thread.Sleep(500);
        }
        return false;
    }

    /// <summary>
    /// Set the service description
    /// </summary>
    private static void SetServiceDescription(IntPtr service, string description)
    {
        var info = new SERVICE_DESCRIPTION { lpDescription = description };
        if (!ChangeServiceConfig2(service, SERVICE_CONFIG_DESCRIPTION, ref info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to set the service description");
        }
    }

    /// <summary>
    /// Start the service shortly after the other automatic services
    /// ("Automatic (Delayed Start)" in services.msc).
    /// </summary>
    private static void SetDelayedAutoStart(IntPtr service)
    {
        var info = new SERVICE_DELAYED_AUTO_START_INFO { fDelayedAutostart = 1 };
        if (!ChangeServiceConfig2(service, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, ref info))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to set delayed auto-start");
        }
    }

    /// <summary>
    /// Configure recovery: restart the service after each given delay (Windows
    /// repeats the last action for later failures), resetting the failure
    /// count after a day without failures. Also treat a stop with a non-zero
    /// exit code as a failure, which is how the wrapper reports that Redis died.
    /// </summary>
    private static void SetRestartOnFailure(IntPtr service, IReadOnlyList<int> delaysSeconds)
    {
        var actions = delaysSeconds
            .Select(seconds => new SC_ACTION { Type = SC_ACTION_RESTART, Delay = checked((uint)seconds * 1000) })
            .ToArray();

        var size = Marshal.SizeOf<SC_ACTION>();
        var buffer = Marshal.AllocHGlobal(size * actions.Length);
        try
        {
            for (int i = 0; i < actions.Length; i++)
            {
                Marshal.StructureToPtr(actions[i], buffer + i * size, false);
            }

            var info = new SERVICE_FAILURE_ACTIONS
            {
                dwResetPeriod = 24 * 60 * 60,
                cActions = (uint)actions.Length,
                lpsaActions = buffer
            };
            if (!ChangeServiceConfig2(service, SERVICE_CONFIG_FAILURE_ACTIONS, ref info))
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to set the service recovery actions");
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }

        var flag = new SERVICE_FAILURE_ACTIONS_FLAG { fFailureActionsOnNonCrashFailures = 1 };
        if (!ChangeServiceConfig2(service, SERVICE_CONFIG_FAILURE_ACTIONS_FLAG, ref flag))
        {
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Failed to set the service recovery flag");
        }
    }

    /// <summary>
    /// Check whether a service exists
    /// </summary>
    public static bool ServiceExists(string serviceName)
    {
        var scManager = OpenSCManager(null, null, SC_MANAGER_ALL_ACCESS);
        if (scManager == IntPtr.Zero)
            return false;

        try
        {
            var service = OpenService(scManager, serviceName, SERVICE_ALL_ACCESS);
            if (service == IntPtr.Zero)
                return false;

            CloseServiceHandle(service);
            return true;
        }
        finally
        {
            CloseServiceHandle(scManager);
        }
    }
}

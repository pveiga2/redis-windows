using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace RedisService.Service;

/// <summary>
/// .NET's Windows service, except that Windows refuses a stop while the
/// service is still starting. .NET tells Windows that it accepts one then,
/// but ignores it; Windows waits for that stop forever and refuses every
/// later one (error 1061), so the service could only be ended with the
/// computer. A refused stop does no harm: it can simply be sent again.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class RedisServiceLifetime(IHostEnvironment environment, IHostApplicationLifetime applicationLifetime,
    ILoggerFactory loggerFactory, IOptions<HostOptions> hostOptions, IOptions<WindowsServiceLifetimeOptions> serviceOptions)
    : WindowsServiceLifetime(environment, applicationLifetime, loggerFactory, hostOptions, serviceOptions)
{
    /// <summary>
    /// Called while the service is starting. Once this returns, .NET reports it
    /// as running, and as accepting a stop again.
    /// </summary>
    protected override void OnStart(string[] args)
    {
        var status = new SERVICE_STATUS
        {
            dwServiceType = SERVICE_WIN32_OWN_PROCESS,
            dwCurrentState = SERVICE_START_PENDING,
            dwControlsAccepted = 0
        };
        SetServiceStatus(ServiceHandle, ref status); // if it fails, it is as without this class
        base.OnStart(args);
    }

    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetServiceStatus(IntPtr hServiceStatus, ref SERVICE_STATUS lpServiceStatus);

    private const uint SERVICE_WIN32_OWN_PROCESS = 0x10;
    private const uint SERVICE_START_PENDING = 0x2;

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
}

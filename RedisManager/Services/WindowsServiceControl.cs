using System.ComponentModel;
using System.Runtime.InteropServices;
using System.ServiceProcess;

namespace RedisManager.Services;

/// <summary>The real <see cref="IServiceControl"/>: the Service Control Manager and Redis itself.</summary>
internal sealed class WindowsServiceControl : IServiceControl
{
    public static readonly WindowsServiceControl Instance = new();

    /// <summary>How long Redis may take to write all its data into a new change log.</summary>
    private static readonly TimeSpan AppendOnlyRewriteTimeout = TimeSpan.FromMinutes(15);

    public ServiceControllerStatus? Status(string name)
    {
        try
        {
            using var controller = new ServiceController(name);
            controller.Refresh();
            return controller.Status;
        }
        catch (InvalidOperationException)
        {
            return null; // no such service
        }
    }

    public OperationResult Start(RedisServiceInfo service, IProgress<string> progress) => ServiceOperations.Start(service, progress);

    public OperationResult Stop(RedisServiceInfo service, IProgress<string> progress) => ServiceOperations.Stop(service, progress);

    public void SetCommandLine(string name, string commandLine, string? description)
    {
        using var manager = NativeMethods.OpenManager();
        using var handle = NativeMethods.Open(manager, name, NativeMethods.SERVICE_CHANGE_CONFIG | NativeMethods.SERVICE_QUERY_CONFIG);
        if (!NativeMethods.ChangeServiceConfig(handle, NativeMethods.SERVICE_NO_CHANGE, NativeMethods.SERVICE_NO_CHANGE, NativeMethods.SERVICE_NO_CHANGE,
                commandLine, null, IntPtr.Zero, null, null, null, null))
            throw new OperationFailedException($"Cannot change the command line of {name}: {new Win32Exception(Marshal.GetLastWin32Error()).Message}");
        if (description != null)
        {
            var info = new NativeMethods.SERVICE_DESCRIPTION { lpDescription = description };
            NativeMethods.ChangeServiceConfig2(handle, NativeMethods.SERVICE_CONFIG_DESCRIPTION, ref info); // the description is cosmetic
        }
    }

    public void CopyPermissions(string original, string copy)
    {
        try
        {
            var security = File.GetAccessControl(original);
            security.SetAccessRuleProtection(true, true);
            File.SetAccessControl(copy, security);
        }
        catch (Exception)
        {
            // Keeps the folder's permissions, as the file itself had when created.
        }
    }

    public void TurnOnAppendOnly(RedisServiceInfo service, IProgress<string> progress) =>
        RedisProbe.TurnOnAppendOnly(service.Host, service.Port ?? 6379, service.Password, AppendOnlyRewriteTimeout, progress);

    public void TurnOffAppendOnly(RedisServiceInfo service) =>
        RedisProbe.TurnOffAppendOnly(service.Host, service.Port ?? 6379, service.Password);
}

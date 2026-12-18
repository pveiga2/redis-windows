using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace RedisService.Native;

/// <summary>
/// Grants the service account the file access Redis needs when it does not
/// run as LocalSystem.
/// </summary>
[SupportedOSPlatform("windows")]
public static class FolderPermissions
{
    /// <summary>
    /// Give the account Modify rights on a folder (and everything below it),
    /// creating the folder if needed.
    /// </summary>
    public static void GrantModify(string folder, string account)
    {
        var directory = Directory.CreateDirectory(folder);
        var security = directory.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            new NTAccount(account),
            FileSystemRights.Modify | FileSystemRights.Synchronize,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
            PropagationFlags.None,
            AccessControlType.Allow));
        directory.SetAccessControl(security);
    }

    /// <summary>
    /// Give the account read access to a single file.
    /// </summary>
    public static void GrantRead(string file, string account)
    {
        var info = new FileInfo(file);
        var security = info.GetAccessControl();
        security.AddAccessRule(new FileSystemAccessRule(
            new NTAccount(account),
            FileSystemRights.Read | FileSystemRights.Synchronize,
            AccessControlType.Allow));
        info.SetAccessControl(security);
    }
}

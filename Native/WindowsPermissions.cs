#pragma warning disable CA1416 // Windows only, like both programs that use it

using System.Security.AccessControl;
using System.Security.Principal;

namespace RedisService.Native;

/// <summary>The real <see cref="IPermissions"/>: the permission lists (DACLs) of NTFS files and folders.</summary>
public sealed class WindowsPermissions : IPermissions
{
    public static readonly WindowsPermissions Instance = new();

    /// <summary>The SID Windows has for an account name, or null if there is no such account.</summary>
    public static string? LookUpSid(string account)
    {
        try
        {
            // ".\user" is a user of this PC.
            var name = account.StartsWith(@".\", StringComparison.Ordinal) ? Environment.MachineName + account.Substring(1) : account;
            return new NTAccount(name).Translate(typeof(SecurityIdentifier)).Value;
        }
        catch (SystemException) // IdentityNotMappedException, or Windows could not ask the domain
        {
            return null;
        }
    }

    public IReadOnlyList<AccessEntry>? Read(string path)
    {
        var descriptor = new RawSecurityDescriptor(Get(path).GetSecurityDescriptorBinaryForm(), 0);
        if (descriptor.DiscretionaryAcl == null)
            return null;

        var entries = new List<AccessEntry>();
        foreach (var ace in descriptor.DiscretionaryAcl)
        {
            // Conditional entries depend on more than the account: a conditional "allow" doesn't count.
            if (ace is not CommonAce common || common.AceQualifier is not (AceQualifier.AccessAllowed or AceQualifier.AccessDenied)
                || common.IsCallback && common.AceQualifier == AceQualifier.AccessAllowed)
                continue;
            entries.Add(new AccessEntry(
                common.SecurityIdentifier.Value,
                (uint)common.AccessMask,
                common.AceQualifier == AceQualifier.AccessAllowed,
                appliesHere: (common.AceFlags & AceFlags.InheritOnly) == 0,
                appliesToNewFiles: (common.AceFlags & AceFlags.ObjectInherit) != 0));
        }
        return entries;
    }

    public void Allow(string path, string sid, AccessNeed need)
    {
        if (need == AccessNeed.WriteFolder)
            Directory.CreateDirectory(path);

        var isFolder = Directory.Exists(path);
        var rights = FileSystemRights.Synchronize | need switch
        {
            AccessNeed.Read => FileSystemRights.Read,
            AccessNeed.ReadAndRun => FileSystemRights.ReadAndExecute,
            _ => FileSystemRights.Modify
        };
        var inheritance = isFolder ? InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit : InheritanceFlags.None;
        var identity = new SecurityIdentifier(sid);
        var security = Get(path);
        if (security.AreAccessRulesCanonical)
            security.AddAccessRule(new FileSystemAccessRule(identity, rights, inheritance, PropagationFlags.None, AccessControlType.Allow));
        else
            AppendExplicit(security, identity, (int)rights, isFolder ? AceFlags.ContainerInherit | AceFlags.ObjectInherit : AceFlags.None);

        if (isFolder)
            new DirectoryInfo(path).SetAccessControl((DirectorySecurity)security);
        else
            new FileInfo(path).SetAccessControl((FileSecurity)security);
    }

    /// <summary>
    /// The MSYS2 runtime writes permission lists in an order .NET refuses to
    /// extend. Adds the entry after the existing explicit ones, so an
    /// explicit "Deny" stays ahead of it, and keeps the order of the rest.
    /// </summary>
    private static void AppendExplicit(FileSystemSecurity security, SecurityIdentifier identity, int rights, AceFlags flags)
    {
        var descriptor = new RawSecurityDescriptor(security.GetSecurityDescriptorBinaryForm(), 0);
        var acl = descriptor.DiscretionaryAcl!;
        var index = 0;
        while (index < acl.Count && (acl[index].AceFlags & AceFlags.Inherited) == 0)
            index++;
        acl.InsertAce(index, new CommonAce(flags, AceQualifier.AccessAllowed, rights, identity, false, null));
        var bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        security.SetSecurityDescriptorBinaryForm(bytes, AccessControlSections.Access);
    }

    private static FileSystemSecurity Get(string path) => Directory.Exists(path)
        ? new DirectoryInfo(path).GetAccessControl(AccessControlSections.Access)
        : new FileInfo(path).GetAccessControl(AccessControlSections.Access);

    public bool IsNetworkPath(string path)
    {
        if (path.StartsWith(@"\\", StringComparison.Ordinal) && !path.StartsWith(@"\\?\", StringComparison.Ordinal))
            return true;
        try
        {
            return Path.GetPathRoot(path) is { Length: > 0 } root && new DriveInfo(root).DriveType == DriveType.Network;
        }
        catch (Exception)
        {
            return false;
        }
    }
}

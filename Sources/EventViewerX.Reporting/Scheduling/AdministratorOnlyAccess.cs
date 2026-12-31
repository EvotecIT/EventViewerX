using System.Security.AccessControl;
using System.Security.Principal;
using EventViewerX.Providers;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>
/// Finds out whether someone other than an administrator could change files that a scheduled report loads. The report
/// runs as Local System, so such a person could make this computer run anything.
/// </summary>
internal static class AdministratorOnlyAccess {
    private const int GenericWrite = 0x40000000;
    private const int GenericAll = 0x10000000;

    /// <summary>Rights to replace a folder or to give oneself more rights. Creating something new beside it does no harm.</summary>
    private const int ReplaceRights = GenericAll | (int)(FileSystemRights.Delete | FileSystemRights.DeleteSubdirectoriesAndFiles |
        FileSystemRights.ChangePermissions | FileSystemRights.TakeOwnership);

    private const int WriteRights = ReplaceRights | GenericWrite | (int)(FileSystemRights.WriteData | FileSystemRights.AppendData |
        FileSystemRights.WriteExtendedAttributes | FileSystemRights.WriteAttributes);

    /// <summary>Explains who could change a folder and what is in it, or replace a folder above it. Null means nobody.</summary>
    internal static string? FindTreeWeakness(string path) {
        string full = Path.GetFullPath(path);
        return FindParentWeakness(full) ?? FindEntryWeakness(full);
    }

    /// <summary>Explains who could replace a folder by changing one above it. Null means nobody.</summary>
    internal static string? FindParentWeakness(string path) {
        for (DirectoryInfo? parent = Directory.GetParent(Path.GetFullPath(path)); parent != null; parent = parent.Parent) {
            if (FindWeakness(parent, ReplaceRights, allowed: null) is { } weakness) { return weakness; }
        }
        return null;
    }

    /// <summary>Explains who could change one file or folder. Null means only administrators and the allowed account.</summary>
    internal static string? FindWeakness(FileSystemInfo entry, SecurityIdentifier? allowed = null) => FindWeakness(entry, WriteRights, allowed);

    private static string? FindEntryWeakness(string path) {
        var pending = new Stack<DirectoryInfo>();
        var root = new DirectoryInfo(path);
        if (FindWeakness(root) is { } own) { return own; }
        pending.Push(root);
        while (pending.Count > 0) {
            foreach (FileSystemInfo entry in pending.Pop().EnumerateFileSystemInfos()) {
                if (FindWeakness(entry) is { } weakness) { return weakness; }
                if (entry is DirectoryInfo folder) { pending.Push(folder); }
            }
        }
        return null;
    }

    private static string? FindWeakness(FileSystemInfo entry, int rights, SecurityIdentifier? allowed) {
        // A drive is mounted by an administrator, so only what is below it can be a link.
        bool isRoot = entry is DirectoryInfo { Parent: null };
        if (!isRoot && (entry.Attributes & FileAttributes.ReparsePoint) != 0) {
            return $"'{entry.FullName}' is a link to another place.";
        }
        const AccessControlSections sections = AccessControlSections.Owner | AccessControlSections.Access;
        FileSystemSecurity security = entry is DirectoryInfo folder ? folder.GetAccessControl(sections) : ((FileInfo)entry).GetAccessControl(sections);
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        return FindWeakness(security, rights, allowed, identity) is { } who ? $"{who} '{entry.FullName}'." : null;
    }

    /// <summary>Returns the start of a sentence such as <c>CONTOSO\alex can change</c>.</summary>
    internal static string? FindWeakness(FileSystemSecurity security, SecurityIdentifier? allowed, WindowsIdentity identity) =>
        FindWeakness(security, WriteRights, allowed, identity);

    private static string? FindWeakness(FileSystemSecurity security, int rights, SecurityIdentifier? allowed, WindowsIdentity identity) {
        var owner = security.GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier;
        if (!IsTrusted(owner, allowed, identity)) {
            return $"{Describe(owner)} is the owner of";
        }
        foreach (FileSystemAccessRule rule in security.GetAccessRules(includeExplicit: true, includeInherited: true, typeof(SecurityIdentifier))) {
            if (rule.AccessControlType == AccessControlType.Allow && (rule.PropagationFlags & PropagationFlags.InheritOnly) == 0 &&
                ((int)rule.FileSystemRights & rights) != 0 && !IsTrusted((SecurityIdentifier)rule.IdentityReference, allowed, identity)) {
                return $"{Describe((SecurityIdentifier)rule.IdentityReference)} can change";
            }
        }
        return null;
    }

    private static bool IsTrusted(SecurityIdentifier? account, SecurityIdentifier? allowed, WindowsIdentity identity) =>
        account != null && (allowed != null && account.Equals(allowed) || EventProviderManagedDirectorySecurity.IsAdministrativeOwner(account.Value, identity));

    private static string Describe(SecurityIdentifier? account) {
        if (account == null) { return "An unknown account"; }
        try {
            return account.Translate(typeof(NTAccount)).Value;
        } catch (SystemException) {
            // An account that no longer exists, or whose domain can't be asked, has only its number.
            return account.Value;
        }
    }
}

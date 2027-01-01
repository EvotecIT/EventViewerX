using System.Security.AccessControl;
using System.Security.Principal;

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Protects the folder with the setups, and refuses it when someone else could have put something there.</summary>
internal interface IScheduledReportGuard {
    /// <summary>Creates the folder with the setups and gives the accounts that run reports access to it.</summary>
    void Prepare(string root, IEnumerable<string> runAs);

    /// <summary>Creates the folder of one report and gives the accounts that run it only what they need.</summary>
    void PrepareReport(string reportFolder, string stateFolder, IEnumerable<string> runAs);

    /// <summary>Throws when someone other than an administrator could have changed the setups.</summary>
    void Verify(string root, string? reportFolder);
}

/// <summary>Uses the access rules of Windows.</summary>
internal sealed class ScheduledReportGuard : IScheduledReportGuard {
    private const InheritanceFlags Children = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
    private static readonly SecurityIdentifier LocalSystem = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    public void Prepare(string root, IEnumerable<string> runAs) {
        // The folder above also holds other things of EventViewerX, so it keeps its access rules when it exists. Everyone
        // may see what is in it, because the account of a report has to check it too.
        string parent = Path.GetDirectoryName(root)!;
        if (!Directory.Exists(parent)) {
            Create(parent, new[] { new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, AccessControlType.Allow) });
        }
        if (Directory.Exists(root)) {
            Verify(root, null);
        } else {
            Create(root, Array.Empty<FileSystemAccessRule>());
        }
        // An account has to see the folder itself to check it. It can't look into the setups of others.
        Apply(root, runAs.Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(static account => new FileSystemAccessRule(Resolve(account), FileSystemRights.ReadAndExecute, AccessControlType.Allow)));
        Verify(root, null);
    }

    public void PrepareReport(string reportFolder, string stateFolder, IEnumerable<string> runAs) {
        RequireNoLink(stateFolder);
        if (!Directory.Exists(reportFolder)) { Create(reportFolder, Array.Empty<FileSystemAccessRule>()); }
        SecurityIdentifier[] accounts = runAs.Select(Resolve).ToArray();
        Apply(reportFolder, accounts.Select(static account =>
            new FileSystemAccessRule(account, FileSystemRights.ReadAndExecute, Children, PropagationFlags.None, AccessControlType.Allow)));
        if (!Directory.Exists(stateFolder)) { Create(stateFolder, Array.Empty<FileSystemAccessRule>()); }
        // Only an empty folder can become a link. This file keeps the account from emptying it between the check and the change.
        using var hold = new FileStream(Path.Combine(stateFolder, Guid.NewGuid().ToString("N") + ".tmp"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);
        RequireNoLink(stateFolder);
        Apply(stateFolder, accounts.Select(static account =>
            new FileSystemAccessRule(account, FileSystemRights.FullControl, Children, PropagationFlags.None, AccessControlType.Allow)));
    }

    // The account of a report gets full access to this folder, so a link could give it access to another one.
    private static void RequireNoLink(string stateFolder) {
        if (Directory.Exists(stateFolder) && (new DirectoryInfo(stateFolder).Attributes & FileAttributes.ReparsePoint) != 0) {
            throw new UnauthorizedAccessException($"The folder '{stateFolder}' is a link. Delete it and register the report again.");
        }
    }

    public void Verify(string root, string? reportFolder) {
        string? weakness = AdministratorOnlyAccess.FindParentWeakness(root) ?? AdministratorOnlyAccess.FindWeakness(new DirectoryInfo(root));
        if (weakness == null && reportFolder != null) {
            weakness = AdministratorOnlyAccess.FindWeakness(new DirectoryInfo(reportFolder));
            foreach (FileInfo file in weakness == null ? new DirectoryInfo(reportFolder).GetFiles() : Array.Empty<FileInfo>()) {
                weakness ??= AdministratorOnlyAccess.FindWeakness(file);
            }
        }
        if (weakness != null) {
            throw new UnauthorizedAccessException(
                $"The setups of scheduled reports in '{root}' aren't safe to use: {weakness} Only administrators may be able to change them, because the reports run with high rights. " +
                "Check what is in that folder, delete it, and register the reports again.");
        }
    }

    internal static SecurityIdentifier Resolve(string account) {
        try {
            return (SecurityIdentifier)new NTAccount(account).Translate(typeof(SecurityIdentifier));
        } catch (IdentityNotMappedException exception) {
            throw new ArgumentException($"The account '{account}' wasn't found. Check the name, and that Test-ADServiceAccount returns True for it on this computer.", exception);
        }
    }

    // The rules are there from the start. Otherwise someone could put a file into the folder before it is protected.
    private static void Create(string path, IEnumerable<FileSystemAccessRule> rules) {
        DirectorySecurity security = CreateSecurity(rules);
#if NET
        FileSystemAclExtensions.CreateDirectory(security, path);
#else
        Directory.CreateDirectory(path, security);
#endif
        // An existing folder is returned as it is, so one that appeared in the meantime is found here.
        if (AdministratorOnlyAccess.FindWeakness(new DirectoryInfo(path)) is { } weakness) {
            throw new UnauthorizedAccessException($"The folder can't be used: {weakness} Delete it and try again.");
        }
    }

    private static void Apply(string path, IEnumerable<FileSystemAccessRule> rules) => new DirectoryInfo(path).SetAccessControl(CreateSecurity(rules));

    private static DirectorySecurity CreateSecurity(IEnumerable<FileSystemAccessRule> rules) {
        var security = new DirectorySecurity();
        security.SetOwner(Administrators);
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        foreach (SecurityIdentifier account in new[] { LocalSystem, Administrators }) {
            security.AddAccessRule(new FileSystemAccessRule(account, FileSystemRights.FullControl, Children, PropagationFlags.None, AccessControlType.Allow));
        }
        foreach (FileSystemAccessRule rule in rules) { security.AddAccessRule(rule); }
        return security;
    }
}

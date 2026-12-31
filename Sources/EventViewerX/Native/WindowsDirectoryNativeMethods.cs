using System.ComponentModel;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace EventViewerX.Native;

/// <summary>The Windows calls that find domains, forests, trusts and domain controllers.</summary>
internal static unsafe class WindowsDirectoryNativeMethods {
    internal const int ErrorNoSuchDomain = 1355;

    private const uint ForceRediscovery = 0x1;
    private const uint DirectoryServiceRequired = 0x10;
    private const uint WritableRequired = 0x1000;
    private const uint ReturnDnsName = 0x40000000;
    private const uint DomainInForest = 0x1;
    private const uint DirectOutboundTrust = 0x2;
    private const uint DirectInboundTrust = 0x20;
    private const uint ForestTransitive = 0x8;
    private const uint ActiveDirectoryTrust = 2;
    private const int LogonNewCredentials = 9;
    private const int LogonProviderWinNt50 = 3;

    /// <summary>One located domain and a domain controller that answers for it.</summary>
    internal sealed class LocatedDomain {
        internal LocatedDomain(string name, string? forestName, string domainController) {
            Name = name;
            ForestName = forestName;
            DomainController = domainController;
        }

        internal string Name { get; }

        internal string? ForestName { get; }

        internal string DomainController { get; }
    }

    /// <summary>One domain controller as the directory describes it.</summary>
    internal sealed class DomainControllerDetails {
        internal DomainControllerDetails(string name, string? siteName, bool isGlobalCatalog) {
            Name = name;
            SiteName = siteName;
            IsGlobalCatalog = isGlobalCatalog;
        }

        internal string Name { get; }

        internal string? SiteName { get; }

        internal bool IsGlobalCatalog { get; }
    }

    /// <summary>
    /// Runs an operation with other credentials for its network connections, the way "runas /netonly" does. Without
    /// credentials it runs as the current account.
    /// </summary>
    internal static void RunWithCredential(NetworkCredential? credential, Action operation) {
        if (credential == null) {
            operation();
            return;
        }
        string userName = credential.UserName;
        string? domain = string.IsNullOrWhiteSpace(credential.Domain) ? null : credential.Domain;
        int separator = userName.IndexOf('\\');
        if (separator >= 0) {
            domain = userName.Substring(0, separator);
            userName = userName.Substring(separator + 1);
        } else if (userName.IndexOf('@') >= 0) {
            domain = null;
        }
        if (!LogonUser(userName, domain, credential.Password, LogonNewCredentials, LogonProviderWinNt50, out SafeAccessTokenHandle token)) {
            int error = Marshal.GetLastWin32Error();
            token.Dispose();
            throw new Win32Exception(error);
        }
        using (token) {
            WindowsIdentity.RunImpersonated(token, operation);
        }
    }

    /// <summary>Locates a domain by DNS or NetBIOS name, or the domain of this computer when the name is null.</summary>
    /// <param name="domainName">Domain name, or null for the domain of this computer.</param>
    /// <param name="findAnother">
    /// Ignores the domain controller Windows remembers and asks for a writable one, after that one did not answer.
    /// </param>
    internal static LocatedDomain Locate(string? domainName, bool findAnother = false) {
        uint flags = DirectoryServiceRequired | ReturnDnsName | (findAnother ? ForceRediscovery | WritableRequired : 0);
        int error = DsGetDcName(null, domainName, IntPtr.Zero, null, flags, out DomainControllerInfo* info);
        if (error != 0) {
            throw new Win32Exception(error);
        }
        try {
            return new LocatedDomain(
                TrimName(info->DomainName) ?? domainName ?? string.Empty,
                TrimName(info->DnsForestName),
                (TrimName(info->DomainControllerName) ?? string.Empty).TrimStart('\\'));
        } finally {
            NetApiBufferFree((IntPtr)info);
        }
    }

    /// <summary>Returns the DNS names of all domains in the forest of a domain controller.</summary>
    internal static List<string> GetForestDomains(string domainController) =>
        GetTrusts(domainController, DomainInForest, static trust => (trust.Flags & DomainInForest) != 0);

    /// <summary>Returns the forests a forest root domain trusts, or that trust it.</summary>
    /// <remarks>A Kerberos realm, such as the one of Microsoft Entra, can be a forest trust too but has no domain controllers.</remarks>
    internal static List<string> GetTrustedForests(string rootDomainController) =>
        GetTrusts(
            rootDomainController,
            DomainInForest | DirectOutboundTrust | DirectInboundTrust,
            static trust => trust.TrustType == ActiveDirectoryTrust &&
                (trust.TrustAttributes & ForestTransitive) != 0);

    /// <summary>Signs in to a domain controller, which shows that it answers and accepts the account.</summary>
    internal static void Verify(string domainController) {
        ThrowOnError(DsBind(domainController, null, out IntPtr directory));
        DsUnBind(ref directory);
    }

    /// <summary>Returns the domain controllers of a domain, including read-only ones.</summary>
    internal static List<DomainControllerDetails> GetDomainControllers(string domainController, string domainName) {
        ThrowOnError(DsBind(domainController, null, out IntPtr directory));
        try {
            uint level = 3;
            int error = DsGetDomainControllerInfo(directory, domainName, level, out uint count, out IntPtr items);
            if (error != 0) {
                // Domains older than Windows Server 2008 do not know read-only domain controllers.
                level = 2;
                int fallbackError = DsGetDomainControllerInfo(directory, domainName, level, out count, out items);
                ThrowOnError(fallbackError == 0 ? 0 : error);
            }
            try {
                var result = new List<DomainControllerDetails>(checked((int)count));
                for (int index = 0; index < count; index++) {
                    // Level 3 has the read-only flag after the global catalog flag. The fields read here are the same.
                    DomainControllerInfo2* item = level == 3
                        ? (DomainControllerInfo2*)((DomainControllerInfo3*)items + index)
                        : (DomainControllerInfo2*)items + index;
                    string? name = TrimName(item->DnsHostName);
                    if (item->DirectoryServiceEnabled == 0 || name == null) {
                        continue;
                    }
                    result.Add(new DomainControllerDetails(
                        name,
                        TrimName(item->SiteName),
                        item->IsGlobalCatalog != 0));
                }
                return result;
            } finally {
                DsFreeDomainControllerInfo(level, count, items);
            }
        } finally {
            DsUnBind(ref directory);
        }
    }

    private static List<string> GetTrusts(string domainController, uint flags, Func<DomainTrust, bool> include) {
        ThrowOnError(DsEnumerateDomainTrusts(domainController, flags, out DomainTrust* trusts, out uint count));
        try {
            var result = new List<string>();
            for (int index = 0; index < count; index++) {
                string? name = TrimName(trusts[index].DnsDomainName) ?? TrimName(trusts[index].NetbiosDomainName);
                if (name != null && include(trusts[index])) {
                    result.Add(name);
                }
            }
            return result;
        } finally {
            NetApiBufferFree((IntPtr)trusts);
        }
    }

    private static string? TrimName(char* value) {
        if (value == null) {
            return null;
        }
        string text = new string(value).Trim().TrimEnd('.');
        return text.Length == 0 ? null : text;
    }

    private static void ThrowOnError(int error) {
        if (error != 0) {
            throw new Win32Exception(error);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DomainControllerInfo {
        internal char* DomainControllerName;
        internal char* DomainControllerAddress;
        internal uint DomainControllerAddressType;
        internal Guid DomainGuid;
        internal char* DomainName;
        internal char* DnsForestName;
        internal uint Flags;
        internal char* DcSiteName;
        internal char* ClientSiteName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DomainTrust {
        internal char* NetbiosDomainName;
        internal char* DnsDomainName;
        internal uint Flags;
        internal uint ParentIndex;
        internal uint TrustType;
        internal uint TrustAttributes;
        internal IntPtr DomainSid;
        internal Guid DomainGuid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DomainControllerInfo2 {
        internal char* NetbiosName;
        internal char* DnsHostName;
        internal char* SiteName;
        internal char* SiteObjectName;
        internal char* ComputerObjectName;
        internal char* ServerObjectName;
        internal char* NtdsDsaObjectName;
        internal int IsPrimary;
        internal int DirectoryServiceEnabled;
        internal int IsGlobalCatalog;
        internal Guid SiteObjectGuid;
        internal Guid ComputerObjectGuid;
        internal Guid ServerObjectGuid;
        internal Guid NtdsDsaObjectGuid;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DomainControllerInfo3 {
        internal char* NetbiosName;
        internal char* DnsHostName;
        internal char* SiteName;
        internal char* SiteObjectName;
        internal char* ComputerObjectName;
        internal char* ServerObjectName;
        internal char* NtdsDsaObjectName;
        internal int IsPrimary;
        internal int DirectoryServiceEnabled;
        internal int IsGlobalCatalog;
        internal int IsReadOnly;
        internal Guid SiteObjectGuid;
        internal Guid ComputerObjectGuid;
        internal Guid ServerObjectGuid;
        internal Guid NtdsDsaObjectGuid;
    }

    [DllImport("netapi32.dll", EntryPoint = "DsGetDcNameW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DsGetDcName(
        string? computerName,
        string? domainName,
        IntPtr domainGuid,
        string? siteName,
        uint flags,
        out DomainControllerInfo* domainControllerInfo);

    [DllImport("netapi32.dll", EntryPoint = "DsEnumerateDomainTrustsW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DsEnumerateDomainTrusts(
        string? serverName,
        uint flags,
        out DomainTrust* domains,
        out uint domainCount);

    [DllImport("netapi32.dll", ExactSpelling = true)]
    private static extern int NetApiBufferFree(IntPtr buffer);

    [DllImport("ntdsapi.dll", EntryPoint = "DsBindW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DsBind(
        string? domainControllerName,
        string? dnsDomainName,
        out IntPtr directory);

    [DllImport("ntdsapi.dll", EntryPoint = "DsUnBindW", ExactSpelling = true)]
    private static extern int DsUnBind(ref IntPtr directory);

    [DllImport("ntdsapi.dll", EntryPoint = "DsGetDomainControllerInfoW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int DsGetDomainControllerInfo(
        IntPtr directory,
        string domainName,
        uint infoLevel,
        out uint count,
        out IntPtr info);

    [DllImport("ntdsapi.dll", EntryPoint = "DsFreeDomainControllerInfoW", ExactSpelling = true)]
    private static extern void DsFreeDomainControllerInfo(
        uint infoLevel,
        uint count,
        IntPtr info);

    [DllImport("advapi32.dll", EntryPoint = "LogonUserW", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LogonUser(
        string userName,
        string? domain,
        string? password,
        int logonType,
        int logonProvider,
        out SafeAccessTokenHandle token);
}

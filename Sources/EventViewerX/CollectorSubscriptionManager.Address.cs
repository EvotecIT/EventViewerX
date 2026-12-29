using System.Security.AccessControl;

namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const string CollectorServiceSid = "S-1-5-80-4059739203-877974739-1245631912-527174227-2996563517";
    private const int GenericExecute = 0x20000000;
    private const string CollectorAddress = "http://+:5985/wsman/";

    /// <summary>
    /// Returns the access rights of the address on which events arrive when they keep the collector service out, or null.
    /// Newer Windows versions give each service its own process when there is enough memory. The address then has to allow
    /// the collector service next to Windows Remote Management, and often does not. Computers get error 2150859027.
    /// </summary>
    internal static string? FindBlockingAddressAccess(CancellationToken cancellationToken) {
        string collector = ServiceValue(RunServiceTool(null, cancellationToken, "queryex", "Wecsvc"), "PID");
        string winRm = ServiceValue(RunServiceTool(null, cancellationToken, "queryex", "WinRM"), "PID");
        if (collector is "" or "0" || winRm == "0" || collector == winRm) { return null; }
        return ReadAddressAccess(cancellationToken) is { } access && !AllowsCollector(access) ? access : null;
    }

    private static string? ReadAddressAccess(CancellationToken cancellationToken) =>
        AddressAccess(RunSystemTool("netsh.exe", new[] { "http", "show", "urlacl", "url=" + CollectorAddress }, cancellationToken));

    /// <summary>Reads the access rights from the output of netsh, or null when there are none.</summary>
    internal static string? AddressAccess(string output) {
        System.Text.RegularExpressions.Match access = System.Text.RegularExpressions.Regex.Match(output, @"SDDL:\s*(D:\S+)");
        return access.Success ? access.Groups[1].Value : null;
    }

    /// <summary>Whether the first entry that decides about the collector service lets it use the address.</summary>
    internal static bool AllowsCollector(string access) => CollectorEntry(access)?.AceQualifier == AceQualifier.AccessAllowed;

    private static CommonAce? CollectorEntry(string access) => new RawSecurityDescriptor(access).DiscretionaryAcl?.OfType<CommonAce>()
        .FirstOrDefault(static ace => (ace.AccessMask & (GenericExecute | GenericAll)) != 0 && ace.SecurityIdentifier.Value == CollectorServiceSid);

    private static void AllowCollectorAddress(string access, CancellationToken cancellationToken) {
        if (CollectorEntry(access) != null) {
            throw new InvalidOperationException($"The access rights of {CollectorAddress} deny it to the collector service. Remove that entry first.");
        }
        SetAddressAccess(access + "(A;;GX;;;" + CollectorServiceSid + ")", access, cancellationToken);
    }

    /// <summary>
    /// Replaces the access rights. Windows can only delete and add them, so a failure puts the previous ones back, and
    /// nothing can cancel the change once it has begun.
    /// </summary>
    private static void SetAddressAccess(string access, string? previous, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        try {
            if (previous != null) { RunSystemTool("netsh.exe", new[] { "http", "delete", "urlacl", "url=" + CollectorAddress }, CancellationToken.None); }
            AddAddressAccess(access);
        } catch when (previous != null) {
            if (ReadAddressAccess(CancellationToken.None) == null) { AddAddressAccess(previous); }
            throw;
        }
        StopService("Wecsvc", null, CancellationToken.None);
        StartService("Wecsvc", null, CancellationToken.None);
    }

    private static void AddAddressAccess(string access) =>
        RunSystemTool("netsh.exe", new[] { "http", "add", "urlacl", "url=" + CollectorAddress, "sddl=" + access }, CancellationToken.None);

    internal static string RunCollectorUtility(IReadOnlyList<string> arguments, CancellationToken cancellationToken) => RunWecUtil(arguments, cancellationToken);
}

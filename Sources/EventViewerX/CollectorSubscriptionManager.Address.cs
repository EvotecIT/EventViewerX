namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const string CollectorServiceSid = "S-1-5-80-4059739203-877974739-1245631912-527174227-2996563517";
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
        return BlockingAccess(RunSystemTool("netsh.exe", new[] { "http", "show", "urlacl", "url=" + CollectorAddress }, cancellationToken));
    }

    /// <summary>Reads the access rights from the output of netsh, or null when there are none or the collector service is allowed.</summary>
    internal static string? BlockingAccess(string output) {
        System.Text.RegularExpressions.Match access = System.Text.RegularExpressions.Regex.Match(output, @"SDDL:\s*(D:\S+)");
        return access.Success && access.Value.IndexOf(CollectorServiceSid, StringComparison.OrdinalIgnoreCase) < 0 ? access.Groups[1].Value : null;
    }

    private static void AllowCollectorAddress(string access, CancellationToken cancellationToken) =>
        SetAddressAccess(access + "(A;;GX;;;" + CollectorServiceSid + ")", access, cancellationToken);

    /// <summary>Replaces the access rights. Windows can only delete and add them, so a failure puts the previous ones back.</summary>
    private static void SetAddressAccess(string access, string? previous, CancellationToken cancellationToken) {
        RunSystemTool("netsh.exe", new[] { "http", "delete", "urlacl", "url=" + CollectorAddress }, cancellationToken);
        try {
            RunSystemTool("netsh.exe", new[] { "http", "add", "urlacl", "url=" + CollectorAddress, "sddl=" + access }, CancellationToken.None);
        } catch when (previous != null) {
            RunSystemTool("netsh.exe", new[] { "http", "add", "urlacl", "url=" + CollectorAddress, "sddl=" + previous }, CancellationToken.None);
            throw;
        }
        StopService("Wecsvc", null, CancellationToken.None);
        StartService("Wecsvc", null, CancellationToken.None);
    }

    internal static string RunCollectorUtility(IReadOnlyList<string> arguments, CancellationToken cancellationToken) => RunWecUtil(arguments, cancellationToken);
}

using System.Globalization;
using EventViewerX.Rules;
using EventViewerX.Rules.ActiveDirectory;
using static EventViewerX.Reporting.EventIssueContext;

namespace EventViewerX.Reporting;

internal static partial class EventIssueCatalog {
    private const string DirectoryArea = "Active Directory";
    private const string DirectoryService = "Microsoft-Windows-ActiveDirectory_DomainService";
    private const string Replication = "NTDS Replication";
    private const string GroupPolicyObject = "Group Policy object";

    private static IEnumerable<EventIssueDefinition> DirectoryRules() {
        yield return Problem("replication-stopped", DirectoryArea, DirectoryService, new[] { 2042 }, (events, text) => {
            text.Title = $"A domain controller was out of replication for longer than the tombstone lifetime{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Critical;
            text.Impact = "Windows refuses to replicate with it, so directory changes no longer reach every domain controller.";
            text.LikelyCause = "Replication was broken, or the domain controller was switched off for too long.";
            text.Step("Don't force replication first; it can bring deleted objects back.");
            text.Step("Demote and rebuild the domain controller that was left behind, or remove lingering objects before allowing replication.");
        }).Also(Replication, 2042);

        yield return Problem("replication-lingering", DirectoryArea, DirectoryService, new[] { 1388, 1988 }, (events, text) => {
            text.Title = $"Deleted directory objects are still present on a domain controller{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Domain controllers disagree about what exists, and deleted accounts can reappear.";
            text.LikelyCause = "A domain controller was offline for longer than the tombstone lifetime and then came back.";
            text.Step("Run repadmin /removelingeringobjects with /advisory_mode, review the result, then remove them.");
        }).Also(Replication, 1388, 1988);

        yield return Problem("replication-failing", DirectoryArea, DirectoryService, new[] { 1311, 1864, 1925, 2087, 2088 }, (events, text) => {
            text.Title = $"Active Directory replication is failing{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "Password changes, group changes and new accounts don't reach every domain controller.";
            text.LikelyCause = events.Only(2087, 2088).Count > 0
                ? "A replication partner's name couldn't be resolved in DNS."
                : "A replication partner can't be reached, or the sites and links don't connect every domain controller.";
            text.Fact("Partner", events.Summary(ReplicationPartner));
            text.Step("Run repadmin /replsummary to see which partners fail and why.");
            text.Step("Run dcdiag /test:dns on the domain controllers named there.");
        }).Also(Replication, 1311, 1864, 1925, 2087, 2088).Also("NTDS KCC", 1311, 1925);

        yield return Problem(FileReplicationId, DirectoryArea, "DFSR", new[] { 2104, 2213, 4004, 4012, 5002, 5008, 5014 }, (events, text) => {
            bool offline = events.Only(4012).Count > 0;
            bool failed = events.Only(2104, 4004).Count > 0;
            bool stopped = offline || failed || events.Only(2213).Count > 0;
            text.Title = stopped
                ? $"DFS Replication has stopped{events.OnComputers}"
                : $"DFS Replication couldn't reach a partner {events.Times}{events.OnComputers}";
            text.Severity = stopped ? EventDetectionSeverity.High : EventDetectionSeverity.Medium;
            text.Impact = "Replicated folders drift apart. If this is SYSVOL, computers get different Group Policy depending on the domain controller.";
            text.LikelyCause = offline ? "The server was out of contact for longer than DFS Replication allows."
                : failed ? "The service reported an error with its database or with the folder."
                : stopped ? "The database wasn't closed cleanly, and replication waits for someone to resume it."
                : "The partner was down, unreachable or not running the service.";
            text.Fact("Partner", events.Summary(new[] { "Partner", "PartnerName" }));
            text.Fact("Replication group", events.Summary(new[] { "ReplicationGroup", "ReplicationGroupName" }));
            text.Fact("Error", events.Summary(new[] { "ErrorCode" }));
            text.Step(stopped
                ? "Back up the replicated folder, then follow the recovery command given in the event's own message."
                : "Check that the partner is running and that its DFS Replication service is started.");
            text.Step("Run dfsrdiag backlog to see what is still waiting to replicate.");
        });

        yield return Problem(FileReplicationRepairId, DirectoryArea, "DFSR", new[] { 2212 }, (events, text) => {
            text.Title = $"DFS Replication repairs its database after an unclean shutdown{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Nothing replicates on the volume until the repair is done.";
            text.LikelyCause = "The computer or the service stopped without shutting down.";
            text.WaitStep("Wait for event 2214, which says that the repair is done. With many files it can take hours.");
            text.Step("Find out why the computer stopped.");
        });

        yield return Problem(SysvolWaitingId, DirectoryArea, "DFSR", new[] { 4612, 4614 }, (events, text) => {
            text.Title = $"SYSVOL is waiting for its first replication{events.OnComputers}";
            text.Severity = EventDetectionSeverity.High;
            text.Impact = "The domain controller doesn't offer sign-ins and Group Policy until it has SYSVOL from a partner.";
            text.LikelyCause = "It is new or was reset, and no partner with a complete SYSVOL can be reached.";
            text.Fact("Folder", events.Summary(new[] { "Folder", "NoNameA1" }));
            text.Step("Check that the partner is running and that its own SYSVOL replicates.");
            text.WaitStep("Wait for event 4604, which says that SYSVOL is ready.");
        });

        yield return Problem("ldap-unprotected", DirectoryArea, DirectoryService, new[] { 2887 }, (events, text) => {
            // One 2887 counts a whole day; the 2889 records name each sign-in.
            EventIssueContext summaries = events.Only(2887);
            int simple = Total(summaries, "SimpleBindsWithoutTls", "NoNameA0");
            int unsigned = Total(summaries, "NegotiateBindsWithoutSigning", "NoNameA1");
            EventReportRow[] signIns = events.Rows.Concat(events.RelatedRows).Where(static row => row.EventId == 2889).ToArray();
            int count = Math.Max(simple + unsigned, signIns.Length);
            text.Title = count == 0
                ? $"LDAP sign-ins without protection were accepted{events.OnComputers}"
                : $"{Plural(count, "LDAP sign-in")} without protection {(count == 1 ? "was" : "were")} accepted{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "Passwords sent this way can be read on the network, or the connection can be taken over.";
            text.LikelyCause = "Applications, printers or phones are still set up for plain LDAP.";
            text.Fact("Readable password, no TLS", simple == 0 ? null : Number(simple));
            text.Fact("Without signing", unsigned == 0 ? null : Number(unsigned));
            var clients = new EventIssueContext(null, signIns, Array.Empty<EventReportRow>());
            text.Fact("Accounts", clients.Summary(new[] { "AccountName", "NoNameA1" }));
            text.Fact("From", clients.Summary(LdapClient));
            text.Step(signIns.Length == 0
                ? "Set the LDAP diagnostic level to 2 on the domain controllers, so event 2889 names each account and address."
                : "Switch the accounts in the evidence to LDAPS or signed LDAP.");
            text.Step("When nothing is left, require LDAP signing and channel binding on the domain controllers.");
        }).Related(DirectoryService, 2889);

        yield return Problem("machine-account", DirectoryArea, Netlogon, new[] { 5722, 5723, 5805 }, (events, text) => {
            text.Title = $"Computers failed to authenticate to a domain controller {events.Times}{events.OnComputers}";
            text.Severity = EventDetectionSeverity.Medium;
            text.Impact = "People can't sign in to the affected computers with their domain accounts.";
            text.LikelyCause = "The computer's password no longer matches its account, or the account was deleted or reused.";
            text.Step("Find the computer named in the event and run Test-ComputerSecureChannel -Repair on it.");
        });

        yield return Change("directory-object", DirectoryArea, Security, new[] { 5136, 5137, 5139, 5141 }, (events, text) => {
            string kind = DirectoryKind(events.Common("ObjectClass"));
            string name = events.Common("GpoName") ?? (events.Subject == null ? "with no recorded name" : LeafName(events.Subject));
            bool deleted = events.Only(5141).Count > 0;
            string verb = deleted ? "deleted"
                : events.Only(5137).Count > 0 ? "created"
                : events.Only(5139).Count == events.Count ? "moved"
                : "changed";
            text.Title = $"{kind} {name} was {verb}";
            text.Severity = kind == GroupPolicyObject || deleted ? EventDetectionSeverity.Medium : EventDetectionSeverity.Low;
            text.Impact = kind == GroupPolicyObject ? "It affects every computer and user the policy is linked to." : string.Empty;
            text.Fact("By", Actors(events));
            text.Fact("Attributes", events.Summary(new[] { "AttributeLDAPDisplayName", "AttributeName", "FieldChanged" }, maximum: 6));
            text.Fact("Object", events.Subject);
            text.Step("Confirm the change was planned.");
        }).GroupBy("ObjectDN", "ObjectName", "User", "Group", "ComputerObject", "OrganizationalUnit", "LinkedTo", "GpoName", "GroupPolicyDisplayName");
    }

    /// <summary>Whether an outage is over and needs no attention: a short one, or one that belongs to starting up.</summary>
    internal static bool IsInterruption(EventReportOutage outage) => outage.State == EventReportOutageState.Recovered
        && (outage.IsBrief || outage.Rows.All(static row => row.EventId is 2212 or 4612 or 4614));

    internal const string FileReplicationId = "dfs-replication";
    private const string FileReplicationRepairId = "dfs-replication-repair", SysvolWaitingId = "sysvol-waiting";

    /// <summary>Whether outages say how the issue ended.</summary>
    internal static bool HasOutages(EventIssueDefinition definition) => definition.Id is FileReplicationId or FileReplicationRepairId or SysvolWaitingId;

    /// <summary>Adds what the outages say about the events: whether replication works again and how many a restart explains.</summary>
    internal static void DescribeOutages(EventIssueDefinition definition, IReadOnlyList<EventReportOutage> outages, EventIssueText text) {
        if (outages.Count == 0) {
            return;
        }
        int open = outages.Count(static outage => outage.State != EventReportOutageState.Recovered);
        if (open == 0) {
            text.Title += " and works again";
            text.RemoveWaitStep();
        }
        text.Fact("Outages", outages.Count.ToString(CultureInfo.InvariantCulture) + (open == 0 ? ", all recovered" : ", " + open.ToString(CultureInfo.InvariantCulture) + " without a recorded recovery"));
        int restarted = outages.Count(static outage => outage.Restart != null);
        if (restarted > 0) {
            string restart = restarted == outages.Count
                ? "A domain controller or its partner restarted at that time."
                : $"A domain controller or its partner restarted at the time of {restarted.ToString(CultureInfo.InvariantCulture)} of the {outages.Count.ToString(CultureInfo.InvariantCulture)} outages.";
            // Only a lost partner needs the restart as its cause. The other events say themselves what happened.
            if (definition.Id == FileReplicationId && outages.All(static outage => outage.Rows.All(static row => row.EventId is 5002 or 5008 or 5014))) {
                text.LikelyCause = restart;
            } else {
                text.Fact("Restart", restart);
            }
        }
    }

    /// <summary>Counts the pauses. One pause can have several events.</summary>
    internal static void DescribeInterruptions(int pauses, EventIssueContext events, EventIssueText text) =>
        text.Title = $"DFS Replication paused {TimesText(pauses)}{events.OnComputers} and continued";

    /// <summary>Replication that stopped for a moment and works again. The events alone look like failures.</summary>
    internal static readonly EventIssueDefinition ReplicationInterruption = Problem("replication-interruption", DirectoryArea, "DFSR", Array.Empty<int>(), (events, text) => {
        text.Severity = EventDetectionSeverity.Informational;
        bool backup = events.Common(static row => RuleHelpers.ParseCode(Field(row, "ErrorCode", "NoNameA" + SysvolReplicationState.ErrorField(row.EventId))) == 9036 ? "backup" : null) != null;
        text.LikelyCause = backup ? "A backup pauses it for a moment."
            : events.Rows.All(static row => row.EventId == 2212) ? "The computer or the service stopped without shutting down, so the database was checked first."
            : events.Rows.All(static row => row.EventId is 4612 or 4614) ? "The domain controller was new or was reset, and got SYSVOL from a partner."
            : "A partner restarted, or its service did.";
        text.Fact("Partner", events.Summary(static row => Field(row, "Partner") ?? (row.EventId is 5002 or 5008 or 5014 ? Field(row, "NoNameA1") : null)));
        text.Step("Nothing to do. Look at the replication page if it happens at unexpected times.");
    });

    private static int Total(EventIssueContext events, params string[] fields) =>
        events.Rows.Sum(row => int.TryParse(Field(row, fields), out int value) ? value : 0);

    private static string DirectoryKind(string? objectClass) => objectClass?.ToLowerInvariant() switch {
        "grouppolicycontainer" => GroupPolicyObject,
        "organizationalunit" => "Organizational unit",
        "user" or "inetorgperson" => "User",
        "computer" => "Computer",
        "group" => "Group",
        "dnsnode" => "DNS record",
        "dnszone" => "DNS zone",
        _ => "Directory object"
    };

    /// <summary>The address of an unprotected LDAP sign-in. Raw records add a port that changes with every connection.</summary>
    internal static bool IsUnprotectedLdap(EventReportRow row) =>
        row.EventId == 2889 && row.Provider.Equals(DirectoryService, StringComparison.OrdinalIgnoreCase);

    internal static string? LdapClient(EventReportRow row) => Field(row, "RemoteIp")
        ?? (Field(row, "NoNameA0") is { } endpoint ? ADLdapBindingDetails.ParseEndpoint(endpoint).ip : null);
}

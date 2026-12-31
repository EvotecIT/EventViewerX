namespace EventViewerX;

public static partial class EventTypeCatalog {
    private static readonly IReadOnlyDictionary<EventType, string> UnavailableSources =
        new Dictionary<EventType, string> {
            [EventType.DhcpLeaseCreated] = "The DHCP server writes new leases to its text log, not to a Windows event log.",
            [EventType.SqlDatabaseCreated] = "SQL Server event 17137 means that a database started and 1802 that creating one failed. Only SQL Server Audit records a created database.",
            [EventType.NetworkPromiscuousMode] = "NDIS event 10400 means that a network adapter was reset and 10401 is about time stamps. Neither says that an adapter captures all traffic.",
            [EventType.HyperVCheckpointCreated] = "Hyper-V has no event for a created checkpoint. HyperVOperationFailed has the checkpoints that failed.",
            [EventType.AADConnectRunProfile] = "Directory Synchronization event 906 is a general error and doesn't say that a run profile finished. SyncCompleted has finished synchronizations."
        };

    internal static string? GetUnavailableSourceReason(EventType type) {
        EnsureInitialized();
        string[] reasons = Expand(new[] { type })
            .Where(IsSourceUnavailable)
            .Select(leaf => $"{leaf}: {UnavailableSources[leaf]}")
            .ToArray();
        return reasons.Length == 0 ? null : string.Join(" ", reasons);
    }

    private static void EnsureSourcesAvailable(IReadOnlyList<EventType> expanded) {
        EnsureInitialized();
        string[] reasons = expanded.Where(IsSourceUnavailable)
            .Select(type => $"{type}: {UnavailableSources[type]}")
            .ToArray();
        if (reasons.Length > 0) {
            throw new NotSupportedException(string.Join(" ", reasons) +
                " Choose another event type, or read the log itself by log name and event ID.");
        }
    }

    private static bool IsSourceUnavailable(EventType type) => UnavailableSources.ContainsKey(type) &&
        (_discoveryMode == EventRuleDiscoveryMode.Reflection ||
         !_ruleFactories.TryGetValue(type, out RuleFactoryRegistration? registration) || registration.IsBuiltIn);
}
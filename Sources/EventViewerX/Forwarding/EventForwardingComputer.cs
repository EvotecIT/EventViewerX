namespace EventViewerX;

/// <summary>
/// A computer that was set up from this collector. The collector remembers it until its settings are undone, also when the
/// subscription is gone by then.
/// </summary>
internal sealed class EventForwardingComputer {
    private const string Prefix = "Computer:";

    internal EventForwardingComputer(string name, string sid, IReadOnlyList<string> collectors) {
        Name = name;
        Sid = sid;
        Collectors = collectors;
    }

    /// <summary>The name under which the computer was reached. A subscription stores only its account.</summary>
    internal string Name { get; }
    internal string Sid { get; }
    /// <summary>Names of this collector that the computer sends to.</summary>
    internal IReadOnlyList<string> Collectors { get; }

    internal static IReadOnlyList<EventForwardingComputer> Read(IReadOnlyDictionary<string, string> record) => record
        .Where(static item => item.Key.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
        .Select(static item => (Sid: item.Key.Substring(Prefix.Length), Parts: item.Value.Split(';')))
        .Where(static item => item.Parts.Length > 1)
        .Select(static item => new EventForwardingComputer(item.Parts[0], item.Sid, item.Parts.Skip(1).ToArray())).ToArray();

    internal static void Remember(IEventForwardingSourceHost collector, string name, string sid, string collectorName) {
        EventForwardingComputer? known = Read(collector.ReadRecord()).FirstOrDefault(item => item.Sid == sid);
        IEnumerable<string> names = (known?.Collectors ?? Array.Empty<string>()).Concat(new[] { collectorName }).Distinct(StringComparer.OrdinalIgnoreCase);
        collector.WriteRecord(Prefix + sid, name + ";" + string.Join(";", names));
    }

    internal static void Forget(IEventForwardingSourceHost collector, string sid) => collector.WriteRecord(Prefix + sid, null);

    /// <summary>Whether one of these subscriptions may still expect events. Who is in a group is not known here, so a group counts.</summary>
    internal bool IsNeeded(IEnumerable<CollectorSubscriptionSourceAccount> allowed) =>
        allowed.Any(account => account.IsGroup ||
            (account.Sid != null ? string.Equals(account.Sid, Sid, StringComparison.OrdinalIgnoreCase) : EventLogTarget.IsSameHost(account.Name, Name)));
}

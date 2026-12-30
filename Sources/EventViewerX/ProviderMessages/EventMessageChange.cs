namespace EventViewerX;

/// <summary>What happened to the text of an event.</summary>
public enum EventMessageChangeKind {
    /// <summary>The event is new.</summary>
    Added,
    /// <summary>The event doesn't exist any more.</summary>
    Removed,
    /// <summary>The text is different.</summary>
    Changed
}

/// <summary>A difference between two sets of provider texts.</summary>
public sealed class EventMessageChange {
    internal EventMessageChange(string providerName, EventMessageChangeKind change, EventProviderMessage item, string? before, string? after) {
        ProviderName = providerName;
        Change = change;
        Id = item.Id;
        Version = item.Version;
        Qualifiers = item.Qualifiers;
        Before = before;
        After = after;
    }

    /// <summary>Provider name.</summary>
    public string ProviderName { get; }
    /// <summary>Event identifier.</summary>
    public int Id { get; }
    /// <summary>Event version, or null for older providers.</summary>
    public byte? Version { get; }
    /// <summary>Qualifiers that belong to the identifier of older providers.</summary>
    public ushort? Qualifiers { get; }
    /// <summary>What happened to the text.</summary>
    public EventMessageChangeKind Change { get; }
    /// <summary>The earlier text.</summary>
    public string? Before { get; }
    /// <summary>The later text.</summary>
    public string? After { get; }

    /// <summary>
    /// Finds the events that were added, removed or changed. Only providers in both files are compared, because a
    /// provider that somebody didn't save says nothing.
    /// </summary>
    /// <param name="previous">The earlier texts.</param>
    /// <param name="current">The later texts.</param>
    /// <param name="previousComputer">Computer whose texts are used from the earlier file. By default, the newest ones.</param>
    /// <param name="currentComputer">Computer whose texts are used from the later file. By default, the newest ones.</param>
    public static IReadOnlyList<EventMessageChange> Compare(EventMessageFile previous, EventMessageFile current, string? previousComputer = null, string? currentComputer = null) {
        if (previous == null) { throw new ArgumentNullException(nameof(previous)); }
        if (current == null) { throw new ArgumentNullException(nameof(current)); }
        var changes = new List<EventMessageChange>();
        ILookup<string, EventProviderMessages> earlier = Select(previous, previousComputer).ToLookup(static item => item.ProviderName, StringComparer.OrdinalIgnoreCase);
        foreach (EventProviderMessages after in Select(current, currentComputer)) {
            EventProviderMessages? before = earlier[after.ProviderName].FirstOrDefault(after.IsSameProvider);
            if (before == null) { continue; }
            Dictionary<(int, byte?, ushort?), EventProviderMessage> old = Index(before);
            Dictionary<(int, byte?, ushort?), EventProviderMessage> now = Index(after);
            foreach (var key in old.Keys.Union(now.Keys).OrderBy(static key => key.Item1).ThenBy(static key => key.Item2).ThenBy(static key => key.Item3)) {
                old.TryGetValue(key, out EventProviderMessage? was);
                now.TryGetValue(key, out EventProviderMessage? becomes);
                if (was?.Text == becomes?.Text) { continue; }
                changes.Add(new EventMessageChange(after.ProviderName,
                    was == null ? EventMessageChangeKind.Added : becomes == null ? EventMessageChangeKind.Removed : EventMessageChangeKind.Changed,
                    becomes ?? was!, was?.Text, becomes?.Text));
            }
        }
        return changes;
    }

    private static IEnumerable<EventProviderMessages> Select(EventMessageFile file, string? computer) => file.Providers
        .Where(item => computer == null || item.Computers.Contains(computer, StringComparer.OrdinalIgnoreCase))
        .GroupBy(static item => (item.ProviderName.ToUpperInvariant(), item.Culture.ToUpperInvariant()))
        .Select(static group => group.OrderByDescending(static item => item.CapturedUtc).First());

    private static Dictionary<(int, byte?, ushort?), EventProviderMessage> Index(EventProviderMessages messages) {
        var result = new Dictionary<(int, byte?, ushort?), EventProviderMessage>();
        foreach (EventProviderMessage item in messages.Events) { result[(item.Id, item.Version, item.Qualifiers)] = item; }
        return result;
    }
}

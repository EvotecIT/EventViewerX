namespace EventViewerX.Presentation;

/// <summary>Counts the values of one field and stops learning new ones at a limit, so millions of events stay cheap.</summary>
internal sealed class EventValueCounts {
    private const int MaximumValues = 10000;
    private readonly Dictionary<string, long> _counts = new(StringComparer.OrdinalIgnoreCase);

    internal int Distinct => _counts.Count;

    /// <summary>Whether some values were not counted because there were too many different ones.</summary>
    internal bool IsPartial { get; private set; }

    /// <summary>How many different values there are, marked when there are more than were counted.</summary>
    internal string Total(string noun) => Distinct.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + (IsPartial ? "+" : string.Empty) + " " + noun + "s";

    internal void Add(string value) {
        if (value.Length == 0) { return; }
        if (_counts.TryGetValue(value, out long count)) {
            _counts[value] = count + 1;
        } else if (_counts.Count < MaximumValues) {
            _counts.Add(value, 1);
        } else {
            IsPartial = true;
        }
    }

    internal IReadOnlyList<KeyValuePair<string, long>> Top(int limit) => _counts
        .OrderByDescending(static item => item.Value)
        .ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
        .Take(limit)
        .ToArray();
}

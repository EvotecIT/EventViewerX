using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>Counts the values of one field and stops learning new ones at a limit, so millions of events stay cheap.</summary>
internal sealed class EventValueCounts {
    private const int MaximumValues = 10000;
    private readonly Dictionary<string, long> _counts = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EventWeight> _weights = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, long> _marked = new(StringComparer.OrdinalIgnoreCase);
    private long _total;

    internal int Distinct => _counts.Count;

    /// <summary>Whether some values were not counted because there were too many different ones.</summary>
    internal bool IsPartial { get; private set; }

    /// <summary>How many different values there are, marked when there are more than were counted.</summary>
    internal string Total(string noun) => Distinct.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + (IsPartial ? "+" : string.Empty) + " " + noun + "s";

    internal void Add(string value, EventWeight weight = EventWeight.Other) {
        if (value.Length == 0) { return; }
        _total++;
        if (_counts.TryGetValue(value, out long count)) {
            _counts[value] = count + 1;
            if (weight < _weights[value]) { _weights[value] = weight; }
        } else if (_counts.Count < MaximumValues) {
            _counts.Add(value, 1);
            _weights.Add(value, weight);
        } else {
            IsPartial = true;
            return;
        }
        if (weight != EventWeight.Other) { _marked[value] = _marked.TryGetValue(value, out long marked) ? marked + 1 : 1; }
    }

    internal IReadOnlyList<KeyValuePair<string, long>> Top(int limit) => _counts
        .OrderByDescending(static item => item.Value)
        .ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
        .Take(limit)
        .ToArray();

    /// <summary>The most frequent values as bars, with their share. A color marks values that stand out from the others.</summary>
    /// <param name="content">Receives the bars.</param>
    /// <param name="limit">How many values to show.</param>
    /// <param name="barWidth">Width of the longest bar.</param>
    /// <param name="shares">Whether to show the share of each value.</param>
    /// <param name="mostly">Whether a value needs a color for at least half of what was counted, so one error doesn't color a thousand events.</param>
    internal void Chart(ContentBuilder content, int limit = 5, int barWidth = 16, bool shares = true, bool mostly = true) {
        IReadOnlyList<KeyValuePair<string, long>> top = Top(limit);
        bool marks = _weights.Values.Distinct().Skip(1).Any();
        var distribution = new Distribution { BarWidth = barWidth };
        foreach (KeyValuePair<string, long> item in top) {
            HealthState? state = !marks || _weights[item.Key] == EventWeight.Other || mostly && _marked[item.Key] * 2 < item.Value ? null
                : _weights[item.Key] == EventWeight.Serious ? HealthState.Failing : HealthState.Warning;
            distribution.Add(item.Key, item.Value, state, !shares ? string.Empty : ((double)item.Value / _total).ToString("P0", System.Globalization.CultureInfo.InvariantCulture).Replace(" ", string.Empty));
        }
        content.Add(distribution);
        if (Distinct > top.Count) {
            content.Add(TextBlock.Plain("+" + DisplayText.Count(Distinct - top.Count, "other", "others") + (IsPartial ? " or more" : string.Empty), ThemeToken.Muted));
        }
    }
}

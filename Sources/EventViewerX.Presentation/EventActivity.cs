namespace EventViewerX.Presentation;

/// <summary>How much an event matters. Charts draw each group in its own color.</summary>
internal enum EventWeight {
    Serious,
    Warning,
    Other
}

/// <summary>Counts events over time in a limited amount of memory by widening its steps as the period grows.</summary>
internal sealed class EventActivity {
    internal const int Weights = 3;
    private readonly int _maximumSteps;
    private readonly long[] _totals = new long[Weights];
    private Dictionary<long, long[]> _counts = new();
    private long _step = TimeSpan.TicksPerSecond;

    /// <summary>Steps have to stay much shorter than a bar, or bars next to each other would cover a different number of them.</summary>
    internal EventActivity(int maximumSteps = 4000) => _maximumSteps = maximumSteps;

    internal DateTime? First { get; private set; }
    internal DateTime? Last { get; private set; }

    /// <summary>Whether the events are spread over some time.</summary>
    internal bool HasPeriod => First != null && Last!.Value.Ticks / _step > First.Value.Ticks / _step;

    internal long Total(EventWeight weight) => _totals[(int)weight];

    internal void Add(DateTime time, EventWeight weight = EventWeight.Other) {
        DateTime utc = time.ToUniversalTime();
        if (First == null || utc < First) { First = utc; }
        if (Last == null || utc > Last) { Last = utc; }
        _totals[(int)weight]++;
        long key = utc.Ticks / _step;
        if (!_counts.TryGetValue(key, out long[]? counts)) { _counts.Add(key, counts = new long[Weights]); }
        counts[(int)weight]++;
        while (_counts.Count > _maximumSteps) { Widen(); }
    }

    /// <summary>Counts for equal parts of a period, oldest first. Events outside the period count in its first or last part.</summary>
    internal long[][] Parts(DateTime startUtc, long partTicks, int parts) {
        var values = new long[parts][];
        for (int index = 0; index < parts; index++) { values[index] = new long[Weights]; }
        foreach (KeyValuePair<long, long[]> item in _counts) {
            long index = Math.Max(0, Math.Min(parts - 1, (item.Key * _step - startUtc.Ticks) / partTicks));
            for (int weight = 0; weight < Weights; weight++) { values[index][weight] += item.Value[weight]; }
        }
        return values;
    }

    /// <summary>Counts for equal parts of a period, all events together.</summary>
    internal double[] Totals(DateTime startUtc, DateTime endUtc, int parts) =>
        Parts(startUtc, Math.Max(1, (endUtc.Ticks - startUtc.Ticks) / parts + 1), parts).Select(static counts => (double)counts.Sum()).ToArray();

    /// <summary>A copy that a chart can read while more events arrive.</summary>
    internal EventActivity Snapshot() {
        var copy = new EventActivity(_maximumSteps) { _step = _step, First = First, Last = Last };
        foreach (KeyValuePair<long, long[]> item in _counts) { copy._counts.Add(item.Key, (long[])item.Value.Clone()); }
        Array.Copy(_totals, copy._totals, Weights);
        return copy;
    }

    private void Widen() {
        _step *= 2;
        var wider = new Dictionary<long, long[]>();
        foreach (KeyValuePair<long, long[]> item in _counts) {
            long key = item.Key / 2;
            if (!wider.TryGetValue(key, out long[]? counts)) {
                wider.Add(key, item.Value);
                continue;
            }
            for (int weight = 0; weight < Weights; weight++) { counts[weight] += item.Value[weight]; }
        }
        _counts = wider;
    }
}

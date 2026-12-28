namespace EventViewerX.Presentation;

/// <summary>Counts events over time in a fixed amount of memory by widening its steps as the period grows.</summary>
internal sealed class EventActivity {
    private const int MaximumSteps = 240;
    private Dictionary<long, long> _counts = new();
    private long _step = TimeSpan.TicksPerSecond;

    internal DateTime? First { get; private set; }
    internal DateTime? Last { get; private set; }

    internal void Add(DateTime time) {
        DateTime utc = time.Kind == DateTimeKind.Unspecified ? time : time.ToUniversalTime();
        if (First == null || utc < First) { First = utc; }
        if (Last == null || utc > Last) { Last = utc; }
        long key = utc.Ticks / _step;
        _counts.TryGetValue(key, out long count);
        _counts[key] = count + 1;
        while (_counts.Count > MaximumSteps) { Widen(); }
    }

    /// <summary>Counts for equal parts of the period, oldest first.</summary>
    internal double[] Parts(int parts) {
        if (First == null || Last == null) { return Array.Empty<double>(); }
        long start = First.Value.Ticks / _step;
        long length = Last.Value.Ticks / _step - start + 1;
        var values = new double[(int)Math.Min(parts, length)];
        foreach (KeyValuePair<long, long> item in _counts) {
            values[(int)((item.Key - start) * values.Length / length)] += item.Value;
        }
        return values;
    }

    private void Widen() {
        _step *= 2;
        var wider = new Dictionary<long, long>();
        foreach (KeyValuePair<long, long> item in _counts) {
            long key = item.Key / 2;
            wider.TryGetValue(key, out long count);
            wider[key] = count + item.Value;
        }
        _counts = wider;
    }
}

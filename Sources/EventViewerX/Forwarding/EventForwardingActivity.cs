using System.Diagnostics.Eventing.Reader;

namespace EventViewerX;

/// <summary>What arrived in the log of a collector, and how long that log keeps it.</summary>
internal sealed class EventForwardingActivity {
    // A busy collector gets millions of events in an hour. The newest ones say enough.
    private const int Limit = 50_000;
    private readonly double _hours = 1;
    private readonly bool _complete;
    private readonly Dictionary<string, (long InHour, DateTime Last)> _computers = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="newest">Computer and time of the events, the last to arrive first.</param>
    /// <param name="now">The current time.</param>
    /// <param name="limit">Number of events after which reading stopped.</param>
    internal EventForwardingActivity(IEnumerable<(string Computer, DateTime Time)> newest, DateTime now, int limit = Limit) {
        // A computer that was off sends old events later, so times are not in order and a single one says little.
        var tail = new Queue<DateTime>();
        int total = 0;
        foreach ((string computer, DateTime time) in newest) {
            total++;
            tail.Enqueue(time);
            if (tail.Count > limit / 100 + 1) { tail.Dequeue(); }
            _computers.TryGetValue(computer, out (long InHour, DateTime Last) known);
            _computers[computer] = (known.InHour + (time > now.AddHours(-1) ? 1 : 0), time > known.Last ? time : known.Last);
        }
        _complete = total < limit;
        if (!_complete) {
            DateTime reached = tail.OrderBy(static time => time).ElementAt(tail.Count / 2);
            _hours = Math.Min(1, Math.Max((now - reached).TotalHours, 1d / 3600));
        }
    }

    // Not filtered: a filter on this log can crash the event log service of Windows Server 2025.
    internal static EventForwardingActivity Read(string log, CancellationToken cancellationToken) => new(
        EventLogBatchEngine.Read(EventLogQueryFactory.ForChannels(new[] { log }, null, null, new EventLogQueryOptions { MaxEvents = Limit, ReadMode = EventReadMode.Metadata }), cancellationToken)
            .Select(static item => (item.ComputerName, item.TimeCreated)), DateTime.Now);

    /// <summary>Adds the numbers of a computer. One that is not among the newest events of a busy log stays without them.</summary>
    internal void AddTo(EventForwardingCheckResult result) {
        KeyValuePair<string, (long InHour, DateTime Last)> found = _computers.FirstOrDefault(item => EventLogTarget.IsSameHost(item.Key, result.Computer));
        if (found.Key != null) {
            result.EventsPerHour = (long)Math.Round(found.Value.InHour / _hours);
            result.LastEvent = found.Value.Last;
        } else if (_complete) {
            result.EventsPerHour = 0;
        }
    }

    internal static DateTime? FindOldest(string log, CancellationToken cancellationToken) => EventLogBatchEngine.Read(
        EventLogQueryFactory.ForChannels(new[] { log }, null, null, new EventLogQueryOptions { MaxEvents = 1, Oldest = true, ReadMode = EventReadMode.Metadata }), cancellationToken)
        .FirstOrDefault()?.TimeCreated;

    /// <summary>Says when the log loses events: when it is full and stops, or when it overwrites them within a day.</summary>
    internal static (bool Stops, string Problem, string Fix)? CheckLog(string log, EventLogMode? mode, long maximum, long size, bool? isFull, Func<DateTime?> findOldest, DateTime now) {
        if (isFull != true && (maximum <= 0 || size < maximum * 0.95)) { return null; }
        string larger = $"Set-EVXLog -LogName {EventForwardingCheck.Quote(new[] { log })} -MaximumSizeMB {Math.Max(maximum / 1048576 * 4, 1024)}";
        if (mode == EventLogMode.Retain) {
            return isFull == true
                ? (true, $"The {log} log is full and does not overwrite old events, so new ones are lost.", larger)
                : (false, $"The {log} log is almost full and does not overwrite old events, so new ones will be lost.", larger);
        }
        if (mode != EventLogMode.Circular) { return null; }
        DateTime? oldest = findOldest();
        if (oldest == null || now - oldest.Value >= TimeSpan.FromDays(1)) { return null; }
        double hours = (now - oldest.Value).TotalHours;
        string kept = hours >= 2 ? $"{hours:0} hours" : $"{Math.Max(hours * 60, 1):0} minutes";
        return (false, $"The {log} log is full and overwrites events after about {kept}.", larger);
    }
}

namespace EventViewerX.Reporting.Scheduling;

/// <summary>One log of one computer in a run.</summary>
internal sealed class ScheduledReportLog {
    internal ScheduledReportLog(string? machine, string name) {
        Machine = machine;
        Name = name;
        Computer = EventLogTarget.IsLocalMachine(machine) ? EventLogTarget.LocalMachineName : machine!.Trim().TrimEnd('.');
    }

    /// <summary>Name for queries. Null stands for this computer.</summary>
    internal string? Machine { get; }
    internal string Computer { get; }
    internal string Name { get; }

    /// <summary>
    /// Key of the positions. All names of this computer have the same one, and it isn't the full name, because that
    /// needs DNS. A position would be lost when DNS isn't ready after a restart.
    /// </summary>
    internal string Key => (EventLogTarget.IsLocalMachine(Machine) ? Environment.MachineName : Computer) + "|" + Name;
    internal LogPoint? Oldest { get; set; }
    internal LogPoint? Newest { get; set; }

    /// <summary>Why the log can't be read.</summary>
    internal string? Error { get; set; }
}

/// <summary>Where reading a log starts for one delivery.</summary>
internal sealed class ScheduledReportStart {
    /// <summary>Position after which events are new. Null reads every event of the log.</summary>
    internal long? After { get; set; }

    /// <summary>Time from which events are wanted, when the log has no position yet.</summary>
    internal DateTime? SinceUtc { get; set; }

    /// <summary>Whether events were lost since the saved position, because the log was cleared or overwrote them.</summary>
    internal bool HasGap { get; set; }

    /// <summary>Whether positions start over, because the log was cleared.</summary>
    internal bool StartsOver { get; set; }

    internal Guid Generation { get; set; }

    internal bool IsSameAs(ScheduledReportStart other) => After == other.After && SinceUtc == other.SinceUtc && HasGap == other.HasGap;
}

/// <summary>
/// Keeps a position per delivery, computer and log. The email and the folder have their own, so when only one of them
/// fails, it gets the missing events next time and the other one gets none twice.
/// </summary>
internal sealed class ScheduledReportPositions {
    private readonly string _path;
    private readonly ScheduledReportProgress _progress;
    private readonly EventCheckpointSnapshot _saved;

    internal ScheduledReportPositions(string path, ScheduledReportProgress progress) {
        _path = path;
        _progress = progress;
        _saved = EventCheckpointStore.Load(path);
    }

    /// <summary>Starts at a time, for a log that has no position.</summary>
    internal static ScheduledReportStart StartAt(ScheduledReportLog log, DateTime sinceUtc, Func<DateTime, LogPoint?> findSince) {
        var start = new ScheduledReportStart { SinceUtc = sinceUtc };
        if (log.Newest != null) {
            long after = findSince(sinceUtc) is { } first ? first.Position - 1 : log.Newest.Position;
            start.After = after < log.Oldest!.Position ? null : after;
        }
        return start;
    }

    /// <summary>Finds where a log continues, and whether events between the saved position and now are gone.</summary>
    internal ScheduledReportStart GetStart(string delivery, ScheduledReportLog log, DateTime firstPeriodUtc, Func<long, LogPoint?> find, Func<DateTime, LogPoint?> findSince) {
        string key = delivery + "|" + log.Key;
        if (!_saved.TryGetValue(key, out EventCheckpointValue? saved)) {
            return StartAt(log, _progress.WaitingSinceUtc.TryGetValue(key, out DateTime waiting) && waiting < firstPeriodUtc ? waiting : firstPeriodUtc, findSince);
        }
        var start = new ScheduledReportStart { Generation = saved!.GenerationId };
        if (saved.RecordId is not long position) {
            // The log was empty, so everything in it is new. The first event of a log has position 1.
            start.HasGap = log.Oldest is { Position: > 1 };
            return start;
        }
        if (log.Newest == null || log.Newest.Position < position) {
            start.HasGap = start.StartsOver = true;
        } else if (log.Oldest!.Position > position + 1) {
            start.HasGap = true;
        } else if (log.Oldest.Position == position + 1) {
            // The last event of the previous report is gone, but none after it. A bookmark needs an event that exists.
            start.After = null;
        } else {
            LogPoint? current = log.Newest.Position == position ? log.Newest : find(position);
            if (saved.BoundaryIdentity == null || current?.Identity == saved.BoundaryIdentity) {
                start.After = position;
            } else {
                start.HasGap = start.StartsOver = true;
            }
        }
        return start;
    }

    /// <summary>Remembers since when logs without a position are wanted, before anything can go wrong.</summary>
    internal void Wait(string delivery, IEnumerable<ScheduledReportLog> logs, DateTime firstPeriodUtc) {
        foreach (string key in logs.Select(log => delivery + "|" + log.Key)) {
            if (!_saved.TryGetValue(key, out _) && !_progress.WaitingSinceUtc.ContainsKey(key)) {
                _progress.WaitingSinceUtc[key] = firstPeriodUtc;
            }
        }
    }

    /// <summary>Moves the positions of the logs that were read to the newest event of this run.</summary>
    internal void Advance(string delivery, IEnumerable<KeyValuePair<ScheduledReportLog, ScheduledReportStart>> read) {
        var updates = new List<EventCheckpointUpdate>();
        foreach (KeyValuePair<ScheduledReportLog, ScheduledReportStart> item in read) {
            string key = delivery + "|" + item.Key.Key;
            LogPoint? newest = item.Key.Newest;
            // An empty log needs an entry too. Without one, the next run would look back only for one period.
            updates.Add(new EventCheckpointUpdate(key, newest?.Position, item.Value.Generation,
                startsNewGeneration: item.Value.StartsOver || newest == null, newest?.Identity));
            _progress.WaitingSinceUtc.Remove(key);
        }
        EventCheckpointStore.Update(_path, updates);
    }
}

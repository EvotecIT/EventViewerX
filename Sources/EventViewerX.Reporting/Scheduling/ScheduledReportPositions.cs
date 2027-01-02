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

    /// <summary>Whether the log was cleared while it was read, so that its newest event is no longer a position in it.</summary>
    internal bool WasCleared { get; set; }

    /// <summary>Whether the current report has events of the log.</summary>
    internal bool HasEvents { get; set; }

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

    /// <summary>Whether the log may have lost events since <see cref="SinceUtc"/>, because it doesn't go back that far.</summary>
    internal bool IsShort { get; set; }

    internal bool IsSameAs(ScheduledReportStart other) => After == other.After && SinceUtc == other.SinceUtc && HasGap == other.HasGap && IsShort == other.IsShort;
}

/// <summary>
/// Keeps a position per delivery, computer and log. The email and the folder have their own, so when only one of them
/// fails, it gets the missing events next time and the other one gets none twice. An address that the mail server refused
/// for now leaves the others in the same way, until it has caught up with them.
/// </summary>
internal sealed class ScheduledReportPositions {
    internal const string Folder = "Folder";
    internal const string Mail = "Mail";
    private const string MailTo = "Mail to ";
    private readonly ScheduledReportStore _store;
    private readonly string _name;
    private readonly Dictionary<string, ScheduledReportDeliveryProgress> _deliveries;
    private readonly ScheduledReportProgress _progress;

    internal ScheduledReportPositions(ScheduledReportStore store, string name) {
        _store = store;
        _name = name;
        _progress = store.ReadProgress(name);
        _deliveries = _progress.Deliveries;
    }

    /// <summary>Whether something isn't saved yet.</summary>
    internal bool IsChanged { get; private set; }

    /// <summary>Name of the delivery to one address that waits for an email that the others already have.</summary>
    internal static string ForAddress(string address) => MailTo + address;

    internal bool IsBehind(string address) => _deliveries.ContainsKey(ForAddress(address));
    internal DateTime GetCoveredUntil(string delivery) => _deliveries[delivery].CoveredUntilUtc;

    /// <summary>Remembers since when events are wanted, before looking for the computers can fail.</summary>
    internal void Begin(ScheduledReportDeliveries plan, DateTime firstPeriodUtc) {
        IReadOnlyList<string> addresses = plan.Mail?.To ?? Array.Empty<string>();
        var known = new HashSet<string>(addresses.Select(ForAddress), StringComparer.OrdinalIgnoreCase);
        foreach (string key in _deliveries.Keys.Where(key => key.StartsWith(MailTo, StringComparison.Ordinal) && !known.Contains(key)).ToArray()) {
            _deliveries.Remove(key);
            IsChanged = true;
        }
        if (addresses.Count > 0 && addresses.All(IsBehind)) {
            // The addresses that were ahead are no longer part of the report.
            string first = ForAddress(addresses[0]);
            _deliveries[Mail] = _deliveries[first];
            _deliveries.Remove(first);
            IsChanged = true;
        }
        foreach (string delivery in new[] { plan.Folder == null ? null : Folder, plan.Mail == null ? null : Mail }.OfType<string>()) {
            if (!_deliveries.ContainsKey(delivery)) {
                _deliveries[delivery] = new ScheduledReportDeliveryProgress { CoveredUntilUtc = firstPeriodUtc };
                IsChanged = true;
            } else if (_deliveries[delivery].Logs.Count == 0 && _deliveries[delivery].CoveredUntilUtc > firstPeriodUtc) {
                // Nothing was read since the report was registered. Its first report has at least one whole period.
                _deliveries[delivery].CoveredUntilUtc = firstPeriodUtc;
                IsChanged = true;
            }
        }
        if (IsChanged) { Save(); }
    }

    /// <summary>Remembers when a delivery was registered. Deliveries that exist already stay as they are.</summary>
    internal void Remember(ScheduledReportDeliveries plan, DateTime registeredUtc) {
        foreach (string delivery in new[] { plan.Folder == null ? null : Folder, plan.Mail == null ? null : Mail }.OfType<string>().Where(item => !_deliveries.ContainsKey(item))) {
            _deliveries[delivery] = new ScheduledReportDeliveryProgress { CoveredUntilUtc = registeredUtc };
            IsChanged = true;
        }
        if (IsChanged) { Save(); }
    }

    /// <summary>Remembers since when logs without a position are wanted, before reading them can fail.</summary>
    internal void Wait(IReadOnlyList<ScheduledReportLog> logs, DateTime firstPeriodUtc) {
        foreach (ScheduledReportDeliveryProgress delivery in _deliveries.Values) {
            foreach (ScheduledReportLog log in logs.Where(log => !delivery.Logs.ContainsKey(log.Key))) {
                delivery.Logs[log.Key] = new ScheduledReportLogProgress { WaitingSinceUtc = delivery.CoveredUntilUtc < firstPeriodUtc ? delivery.CoveredUntilUtc : firstPeriodUtc };
                IsChanged = true;
            }
        }
        if (IsChanged) { Save(); }
    }

    /// <summary>Starts at a time, for a log that has no position.</summary>
    internal static ScheduledReportStart StartAt(ScheduledReportLog log, DateTime sinceUtc, Func<DateTime, LogPoint?> findSince) {
        var start = new ScheduledReportStart {
            SinceUtc = sinceUtc,
            IsShort = EventLogReach.MayLackEventsSince(log.Oldest?.Position, log.Oldest?.TimeUtc, sinceUtc)
        };
        if (log.Newest != null) {
            long after = findSince(sinceUtc) is { } first ? first.Position - 1 : log.Newest.Position;
            start.After = after < log.Oldest!.Position ? null : after;
        }
        return start;
    }

    /// <summary>Finds where a log continues, and whether events between the saved position and now are gone.</summary>
    internal ScheduledReportStart GetStart(string delivery, ScheduledReportLog log, Func<long, LogPoint?> find, Func<DateTime, LogPoint?> findSince) {
        ScheduledReportLogProgress saved = _deliveries[delivery].Logs[log.Key];
        if (saved.WaitingSinceUtc is { } waiting) { return StartAt(log, waiting, findSince); }
        var start = new ScheduledReportStart();
        if (saved.Position is not long position) {
            // The log was empty, so everything in it is new.
            start.HasGap = EventLogReach.LacksEventsAfter(null, log.Oldest?.Position);
        } else if (log.Newest == null || log.Newest.Position < position || EventLogReach.LacksEventsAfter(position, log.Oldest!.Position)) {
            start.HasGap = true;
        } else if (log.Oldest.Position <= position) {
            LogPoint? current = log.Newest.Position == position ? log.Newest : find(position);
            if (current?.Identity == saved.Identity) { start.After = position; } else { start.HasGap = true; }
        }
        // Otherwise the last event of the previous report is gone, but none after it. A bookmark needs an event that exists.
        return start;
    }

    /// <summary>Lets an address that was refused for now keep its position when the others go on.</summary>
    internal void KeepBehind(string address) => _deliveries[ForAddress(address)] = _deliveries[Mail].Copy();

    /// <summary>Moves the positions of the logs that were read to the newest event of this run.</summary>
    internal void Advance(string delivery, IReadOnlyCollection<ScheduledReportLog> read, DateTime untilUtc) {
        ScheduledReportDeliveryProgress progress = _deliveries[delivery];
        foreach (ScheduledReportLog log in read) {
            // Without a position, the next run reads the whole log. Only a log that has no entry starts with a time.
            progress.Logs[log.Key] = log.WasCleared ? new() : new() { Position = log.Newest?.Position, Identity = log.Newest?.Identity };
        }
        if (read.Count > 0) { progress.CoveredUntilUtc = untilUtc; }
        foreach (string key in _deliveries.Keys.Where(key => key.StartsWith(MailTo, StringComparison.Ordinal) && _deliveries[key].HasSamePositions(_deliveries[Mail])).ToArray()) {
            _deliveries.Remove(key);
        }
        IsChanged = true;
    }

    internal void Save() {
        try {
            _store.WriteProgress(_name, _progress);
            IsChanged = false;
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or TimeoutException) {
            throw new ScheduledReportException($"How far the report has read the logs couldn't be saved in '{_store.GetProgressPath(_name)}'. Check that no other program has the file open. {exception.Message}", exception);
        }
    }
}

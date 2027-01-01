namespace EventViewerX.Reporting.Scheduling;

/// <summary>Event logs and the domain, as far as a scheduled report needs them.</summary>
internal interface IScheduledReportLogs {
    /// <summary>Finds the domain controllers of the domain. Problems name what could not be looked up.</summary>
    IReadOnlyList<string> FindDomainControllers(ICollection<string> problems, CancellationToken cancellationToken);

    /// <summary>Returns the oldest and the newest event of a log, or null for both when it is empty.</summary>
    (LogPoint? Oldest, LogPoint? Newest) ReadRange(string? machine, string log, CancellationToken cancellationToken);

    /// <summary>Returns the event at a position, or null when there is none.</summary>
    LogPoint? Find(string? machine, string log, long position, CancellationToken cancellationToken);

    /// <summary>Returns the first event from a time on, or null when every event is older.</summary>
    LogPoint? FindSince(string? machine, string log, DateTime sinceUtc, CancellationToken cancellationToken);

    /// <summary>Creates one report from several queries, together with the logs that are already known to be unreadable.</summary>
    Task<EventReport> QueryAsync(IReadOnlyList<EventReportRequest> requests, string title, IReadOnlyList<EventReportCoverage> unread, string? diagnostic, CancellationToken cancellationToken);
}

/// <summary>An event of a log: its position and what tells it apart from another event that has the same position later.</summary>
internal sealed class LogPoint {
    internal LogPoint(long position, string identity, DateTime? timeUtc = null) {
        Position = position;
        Identity = identity;
        TimeUtc = timeUtc;
    }

    internal long Position { get; }
    internal string Identity { get; }
    internal DateTime? TimeUtc { get; }
}

/// <summary>Reads the logs of Windows.</summary>
internal sealed class ScheduledReportLogs : IScheduledReportLogs {
    private const int TimeoutMilliseconds = 30_000;

    public IReadOnlyList<string> FindDomainControllers(ICollection<string> problems, CancellationToken cancellationToken) {
        EventTargetDiscoveryResult found = EventTargetResolver.Resolve(new EventTargetDiscoveryRequest { Scope = EventTargetDiscoveryScope.CurrentDomain }, cancellationToken);
        foreach (EventTargetDiscoveryFailure failure in found.Failures.Concat(found.Domains.SelectMany(static domain => domain.Failures))) {
            problems.Add($"Looking up the domain controllers failed for {failure.Scope}: {failure.Message}");
        }
        return found.Targets.Select(static target => target.ComputerName).ToArray();
    }

    public (LogPoint? Oldest, LogPoint? Newest) ReadRange(string? machine, string log, CancellationToken cancellationToken) {
        // The newest event comes first. An event that is overwritten in between then can't make the range end before it starts.
        LogPoint? newest = ReadOne(machine, log, query => query.Oldest = false, cancellationToken);
        LogPoint? oldest = newest == null ? null : ReadOne(machine, log, query => query.Oldest = true, cancellationToken);
        // A log that was cleared in between is empty now.
        return oldest == null ? (null, null) : (oldest, newest);
    }

    public LogPoint? Find(string? machine, string log, long position, CancellationToken cancellationToken) {
        LogPoint? found = ReadOne(machine, log, query => {
            query.Oldest = true;
            if (ForwardedEventsQuerySafety.IsForwardedLog(log)) {
                query.BookmarkXml = Native.EventBookmarkXml.Create(log, position);
                query.BookmarkOffset = 0;
                query.StrictBookmark = false;
            } else {
                query.XPath = EventFilterCompiler.BuildXPath(new EventFilter { RecordIds = new[] { position } });
            }
        }, cancellationToken);
        return found?.Position == position ? found : null;
    }

    public LogPoint? FindSince(string? machine, string log, DateTime sinceUtc, CancellationToken cancellationToken) => ReadOne(machine, log, query => {
        query.Oldest = true;
        if (ForwardedEventsQuerySafety.IsForwardedLog(log)) {
            // Windows must not filter this log, so the events are compared here.
            ForwardedEventsQuerySafety.Apply(query, sinceUtc, null);
        } else {
            query.XPath = EventFilterCompiler.BuildXPath(new EventFilter { StartTime = sinceUtc });
        }
    }, cancellationToken);

    public Task<EventReport> QueryAsync(IReadOnlyList<EventReportRequest> requests, string title, IReadOnlyList<EventReportCoverage> unread, string? diagnostic, CancellationToken cancellationToken) =>
        EventReportEngine.QueryAsync(requests, title, unread, diagnostic, cancellationToken);

    private static LogPoint? ReadOne(string? machine, string log, Action<EventLogChannelQuery> configure, CancellationToken cancellationToken) {
        var query = new EventLogChannelQuery(log) {
            MachineName = machine,
            MaxEvents = 1,
            ReadMode = EventReadMode.Metadata,
            IncludeBookmark = true,
            RemoteConnectionTimeoutMilliseconds = TimeoutMilliseconds,
            RemoteReadTimeoutMilliseconds = TimeoutMilliseconds
        };
        configure(query);
        EventObject? found = EventLogEngine.ReadChannel(query, cancellationToken).FirstOrDefault();
        return found != null && EventCheckpointBoundaryIdentity.GetPosition(found) is long position
            ? new LogPoint(position, EventCheckpointBoundaryIdentity.CreateForPosition(found), found.TimeCreated.ToUniversalTime())
            : null;
    }
}

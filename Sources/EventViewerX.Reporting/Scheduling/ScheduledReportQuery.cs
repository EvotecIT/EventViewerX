namespace EventViewerX.Reporting.Scheduling;

/// <summary>Finds the logs that a scheduled report reads and creates the report from them.</summary>
internal sealed class ScheduledReportQuery {
    private const int MaximumParallelComputers = 8;
    private const string CollectorLog = "ForwardedEvents";
    private const int ConnectionTimeoutMilliseconds = 30_000;

    // Windows is silent while it searches a large log for the few events that fit, so this is long. Without a limit,
    // one computer that stops answering would keep the report of all others.
    private const int ReadTimeoutMilliseconds = 10 * 60_000;
    private readonly ScheduledReportPlan _plan;
    private readonly IScheduledReportLogs _logs;
    private readonly IReadOnlyList<EventType> _types;

    internal ScheduledReportQuery(ScheduledReportPlan plan, IScheduledReportLogs logs) {
        _plan = plan;
        _logs = logs;
        _types = EventTypeCatalog.Expand(plan.Sections.SelectMany(static section => section.GetTypes()).Distinct());
    }

    private bool IsCollector => _plan.Source.Kind == ScheduledReportSourceKind.Collectors;

    /// <summary>Finds the logs and reads which events they hold. A log that can't be read has an error instead.</summary>
    internal IReadOnlyList<ScheduledReportLog> FindLogs(ICollection<string> notes, CancellationToken cancellationToken) {
        string[] names = IsCollector ? new[] { CollectorLog }
            : EventTypeCatalog.GetSources(_types).Select(static source => source.LogName).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        ScheduledReportLog[][] computers = FindComputers(notes, cancellationToken)
            .Select(computer => names.Select(name => new ScheduledReportLog(computer, name)).ToArray())
            .GroupBy(static logs => logs[0].Computer, StringComparer.OrdinalIgnoreCase).Select(static group => group.First()).ToArray();
        Parallel.ForEach(computers, new ParallelOptions { MaxDegreeOfParallelism = MaximumParallelComputers, CancellationToken = cancellationToken }, logs => {
            string? unreachable = null;
            foreach (ScheduledReportLog log in logs) {
                if (unreachable != null) {
                    log.Error = unreachable;
                    continue;
                }
                try {
                    (log.Oldest, log.Newest) = _logs.ReadRange(log.Machine, log.Name, cancellationToken);
                } catch (Exception exception) when (exception is not OperationCanceledException) {
                    log.Error = Explain(log, exception, out bool concernsComputer);
                    // The other logs would only wait for the same timeout.
                    if (concernsComputer) { unreachable = log.Error; }
                }
            }
        });
        return computers.SelectMany(static logs => logs).ToArray();
    }

    /// <summary>Finds an event. A log that stops answering counts as not read.</summary>
    internal T? Ask<T>(ScheduledReportLog log, Func<IScheduledReportLogs, T?> question) where T : class {
        try {
            return question(_logs);
        } catch (Exception exception) when (exception is not OperationCanceledException) {
            log.Error = Explain(log, exception, out _);
            return null;
        }
    }

    /// <summary>Creates the report from the events after the starts, up to the newest event that was seen before. Logs that overwrote events meanwhile are added to the late gaps.</summary>
    internal async Task<EventReport> RunAsync(
        IReadOnlyList<ScheduledReportLog> logs, IReadOnlyDictionary<ScheduledReportLog, ScheduledReportStart> starts, IReadOnlyList<string> gaps, List<string> lateGaps, CancellationToken cancellationToken) {
        Dictionary<string, ScheduledReportLog> byKey = logs.ToDictionary(static log => log.Key, StringComparer.OrdinalIgnoreCase);
        ScheduledReportLog? Find(string? machine, string name) =>
            byKey.TryGetValue(new ScheduledReportLog(machine, name).Key, out ScheduledReportLog? log) ? log : null;
        long? After(string? machine, string name) => Find(machine, name) is { } log && starts.TryGetValue(log, out ScheduledReportStart? start) ? start.After : null;

        // An event that arrives while the logs are read belongs to the next report. Its position isn't part of this one.
        // The first report has a start time, because older events can arrive at a collector late. Later reports have them all.
        bool IsInRange(EventObject item) {
            if (Find(item.QueriedMachine, IsCollector ? CollectorLog : item.ContainerLog) is not { } log) { return true; }
            bool isInRange = (EventCheckpointBoundaryIdentity.GetPosition(item) is not long position || log.Newest != null && position <= log.Newest.Position) &&
                (!starts.TryGetValue(log, out ScheduledReportStart? start) || start.SinceUtc is not { } since || item.TimeCreated.ToUniversalTime() >= since);
            if (isInRange) { log.HasEvents = true; }
            return isInRange;
        }
        foreach (ScheduledReportLog log in logs) { log.HasEvents = false; }

        EventReportRequest[] requests = logs.Where(static log => log.Error == null)
            .GroupBy(static log => log.Computer, StringComparer.OrdinalIgnoreCase)
            // Computers that miss a log are asked only for the event types of the other logs.
            .GroupBy(static computer => string.Join("|", computer.Select(static log => log.Name)), StringComparer.OrdinalIgnoreCase)
            .Select(group => new EventReportRequest {
                Types = IsCollector ? _types : GetTypes(group.First().Select(static log => log.Name)),
                Predicate = CreatePredicate(),
                MachineNames = IsCollector ? null : group.Select(static computer => computer.First().Machine).ToArray(),
                Collectors = IsCollector ? group.Select(static computer => computer.First().Machine).ToArray() : null,
                CollectorLogName = CollectorLog,
                SourcePredicate = IsInRange,
                Oldest = IsCollector,
                MinimumRecordIdExclusiveResolver = IsCollector ? null : After,
                BookmarkXmlResolver = !IsCollector ? null
                    : (machine, name) => After(machine, name) is long after ? Native.EventBookmarkXml.Create(CollectorLog, after) : null,
                // A quiet collector has no event after the bookmark, and that is no failure.
                StrictBookmark = false,
                RemoteConnectionTimeoutMilliseconds = ConnectionTimeoutMilliseconds,
                RemoteReadTimeoutMilliseconds = ReadTimeoutMilliseconds
            }).ToArray();
        EventReportCoverage[] unread = logs.Where(static log => log.Error != null)
            .Select(static log => new EventReportCoverage { MachineName = log.Computer, LogName = log.Name, Status = "Failed", Detail = log.Error! }).ToArray();
        EventReport report = await _logs.QueryAsync(requests, _plan.DisplayTitle, unread, gaps.Count == 0 ? null : string.Join(" ", gaps), cancellationToken).ConfigureAwait(false);
        // A log can also fail after its range was read.
        foreach (EventReportCoverage source in report.Coverage.Where(static source => !source.Succeeded)) {
            if (Find(source.MachineName, IsCollector ? CollectorLog : source.LogName) is { Error: null } log) {
                log.Error = AddAdvice(log, source.Detail, source.Status == nameof(EventLogRemoteQueryFailureKind.AccessDenied)) +
                    (log.HasEvents ? " Some of its events are in this report. The next one has them again, together with the rest." : string.Empty);
            }
        }
        lateGaps.AddRange(FindLateGaps(starts, cancellationToken));
        return lateGaps.Count == 0 ? report : report.WithDiagnostic(string.Join(" ", gaps.Concat(lateGaps)));
    }

    /// <summary>
    /// Finds logs that overwrote wanted events or were cleared after their range was read. The events can have been read
    /// just before that, so this only says that some may be missing.
    /// </summary>
    private IReadOnlyList<string> FindLateGaps(IReadOnlyDictionary<ScheduledReportLog, ScheduledReportStart> starts, CancellationToken cancellationToken) {
        // Where events are already known to be missing, there is a note. That includes a log that doesn't go back far enough.
        KeyValuePair<ScheduledReportLog, ScheduledReportStart>[] wanted = starts.Where(static item => item.Key is { Error: null, Newest: not null } &&
            !item.Value.HasGap && !(item.Value is { SinceUtc: not null, After: null } && item.Key.Oldest!.Position > 1) && item.Value.After != item.Key.Newest.Position).ToArray();
        var gaps = new string?[wanted.Length];
        Parallel.For(0, wanted.Length, new ParallelOptions { MaxDegreeOfParallelism = MaximumParallelComputers, CancellationToken = cancellationToken }, index => {
            ScheduledReportLog log = wanted[index].Key;
            long first = wanted[index].Value.After + 1 ?? log.Oldest!.Position;
            LogPoint? oldest, last;
            try {
                (oldest, last) = _logs.ReadRange(log.Machine, log.Name, cancellationToken);
                if (last?.Position > log.Newest!.Position) { last = _logs.Find(log.Machine, log.Name, log.Newest.Position, cancellationToken); }
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                // The events are in the report, so the log counts as read. Otherwise the next report would repeat them.
                gaps[index] = $"The log {log.Name} on {log.Computer} was read, but it couldn't be checked afterwards, so some events may be missing. {exception.Message}";
                return;
            }
            log.WasCleared = last?.Identity != log.Newest!.Identity && !(oldest?.Position > log.Newest.Position);
            if (log.WasCleared) {
                gaps[index] = $"The log {log.Name} on {log.Computer} was cleared while this report was created, so some events may be missing. The next report has all events of the log since then, and can repeat some.";
            } else if (oldest!.Position > first) {
                gaps[index] = $"The log {log.Name} on {log.Computer} overwrote events while this report was created, so some events may be missing. Make the log larger, or create the report more often.";
            }
        });
        return gaps.Where(static gap => gap != null).Select(static gap => gap!).ToArray();
    }

    private IReadOnlyList<string?> FindComputers(ICollection<string> notes, CancellationToken cancellationToken) {
        switch (_plan.Source.Kind) {
            case ScheduledReportSourceKind.LocalComputer:
                return new string?[] { null };
            case ScheduledReportSourceKind.DomainControllers:
                IReadOnlyList<string> found;
                try {
                    found = _logs.FindDomainControllers(notes, cancellationToken);
                } catch (Exception exception) when (exception is not (OperationCanceledException or ScheduledReportException)) {
                    throw new ScheduledReportException($"The domain controllers can't be looked up. {exception.Message} Check that this computer is a member of a domain, or name the computers with -MachineName.", exception);
                }
                return found.Count > 0 ? found : throw new ScheduledReportException(
                    $"No domain controllers were found. {string.Join(" ", notes)} Check that this computer is a member of a domain, or name the computers with -MachineName.");
            default:
                return _plan.Source.Computers;
        }
    }

    private IReadOnlyList<EventType> GetTypes(IEnumerable<string> logs) {
        var names = new HashSet<string>(logs, StringComparer.OrdinalIgnoreCase);
        return _types.Where(type => EventTypeCatalog.GetSources(new[] { type }).Any(source => names.Contains(source.LogName))).ToArray();
    }

    // All sections are read at once, so a filter of one section must not remove events of another.
    private EventPredicate? CreatePredicate() {
        var filters = _plan.Sections.Select(static section => (Types: section.GetTypes(), Filter: section.Preset is { } preset ? EventMonitoringPresetCatalog.Get(preset).Predicate : null)).ToArray();
        if (filters.All(static section => section.Filter == null)) { return null; }
        if (filters.Length == 1) { return filters[0].Filter; }
        return EventPredicate.AnyOf(filters.Select(static section => {
            EventPredicate types = EventPredicate.Compare("TypeName", EventPredicateOperator.In, EventTypeCatalog.Expand(section.Types).Select(static type => type.ToString()).ToArray());
            return section.Filter == null ? types : EventPredicate.AllOf(types, section.Filter);
        }).ToArray());
    }

    private static string Explain(ScheduledReportLog log, Exception exception, out bool concernsComputer) {
        EventLogRemoteQueryFailureClassifier.TryClassify(log.Machine, exception, out EventLogRemoteQueryFailureKind kind);
        concernsComputer = kind is EventLogRemoteQueryFailureKind.HostUnavailable or EventLogRemoteQueryFailureKind.Timeout;
        return AddAdvice(log, exception.Message, kind == EventLogRemoteQueryFailureKind.AccessDenied || IsAccessDenied(exception));
    }

    private static bool IsAccessDenied(Exception? exception) => exception != null &&
        (exception is UnauthorizedAccessException or System.ComponentModel.Win32Exception { NativeErrorCode: 5 } || IsAccessDenied(exception.InnerException));

    private static string AddAdvice(ScheduledReportLog log, string message, bool accessDenied) => !accessDenied ? message
        : $"Access was denied. Add the account that creates the report to the group Event Log Readers on {log.Computer}. For domain controllers, the group is in the domain. " +
          "Local System uses the account of this computer.";
}

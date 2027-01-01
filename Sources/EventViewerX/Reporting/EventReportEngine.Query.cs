using System.Collections.Concurrent;

namespace EventViewerX.Reporting;

public static partial class EventReportEngine {
    /// <summary>
    /// Delivers normalized rows in source query order without retaining the result set.
    /// Each callback is awaited before delivering another row. The section supplies the row's field contract;
    /// its Rows collection is empty and does not accumulate streamed rows. Generic section columns describe
    /// common metadata; dynamic provider fields are available in row.Values rather than an expanded table schema.
    /// Source cursors and reader buffers remain owned by the query engine. Reader implementations can buffer
    /// input; the evtx_dump reader requires Oldest = true for incremental delivery without reverse buffering.
    /// Completion evidence is returned only after successful
    /// exhaustion or a declared limit; cancellation and callback failures propagate without a success summary.
    /// </summary>
    public static Task<EventReportSummary> StreamRowsAsync(
        EventReportRequest request,
        Func<EventReportRow, EventReportSection, CancellationToken, Task> onRow,
        CancellationToken cancellationToken = default) {

        if (onRow == null) {
            throw new ArgumentNullException(nameof(onRow));
        }
        var sections = new Dictionary<string, EventReportSection>(StringComparer.Ordinal);
        return RunQueryAsync(request, (projection, token) => {
            EventReportSectionDefinition definition = projection.Section;
            if (!sections.TryGetValue(definition.Key, out EventReportSection? section)) {
                section = new EventReportSection(definition.Name, definition.DisplayName, definition.Description,
                    definition.Kind, definition.Columns, Array.Empty<EventReportRow>());
                sections.Add(definition.Key, section);
            }
            return onRow(projection.Row, section, token);
        }, cancellationToken);
    }

    private static async Task<EventReportSummary> RunQueryAsync(
        EventReportRequest request,
        Func<EventReportProjection, CancellationToken, Task> onProjection,
        CancellationToken cancellationToken) {
        if (request == null) {
            throw new ArgumentNullException(nameof(request));
        }
        request.Validate();
        request = request.WithDistinctPaths();
        cancellationToken.ThrowIfCancellationRequested();
        long emitted = 0;
        List<EventReportCoverage> coverage;
        long scanned = 0;
        bool scanLimitReached = false;
        bool resultLimitReached = false;
        var savedEventDiagnostics = new SavedEventCompletenessDiagnostics();
        var fileDiagnostics = new ConcurrentDictionary<string, SavedEventCompletenessDiagnostics>(FileSystemPathIdentity.Comparer);
        Action<SavedEventReadDiagnostic> savedEventDiagnosticHandler = diagnostic => {
            if (diagnostic.AffectsCompleteness) {
                savedEventDiagnostics.Add(diagnostic);
                fileDiagnostics.GetOrAdd(diagnostic.Path ?? string.Empty, static _ => new()).Add(diagnostic);
            }
            request.SavedEventDiagnosticHandler?.Invoke(diagnostic);
        };

        // One damaged file must not cost the others. The coverage of the result says which one is missing.
        var fileFailures = new List<EventLogQueryFailure>();
        Action<EventLogQueryFailure>? fileFailureHandler = request.Paths is { Count: > 1 } ? fileFailures.Add : null;

        if (request.Types != null && request.Types.Count > 0) {
            var info = new EventTypeQueryExecutionInfo();
            EventTypeQuery query = CreateTypedQuery(request, savedEventDiagnosticHandler, fileFailureHandler);
            await foreach (EventTypeRecord record in EventTypeEngine.ReadAsync(query, info, cancellationToken)) {
                cancellationToken.ThrowIfCancellationRequested();
                await onProjection(EventReportProjectionFactory.Create(record), cancellationToken).ConfigureAwait(false);
                emitted++;
            }
            scanned = info.EventsScanned;
            scanLimitReached = info.ScanLimitReached;
            resultLimitReached = info.ResultLimitReached;
            coverage = BuildTypedCoverage(request, info, fileFailures);
        } else if (request.Definition != null) {
            var info = new EventDefinitionQueryExecutionInfo();
            var query = new EventDefinitionQuery(request.Definition) {
                Paths = request.Paths,
                SavedEventReader = request.SavedEventReader,
                SavedEventDiagnosticHandler = savedEventDiagnosticHandler,
                FileFailureHandler = fileFailureHandler,
                MachineNames = request.Collectors != null && request.Collectors.Count > 0 ? request.Collectors : request.MachineNames,
                CollectorLogName = request.Collectors != null && request.Collectors.Count > 0 ? request.CollectorLogName : null,
                StartTime = request.StartTime,
                EndTime = request.EndTime,
                TimePeriod = request.TimePeriod,
                RecordIds = request.RecordIds,
                MaxEvents = request.MaxEvents,
                MaxCandidates = request.MaxCandidates,
                MaxConcurrency = request.MaxConcurrency,
                Oldest = request.Oldest,
                ReadMode = request.ReadMode,
                RemoteMessageText = request.RemoteMessageText,
                MessageCulture = request.MessageCulture,
                MessageFile = request.MessageFile,
                FallbackMessageCulture = request.FallbackMessageCulture,
                Credential = request.Credential,
                Authentication = request.Authentication,
                ContinueOnRemoteFailure = request.ContinueOnRemoteFailure,
                Predicate = request.Predicate?.Clone(),
                MinimumRecordIdExclusiveResolver =
                    request.MinimumRecordIdExclusiveResolver,
                BookmarkXmlResolver = request.BookmarkXmlResolver,
                StrictBookmark = request.StrictBookmark
            };
            await foreach (CustomEventRecord record in EventDefinitionEngine.ReadAsync(query, info, cancellationToken)) {
                cancellationToken.ThrowIfCancellationRequested();
                await onProjection(EventReportProjectionFactory.Create(record), cancellationToken).ConfigureAwait(false);
                emitted++;
            }
            scanned = info.EventsScanned;
            scanLimitReached = info.ScanLimitReached;
            resultLimitReached = info.ResultLimitReached;
            coverage = BuildCustomCoverage(request, info, fileFailures);
        } else {
            (scanned, coverage, resultLimitReached) = await QueryGenericAsync(
                request,
                savedEventDiagnosticHandler,
                fileFailures,
                fileFailureHandler,
                async (projection, token) => {
                    await onProjection(projection, token).ConfigureAwait(false);
                    emitted++;
                },
                cancellationToken).ConfigureAwait(false);
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (fileFailures.Count > 0 && emitted == 0 && coverage.TrueForAll(static source => !source.Succeeded)) {
            throw fileFailures[0].Exception;
        }
        string? savedEventDiagnostic = savedEventDiagnostics.Describe();
        ApplySavedEventCoverage(coverage, fileDiagnostics);
        return new EventReportSummary(emitted, scanned,
            scanLimitReached || resultLimitReached || savedEventDiagnostic != null,
            CreateCompletenessDiagnostic(request.MaxEvents, scanLimitReached, resultLimitReached, savedEventDiagnostic),
            coverage);
    }

    private static EventTypeQuery CreateTypedQuery(
        EventReportRequest request,
        Action<SavedEventReadDiagnostic> savedEventDiagnosticHandler,
        Action<EventLogQueryFailure>? fileFailureHandler) {

        bool collectors = request.Collectors != null && request.Collectors.Count > 0;
        var query = new EventTypeQuery(request.Types!) {
            Paths = request.Paths,
            SavedEventReader = request.SavedEventReader,
            SavedEventDiagnosticHandler = savedEventDiagnosticHandler,
            FileFailureHandler = fileFailureHandler,
            MachineNames = collectors ? request.Collectors : request.MachineNames,
            CollectorLogName = collectors ? request.CollectorLogName : null,
            StartTime = request.StartTime,
            EndTime = request.EndTime,
            TimePeriod = request.TimePeriod,
            SourceRecordIds = request.RecordIds,
            MaxEvents = request.MaxEvents,
            MaxCandidates = request.MaxCandidates,
            MaxConcurrency = request.MaxConcurrency,
            Oldest = request.Oldest,
            ReadMode = request.ReadMode,
            RemoteMessageText = request.RemoteMessageText,
            MessageCulture = request.MessageCulture,
            MessageFile = request.MessageFile,
            FallbackMessageCulture = request.FallbackMessageCulture,
            Credential = request.Credential,
            Authentication = request.Authentication,
            ContinueOnRemoteFailure = request.ContinueOnRemoteFailure,
            Enrichment = request.ResolveDns ? new EventEnrichmentOptions { ResolveDns = true } : null,
            Predicate = request.Predicate?.Clone(),
            ResultPredicate = request.SourcePredicate is { } accepts ? record => accepts(record.SourceEvent) : null,
            IncludeBookmark = collectors && request.SourcePredicate != null,
            MinimumRecordIdExclusiveResolver =
                request.MinimumRecordIdExclusiveResolver,
            BookmarkXmlResolver = request.BookmarkXmlResolver,
            StrictBookmark = request.StrictBookmark,
            RemoteReadTimeoutMilliseconds = request.RemoteReadTimeoutMilliseconds
        };
        if (request.RemoteConnectionTimeoutMilliseconds is { } timeout) { query.RemoteConnectionTimeoutMilliseconds = timeout; }
        return query;
    }

    private static async Task<(long Scanned, List<EventReportCoverage> Coverage, bool ResultLimitReached)> QueryGenericAsync(
        EventReportRequest request,
        Action<SavedEventReadDiagnostic> savedEventDiagnosticHandler,
        IReadOnlyList<EventLogQueryFailure> fileFailures,
        Action<EventLogQueryFailure>? fileFailureHandler,
        Func<EventReportProjection, CancellationToken, Task> onProjection,
        CancellationToken cancellationToken) {
        (DateTime? startTime, DateTime? endTime) = EventTimeRange.Resolve(request.StartTime, request.EndTime, request.TimePeriod);
        EventFilter filter = new() {
            EventIds = request.EventIds?.ToArray(),
            RecordIds = request.RecordIds?.ToArray(),
            ProviderNames = request.ProviderNames?.ToArray(),
            Levels = request.Levels?.ToArray(),
            StartTime = startTime,
            EndTime = endTime
        };
        if (request.Paths != null && request.Paths.Count > 0) {
            EventLogFileQuery[] files = request.Paths.SelectMany(path => {
                string fullPath = Path.GetFullPath(path);
                EventFilter pathFilter = filter.WithMinimumRecordIdExclusive(
                    request.MinimumRecordIdExclusiveResolver?.Invoke(
                        fullPath,
                        fullPath));
                // One Windows filter holds 22 conditions, so a large one becomes several.
                return EventFilterPartitioner.Partition(pathFilter).Select(part => new EventLogFileQuery(fullPath) {
                    XPath = EventFilterCompiler.BuildXPath(part),
                    SavedEventReader = request.SavedEventReader,
                    SavedEventDiagnosticHandler = savedEventDiagnosticHandler,
                    Oldest = request.Oldest,
                    ReadMode = request.ReadMode,
                    MessageCulture = request.MessageCulture,
                    MessageFile = request.MessageFile,
                    FallbackMessageCulture = request.FallbackMessageCulture,
                    BookmarkXml = request.BookmarkXmlResolver?.Invoke(
                        fullPath,
                        fullPath),
                    StrictBookmark = request.StrictBookmark
                });
            }).ToArray();
            EventLogBatchQuery fileBatch = EventLogBatchQuery.ForFiles(files);
            if (files.Length > request.Paths.Count) {
                // Merging keeps an event that two filters select from being returned twice.
                fileBatch = EventLogBatchConsolidator.Consolidate(fileBatch);
            }
            fileBatch.MaxEvents = EventLogEngine.GetProbeLimit(request.MaxEvents);
            fileBatch.MaxConcurrency = request.MaxConcurrency;
            fileBatch.ContinueOnError = fileFailureHandler != null;
            fileBatch.FailureHandler = fileFailureHandler;
            long fileScanned = 0;
            await foreach (EventObject record in EventLogEngine.ReadBatchAsync(fileBatch, cancellationToken)) {
                cancellationToken.ThrowIfCancellationRequested();
                fileScanned++;
                if (request.MaxEvents == 0 || fileScanned <= request.MaxEvents) {
                    await onProjection(EventReportProjectionFactory.Create(record), cancellationToken).ConfigureAwait(false);
                }
            }
            List<EventReportCoverage> fileCoverage = BuildFileCoverage(request.Paths, fileFailures);
            bool fileResultLimitReached = request.MaxEvents > 0 && fileScanned > request.MaxEvents;
            return (fileScanned, fileCoverage, fileResultLimitReached);
        }
        string?[] targets = EventDefinitionEngine.NormalizeTargets(request.MachineNames);
        var failures = new List<EventLogQueryFailure>();
        var sources = new List<(string? Target, string LogName)>();
        var batches = new List<EventLogBatchQuery>();
        foreach (string? target in targets) {
            string[] logs;
            EventFilter targetFilter = filter.Clone();
            try {
                (logs, targetFilter.ProviderNames) = EventLogCatalog.ResolveNames(
                    request.LogNames ?? new[] { request.LogName! }, request.ProviderNames, target,
                    request.Credential, request.Authentication, cancellationToken);
            } catch (Exception exception) when (request.ContinueOnRemoteFailure &&
                (EventLogRemoteQueryFailureClassifier.TryClassify(target, exception, out _) ||
                 // A pattern can match on one computer and not on another.
                 targets.Length > 1 && exception is ArgumentException)) {
                string requested = string.Join(", ", request.LogNames ?? new[] { request.LogName! });
                failures.Add(new EventLogQueryFailure(requested, target, exception));
                sources.Add((target, requested));
                continue;
            }
            sources.AddRange(logs.Select(log => (target, log)));
            // Every log can have its own position. Without one, Windows reads all logs of a computer with one query.
            bool hasPositions = request.MinimumRecordIdExclusiveResolver != null || request.BookmarkXmlResolver != null;
            foreach (string[] group in hasPositions ? logs.Select(static log => new[] { log }) : new[] { logs }) {
                batches.Add(EventLogQueryFactory.ForChannels(
                    group,
                    new[] { target },
                    targetFilter.WithMinimumRecordIdExclusive(request.MinimumRecordIdExclusiveResolver?.Invoke(target, group[0])),
                    new EventLogQueryOptions {
                        Credential = string.IsNullOrWhiteSpace(target) ? null : request.Credential,
                        Authentication = request.Authentication,
                        Oldest = request.Oldest,
                        ReadMode = request.ReadMode,
                        RemoteMessageText = request.RemoteMessageText,
                        MessageCulture = request.MessageCulture,
                        MessageFile = request.MessageFile,
                        FallbackMessageCulture = request.FallbackMessageCulture,
                        BookmarkXml = request.BookmarkXmlResolver?.Invoke(target, group[0]),
                        StrictBookmark = request.StrictBookmark
                    }));
            }
        }
        if (batches.Count == 0 && failures.FirstOrDefault(static failure => failure.Exception is ArgumentException) is EventLogQueryFailure unmatched) {
            throw unmatched.Exception;
        }
        long scanned = 0;
        if (batches.Count > 0) {
            EventLogBatchQuery batch = EventLogBatchQuery.Combine(batches);
            batch.MaxEvents = EventLogEngine.GetProbeLimit(request.MaxEvents);
            batch.MaxConcurrency = request.MaxConcurrency;
            batch.ContinueOnError = request.ContinueOnRemoteFailure;
            batch.FailureHandler = failure => {
                if (EventLogRemoteQueryFailureClassifier.TryClassify(failure.MachineName, failure.Exception,
                        out EventLogRemoteQueryFailureKind kind) || request.LogNames != null) {
                    // One of several logs can be missing or need more rights. The result says so and has the others.
                    failures.Add(failure);
                    return;
                }
                throw failure.Exception;
            };
            await foreach (EventObject record in EventLogEngine.ReadBatchAsync(batch, cancellationToken)) {
                cancellationToken.ThrowIfCancellationRequested();
                scanned++;
                if (request.MaxEvents == 0 || scanned <= request.MaxEvents) {
                    await onProjection(EventReportProjectionFactory.Create(record), cancellationToken).ConfigureAwait(false);
                }
            }
        }
        var coverage = sources.Select(source => {
            string machine = string.IsNullOrWhiteSpace(source.Target) ? Environment.MachineName : source.Target!;
            // A failure that names no single log concerns every log of the computer.
            EventLogQueryFailure? failure = failures.FirstOrDefault(item =>
                (EventLogTarget.IsLocalMachine(item.MachineName)
                    ? EventLogTarget.IsLocalMachine(source.Target)
                    : string.Equals(item.MachineName, source.Target, StringComparison.OrdinalIgnoreCase)) &&
                (string.Equals(item.Source, source.LogName, StringComparison.OrdinalIgnoreCase) ||
                 !sources.Any(other => string.Equals(item.Source, other.LogName, StringComparison.OrdinalIgnoreCase))));
            EventLogRemoteQueryFailureKind failureKind = EventLogRemoteQueryFailureKind.None;
            if (failure != null) {
                EventLogRemoteQueryFailureClassifier.TryClassify(
                    failure.MachineName, failure.Exception, out failureKind);
            }
            return new EventReportCoverage {
                MachineName = machine,
                LogName = source.LogName,
                Succeeded = failure == null,
                Status = failure == null ? "Succeeded" : failureKind == EventLogRemoteQueryFailureKind.None ? "Failed" : failureKind.ToString(),
                Detail = failure?.Exception.Message ?? string.Empty
            };
        }).ToList();
        if (coverage.TrueForAll(static item => item.Status == "Failed")) {
            throw failures[0].Exception;
        }
        bool channelResultLimitReached = request.MaxEvents > 0 && scanned > request.MaxEvents;
        return (scanned, coverage, channelResultLimitReached);
    }

    private static string? CreateCompletenessDiagnostic(
        long maximum,
        bool scanLimitReached,
        bool resultLimitReached,
        string? savedEventDiagnostic) => EventCompletenessDiagnostic.Compose(
            scanLimitReached ? "The source candidate scan limit was reached" : null,
            resultLimitReached
                ? $"The result limit MaxEvents {maximum:N0} was reached; additional matching events exist"
                : null,
            savedEventDiagnostic);

    private static void ApplySavedEventCoverage(
        IReadOnlyCollection<EventReportCoverage> coverage,
        IReadOnlyDictionary<string, SavedEventCompletenessDiagnostics> diagnostics) {

        EventReportCoverage[] files = coverage.Where(static source =>
            string.Equals(source.MachineName, "Offline", StringComparison.OrdinalIgnoreCase)).ToArray();
        foreach (KeyValuePair<string, SavedEventCompletenessDiagnostics> item in diagnostics) {
            EventReportCoverage[] damaged = files.Where(file => FileSystemPathIdentity.Comparer.Equals(file.LogName, item.Key)).ToArray();
            // Every file is in doubt when the file with the damage isn't known.
            foreach (EventReportCoverage source in damaged.Length > 0 ? damaged : files) {
                source.Succeeded = false;
                if (source.Status != "Failed") { source.Status = "Incomplete"; }
                source.Detail = EventCompletenessDiagnostic.Compose(source.Detail, item.Value.Describe()) ?? string.Empty;
            }
        }
    }

    private static List<EventReportCoverage> BuildFileCoverage(IReadOnlyList<string> paths, IReadOnlyList<EventLogQueryFailure> failures) =>
        paths.Select(path => {
            string fullPath = Path.GetFullPath(path);
            EventLogQueryFailure? failure = failures.FirstOrDefault(item => FileSystemPathIdentity.Comparer.Equals(item.Source, fullPath));
            return new EventReportCoverage {
                MachineName = "Offline",
                LogName = fullPath,
                Succeeded = failure == null,
                Status = failure == null ? "Succeeded" : "Failed",
                // The message of Windows errors starts with the file name, which LogName already has.
                Detail = failure?.Exception is System.ComponentModel.Win32Exception windows
                    ? new System.ComponentModel.Win32Exception(windows.NativeErrorCode).Message
                    : failure?.Exception.Message ?? string.Empty
            };
        }).ToList();

    private static List<EventReportCoverage> BuildCustomCoverage(
        EventReportRequest request,
        EventDefinitionQueryExecutionInfo info,
        IReadOnlyList<EventLogQueryFailure> fileFailures) {
        if (request.Paths != null && request.Paths.Count > 0) {
            return BuildFileCoverage(request.Paths, fileFailures);
        }
        IReadOnlyList<string?> targets = request.Collectors ?? request.MachineNames ?? new string?[] { null };
        return (from target in targets
                from source in request.Definition!.Sources
                let machine = string.IsNullOrWhiteSpace(target) ? Environment.MachineName : target!
                let queriedLog = request.Collectors != null ? request.CollectorLogName : source.LogName
                let failure = info.TargetFailures.FirstOrDefault(item =>
                    EventLogTarget.IsSameComputer(item.MachineName, machine) &&
                    string.Equals(item.LogName, queriedLog, StringComparison.OrdinalIgnoreCase))
                select new EventReportCoverage {
                    MachineName = machine,
                    LogName = source.LogName,
                    Succeeded = failure == null,
                    Status = failure?.Kind.ToString() ?? "Succeeded",
                    Detail = failure?.Message ?? string.Empty
                }).ToList();
    }

    private static List<EventReportCoverage> BuildTypedCoverage(
        EventReportRequest request, EventTypeQueryExecutionInfo info, IReadOnlyList<EventLogQueryFailure> fileFailures) {
        if (request.Paths != null && request.Paths.Count > 0) {
            return BuildFileCoverage(request.Paths, fileFailures);
        }
        IReadOnlyList<string?> targets = request.Collectors ?? request.MachineNames ?? new string?[] { null };
        IReadOnlyList<EventSourceDefinition> sources = EventTypeCatalog.GetSources(request.Types!);
        var failures = info.TargetFailures;
        var result = new List<EventReportCoverage>();
        foreach (string? target in targets) {
            string machine = string.IsNullOrWhiteSpace(target) ? Environment.MachineName : target!;
            foreach (EventSourceDefinition source in sources) {
                EventLogQueryTargetFailure? failure = failures.FirstOrDefault(item =>
                    EventLogTarget.IsSameComputer(item.MachineName, machine) &&
                    string.Equals(item.LogName, request.Collectors != null ? request.CollectorLogName : source.LogName, StringComparison.OrdinalIgnoreCase));
                result.Add(new EventReportCoverage {
                    MachineName = machine,
                    LogName = source.LogName,
                    Succeeded = failure == null,
                    Status = failure?.Kind.ToString() ?? "Succeeded",
                    Detail = failure?.Message ?? string.Empty
                });
            }
        }
        return result;
    }
}

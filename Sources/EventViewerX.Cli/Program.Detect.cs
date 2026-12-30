using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using EventViewerX.Reporting;
using EventViewerX.Evtx;
using EventViewerX.Forwarding;
using EventViewerX.Presentation;
using EventViewerX.Sigma;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> DetectAsync(CliArguments options, CancellationToken token) {
        if (options.Has("portable-evtx") && options.Get("portable-evtx-executable") != null) {
            throw new ArgumentException(
                "--portable-evtx and --portable-evtx-executable are mutually exclusive. Select one portable EVTX engine.");
        }
        EventForwardTarget? forwardTarget = ForwardTargetOptions.Create(options);
        DetectionContent content = await LoadDetectionContentAsync(options).ConfigureAwait(false);
        (List<EventDetectionPack> packs, EventDetectionTuning? tuning, string? incompleteSigma) = (content.Packs, content.Tuning, content.IncompleteSigma);
        EventDetectionPlan plan = EventDetectionPlan.Compile(content.Rules, tuning);
        if (options.Has("test-fixtures")) {
            if (options.Has("pack") || options.Has("sigma") || tuning != null) {
                throw new ArgumentException("--test-fixtures validates the immutable built-in content and cannot be combined with --pack, --sigma, or --tuning.");
            }
            IReadOnlyList<EventDetectionFixtureResult> fixtureResults = EventDetectionCatalog.TestBuiltInFixtures();
            bool fixturesValid = fixtureResults.All(static result => result.IsMatch);
            WriteJson(new {
                IsValid = fixturesValid,
                FixtureCount = fixtureResults.Count,
                RuleCount = EventDetectionCatalog.GetBuiltInRules().Count,
                Results = fixtureResults.Select(static result => new {
                    result.Name,
                    result.IsMatch,
                    result.ExpectedRuleIds,
                    result.ActualRuleIds
                })
            });
            return fixturesValid ? 0 : 2;
        }
        if (options.Has("pack-coverage")) {
            return WriteJson(packs.Select(static pack => new {
                pack.PackId,
                pack.Version,
                Coverage = pack.GetCoverage()
            }));
        }
        if (options.Has("explain") || options.Has("dry-run")) {
            WriteJson(plan.Explain());
            return incompleteSigma == null ? 0 : 2;
        }

        EventType[] types = ParseTypes(options.GetMany("type"));
        string[] logNames = options.GetMany("log");
        string[] paths = options.GetMany("path");
        string? storePath = options.Get("store");
        bool storedSource = storePath != null;
        bool portableEvtx = options.Has("portable-evtx") || options.Get("portable-evtx-executable") != null;
        bool typedSource = types.Length > 0;
        if (storedSource && (logNames.Length > 0 || paths.Length > 0 || portableEvtx ||
                options.GetMany("machine").Length > 0 || options.GetMany("collector").Length > 0)) {
            throw new ArgumentException(
                "--store cannot be combined with live channels, saved EVTX paths, portable EVTX, machines, or collectors.");
        }
        if (!storedSource &&
            (typedSource && logNames.Length > 0 ||
             !typedSource && (logNames.Length > 0 ? 1 : 0) + (paths.Length > 0 ? 1 : 0) != 1)) {
            throw new ArgumentException(
                "detect requires --store, --type (optionally with --path), --log, or standalone --path as one source mode.");
        }
        if (!storedSource && typedSource &&
            (options.GetMany("event-id").Length > 0 || options.GetMany("provider").Length > 0)) {
            throw new ArgumentException(
                "--event-id and --provider are available only for generic --log or standalone --path detection sources because typed sources own their native selectors.");
        }
        if (options.GetMany("machine").Length > 0 && options.GetMany("collector").Length > 0) {
            throw new ArgumentException("--machine and --collector are mutually exclusive.");
        }
        if (paths.Length > 0 &&
            (options.GetMany("machine").Length > 0 || options.GetMany("collector").Length > 0)) {
            throw new ArgumentException(
                "--machine and --collector cannot be combined with saved --path detection sources.");
        }
        if (portableEvtx && paths.Length == 0) {
            throw new ArgumentException("--portable-evtx requires at least one --path source.");
        }
        if (!storedSource) {
            EventTypeCatalog.GetSources(plan.RequiredEventTypes);
        }
        ISavedEventReader? savedEventReader = options.Get("portable-evtx-executable") is string executable
            ? new EvtxDumpSavedEventReader(executable)
            : portableEvtx
                ? new EvtxSavedEventReader()
                : null;
        if (paths.Length > 0 && HasPattern(options.GetMany("provider"))) {
            throw new ArgumentException("--provider needs full names with --path. * and ? work with --log.");
        }
        DateTime? start = options.GetStart();
        DateTime? end = options.GetTime("end");
        long max = options.GetLong("max", 100000);
        var engineOptions = new EventDetectionEngineOptions(
            maximumObservations: options.GetLong("maximum-observations", EventDetectionLimits.MaximumObservations),
            maximumGroups: options.GetInt("maximum-groups", EventDetectionLimits.MaximumGroups),
            maximumStateObservations: options.GetInt("maximum-state-observations", EventDetectionLimits.MaximumStateObservations),
            maximumStateBytes: options.GetLong("maximum-state-bytes", EventDetectionLimits.MaximumStateBytes));
        // Traces and reports list every event. Findings need only the events that a rule can use.
        bool listsEveryEvent = new[] { "trace-jsonl", "report-html", "report-csv", "report-excel" }
            .Any(name => options.Get(name) != null);
        // Traces and reports also show the message text.
        EventReadMode readMode = listsEveryEvent ? EventReadMode.StructuredDataAndMessage : plan.ReadMode;
        string? findingStore = options.Get("write-findings-store");
        // Forwarded findings carry their events as evidence and are sent after the output is written.
        bool writesOnlyFindings = !storedSource && !listsEveryEvent && findingStore == null && forwardTarget == null;
        // Several typed records can share one event, so those events have to stay complete.
        var input = new EventDetectionInput(
            plan, engineOptions, listsEveryEvent, findingsOnly: writesOnlyFindings && types.Length == 0);
        var sourceFailures = new ConcurrentQueue<string>();
        var readLogs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var readProviders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var status = new ScanStatus();
        Action<SavedEventReadDiagnostic>? savedEventDiagnosticHandler = portableEvtx
            ? diagnostic => {
                status.Clear();
                WriteSavedEventDiagnostic(diagnostic);
                if (diagnostic.AffectsCompleteness) {
                    sourceFailures.Enqueue(
                        $"Portable EVTX source reported {diagnostic.Code}: {diagnostic.Message}");
                }
            }
            : null;
        var typedExecutions = new List<EventTypeQueryExecutionInfo>();
        var failedPaths = new List<Exception>();
        // What was read of a damaged file and the other files still count. The output and the exit code say what is missing.
        void AddFailedPath(string path, Exception exception) {
            string fullPath = Path.GetFullPath(path);
            failedPaths.Add(exception);
            sourceFailures.Enqueue(exception.Message.Contains(fullPath, StringComparison.OrdinalIgnoreCase)
                ? exception.Message
                : $"'{fullPath}': {exception.Message}");
        }
        // Returns false when no event can be added any more.
        bool HasRoom(string name, int left) {
            if (max == 0 || input.Count < max) {
                return true;
            }
            sourceFailures.Enqueue(
                $"The source result limit of {max} observations was reached before {name}{(left > 1 ? $" and {left - 1} more source(s)" : string.Empty)} could be evaluated.");
            return false;
        }
        EventTypeProjectionPlan? detectionProjection = plan.RequiredEventTypes.Count == 0
            ? null
            : EventTypeCatalog.CompileProjectionPlan(plan.RequiredEventTypes);
        if (storedSource) {
            // Historical rows are loaded below together with the plan's stateful lookback window.
        } else if (types.Length > 0) {
            IAsyncEnumerable<EventTypeRecord> ReadTypes(string[]? files, long limit, int readAhead = 64) {
                var execution = new EventTypeQueryExecutionInfo();
                typedExecutions.Add(execution);
                var query = new EventTypeQuery(types) {
                    Paths = files,
                    SavedEventReader = savedEventReader,
                    SavedEventDiagnosticHandler = savedEventDiagnosticHandler,
                    MachineNames = NullWhenEmpty(options.GetMany("machine")),
                    CollectorLogName = options.GetMany("collector").Length > 0 ? "ForwardedEvents" : null,
                    StartTime = start,
                    EndTime = end,
                    MaxEvents = limit,
                    BufferCapacity = readAhead,
                    MaxCandidates = limit == 0 ? 0 : Math.Max(limit, 100000),
                    Oldest = true,
                    ReadMode = EventReadMode.StructuredDataAndMessage
                };
                if (options.GetMany("collector").Length > 0) {
                    query.MachineNames = options.GetMany("collector");
                }
                return EventTypeEngine.ReadAsync(query, execution, token);
            }
            void AddRecord(EventTypeRecord record) => input.Add(record.SourceEvent, detectionProjection);
            status.Set("Reading events", () => input.Count);
            if (paths.Length == 0) {
                await foreach (EventTypeRecord record in ReadTypes(null, max)) {
                    AddRecord(record);
                }
            } else if (max == 0 || paths.Length == 1) {
                foreach (string path in paths) {
                    try {
                        await foreach (EventTypeRecord record in ReadTypes([path], max)) {
                            AddRecord(record);
                        }
                    } catch (Exception exception) when (exception is not OperationCanceledException) {
                        AddFailedPath(path, exception);
                    }
                }
            } else {
                // The limit counts the oldest events of all files, and not those of the file that was named first.
                // Every file is open at the same time, so together they read no more ahead than a few files would.
                int readAhead = Math.Clamp(256 / paths.Length, 4, 64);
                await foreach (EventTypeRecord record in MergeByTimeAsync(
                                   paths, path => ReadTypes([path], max, readAhead), AddFailedPath, token)) {
                    if (!HasRoom("all files", 1)) {
                        break;
                    }
                    AddRecord(record);
                }
            }
        } else {
            int[] requestedEventIds = ParseInts(options.GetMany("event-id")) ?? Array.Empty<int>();
            int[] explicitEventIds = requestedEventIds.Length > 0
                ? requestedEventIds
                : GetEventIdQueryScope(plan);
            string[] providers = options.GetMany("provider");
            var filter = new EventFilter {
                EventIds = explicitEventIds.Length == 0 ? null : explicitEventIds,
                ProviderNames = providers.Length == 0 ? null : providers,
                StartTime = start,
                EndTime = end
            };
            // Returns false when the limit is reached.
            bool Add(EventObject source, string name) {
                if (max > 0 && input.Count >= max) {
                    sourceFailures.Enqueue(
                        $"The generic source result limit of {max} observations was reached while reading {name}; later matching events were not evaluated.");
                    return false;
                }
                input.Add(source, detectionProjection);
                return true;
            }
            if (logNames.Length > 0) {
                string[] collectors = options.GetMany("collector");
                bool useCollectorLog = collectors.Length > 0;
                var failed = new List<Exception>();
                (string Target, string Log, EventFilter Filter)[] sources = ResolveDetectionLogs(
                    logNames, useCollectorLog ? collectors : options.GetMany("machine"), useCollectorLog, filter,
                    (target, exception) => {
                        failed.Add(exception);
                        sourceFailures.Enqueue($"{DisplayTarget(target)}: {exception.Message}");
                    });
                bool severalLogs = sources.Length > 1 || failed.Count > 0 || HasPattern(logNames);
                for (int index = 0; index < sources.Length; index++) {
                    (string target, string log, EventFilter logFilter) = sources[index];
                    string name = $"log '{log}' of '{DisplayTarget(target)}'";
                    if (!HasRoom(name, sources.Length - index)) {
                        break;
                    }
                    status.Set($"Reading {name}", () => input.Count);
                    EventLogBatchQuery query = DetectionSourceQuery.ForLog(
                        log, target, useCollectorLog, logFilter, ProbeLimit(max, Remaining(max, input.Count)), readMode);
                    try {
                        await foreach (EventObject source in EventLogEngine.ReadBatchAsync(query, token)) {
                            if (!Add(source, name)) {
                                break;
                            }
                        }
                        readLogs.Add(log);
                        readProviders.UnionWith(logFilter.ProviderNames ?? []);
                    } catch (Exception exception) when (severalLogs && exception is not OperationCanceledException) {
                        // One log without access must not cost the others. The exit code and the output say what is missing.
                        failed.Add(exception);
                        sourceFailures.Enqueue(exception.Message);
                    }
                }
                if (failed.Count > 0 && readLogs.Count == 0) {
                    throw failed[0];
                }
            } else {
                for (int index = 0; index < paths.Length; index++) {
                    string name = $"file '{Path.GetFullPath(paths[index])}'";
                    if (!HasRoom(name, paths.Length - index)) {
                        break;
                    }
                    status.Set($"Reading {Path.GetFileName(paths[index])}", () => input.Count);
                    EventLogBatchQuery query = DetectionSourceQuery.ForFile(
                        paths[index], savedEventReader, savedEventDiagnosticHandler, filter, ProbeLimit(max, Remaining(max, input.Count)), readMode,
                        // Typed fields need the complete event.
                        detectionProjection == null ? input.RuleFilter : null);
                    // Nothing else runs meanwhile, so a queue between reading and checking only adds work.
                    try {
                        foreach (EventObject source in EventLogBatchEngine.Read(query, token)) {
                            if (!Add(source, name)) {
                                break;
                            }
                        }
                    } catch (Exception exception) when (exception is not OperationCanceledException) {
                        AddFailedPath(paths[index], exception);
                    }
                }
            }
        }
        if (failedPaths.Count > 0 && failedPaths.Count == paths.Length && input.Count == 0) {
            throw failedPaths[0];
        }

        foreach (string failure in typedExecutions.SelectMany(CreateTypedSourceFailures)) {
            sourceFailures.Enqueue(failure);
        }
        string[] sourceFailureSnapshot = sourceFailures
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        EventDetectionCoverage? declared = options.Get("coverage") is string coveragePath
            ? EventDetectionCoverage.FromJson(await File.ReadAllTextAsync(Path.GetFullPath(coveragePath), token).ConfigureAwait(false))
            : null;
        EventDetectionCoverage coverage = declared != null && storedSource
            ? declared.WithFailures(sourceFailureSnapshot)
            : storedSource
                ? EventDetectionCoverage.Create(
                    expectedTargets: new[] { Path.GetFullPath(storePath!) },
                    observedTargets: new[] { Path.GetFullPath(storePath!) },
                    failures: new[] {
                        "Stored history ingestion coverage was not supplied. Pass --coverage with a versioned EventDetectionCoverage document before treating an empty historical result as clean."
                    })
                : CreateDetectionCoverage(types, logNames, readLogs, readProviders, paths, input, plan, options, sourceFailureSnapshot);
        if (declared != null && !storedSource) {
            // The document can expect more than this run read. It can't vouch for logs and types that the run left out.
            coverage = declared.WithQuery(coverage);
        }
        if (incompleteSigma != null) {
            // Every finding and report says that some rules did not run, and the exit code is 2.
            coverage = coverage.WithFailures(new[] { incompleteSigma });
        }
        EventDetectionExecutionResult execution;
        if (writesOnlyFindings) {
            // Nothing needs the events or the findings again, so neither is kept.
            status.Set("Checking the rules", () => input.Count);
            if (ShowsViews(options) && !options.Has("jsonl")) {
                EventDetectionFinding[] found = input.Stream(coverage, token).ToArray();
                status.Dispose();
                WriteFindingsView(found, coverage, options, token);
                return coverage.IsComplete && Array.TrueForAll(found, static finding => finding.Status == EventDetectionFindingStatus.Matched) ? 0 : 2;
            }
            // Findings appear while the rules run, so the line would be in their way.
            if (!options.Has("jsonl")) { status.Dispose(); }
            bool isComplete = WriteFindings(input.Stream(coverage, token), options.Get("jsonl"));
            status.Dispose();
            WriteGaps(coverage, incompleteSigma);
            return coverage.IsComplete && isComplete ? 0 : 2;
        }
        if (storedSource) {
            var historicalQuery = new EventStoreQuery {
                Types = types.Length == 0 ? null : types,
                StartTime = start,
                EndTime = end,
                EventIds = ParseInts(options.GetMany("event-id")),
                Providers = NullWhenEmpty(options.GetMany("provider")),
                MaxEvents = max,
                MaxCandidates = engineOptions.MaximumObservations,
                Oldest = true
            };
            execution = await new EventStore(storePath!).EvaluateDetectionAsync(
                historicalQuery,
                plan,
                engineOptions.WithCoverage(coverage),
                token).ConfigureAwait(false);
        } else {
            status.Set("Checking the rules", () => input.Count);
            execution = input.Evaluate(coverage, token);
        }
        status.Dispose();
        if (findingStore != null) {
            await new EventStore(findingStore).WriteFindingsAsync(execution.Findings, token).ConfigureAwait(false);
        }
        if (options.Get("trace-jsonl") is string tracePath) {
            string fullTracePath = Path.GetFullPath(tracePath);
            string? traceDirectory = Path.GetDirectoryName(fullTracePath);
            if (!string.IsNullOrWhiteSpace(traceDirectory)) {
                Directory.CreateDirectory(traceDirectory!);
            }
            using var traceWriter = new StreamWriter(fullTracePath, append: false, new UTF8Encoding(false));
            foreach (EventObservation observation in execution.Observations) {
                token.ThrowIfCancellationRequested();
                foreach (EventDetectionRuleTrace trace in EventDetectionEngine.Explain(
                             observation,
                             plan,
                             execution.Coverage)) {
                    await traceWriter.WriteLineAsync(EventAnalysisJson.Serialize(trace)).ConfigureAwait(false);
                }
            }
        }
        if (ShowsViews(options) && !options.Has("jsonl")) {
            WriteFindingsView(execution.Findings, execution.Coverage, options, token);
        } else {
            WriteFindings(execution.Findings, options.Get("jsonl"));
            WriteGaps(execution.Coverage, incompleteSigma);
        }
        string? html = options.Get("report-html");
        string? csv = options.Get("report-csv");
        string? excel = options.Get("report-excel");
        if (html != null || csv != null || excel != null) {
            // With --json, standard output has only findings.
            TextWriter reports = options.Has("json") ? Console.Error : Console.Out;
            var reportOptions = new EventDetectionReportOptions(
                options.Get("title") ?? "EventViewerX detection report",
                storedSource
                    ? "EventStore historical query"
                    : types.Length > 0 ? "Typed EventViewerX query" : "Native Event Log query",
                storedSource,
                new[] { $"Maximum source observations: {(max == 0 ? "unlimited" : max.ToString(CultureInfo.InvariantCulture))}" },
                coverage: execution.Coverage);
            EventDetectionReportSnapshot snapshot = options.GetEnum<EventDecisionReportKind>("report-kind") is EventDecisionReportKind reportKind
                ? EventDecisionReportEngine.Create(
                    reportKind,
                    execution.Observations,
                    execution.Findings,
                    packs,
                    reportOptions).Analysis
                : EventDetectionReportEngine.Create(
                    execution.Observations,
                    execution.Findings,
                    packs,
                    reportOptions);
            if (html != null) {
                reports.WriteLine(EventReportHtmlRenderer.Save(snapshot.PresentationReport, html));
            }
            if (csv != null) {
                reports.WriteLine(EventReportCsvRenderer.Save(snapshot.PresentationReport, csv));
            }
            if (excel != null) {
                reports.WriteLine(EventReportExcelRenderer.Save(snapshot.PresentationReport, excel));
            }
        }
        // Last, so that an unavailable target does not cost the reports.
        bool delivered = forwardTarget == null ||
            await ForwardFindingsAsync(forwardTarget, execution.Findings, token).ConfigureAwait(false);
        return execution.IsComplete && delivered ? 0 : 2;
    }

    /// <summary>Reads several files together in the order of time. A file that fails is reported and left out from there on.</summary>
    internal static async IAsyncEnumerable<EventTypeRecord> MergeByTimeAsync(
        IReadOnlyList<string> paths,
        Func<string, IAsyncEnumerable<EventTypeRecord>> read,
        Action<string, Exception> failed,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token) {

        var open = new List<(string Path, IAsyncEnumerator<EventTypeRecord> Records)>();
        try {
            foreach (string path in paths) {
                IAsyncEnumerator<EventTypeRecord> records = read(path).GetAsyncEnumerator(token);
                open.Add((path, records));
                await MoveNextAsync(open.Count - 1).ConfigureAwait(false);
            }
            while (open.Count > 0) {
                int oldest = 0;
                for (int index = 1; index < open.Count; index++) {
                    // Local times repeat an hour when summer time ends.
                    if (open[index].Records.Current.SourceEvent.TimeCreated.ToUniversalTime() <
                        open[oldest].Records.Current.SourceEvent.TimeCreated.ToUniversalTime()) {
                        oldest = index;
                    }
                }
                yield return open[oldest].Records.Current;
                await MoveNextAsync(oldest).ConfigureAwait(false);
            }
        } finally {
            foreach ((_, IAsyncEnumerator<EventTypeRecord> records) in open) {
                await records.DisposeAsync().ConfigureAwait(false);
            }
        }

        async Task MoveNextAsync(int index) {
            (string path, IAsyncEnumerator<EventTypeRecord> records) = open[index];
            try {
                if (await records.MoveNextAsync().ConfigureAwait(false)) {
                    return;
                }
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                failed(path, exception);
            }
            open.RemoveAt(index);
            await records.DisposeAsync().ConfigureAwait(false);
        }
    }

    private static long Remaining(long maximum, long current) =>
        maximum == 0 ? 0 : Math.Max(0, maximum - current);

    private static long ProbeLimit(long maximum, long remaining) =>
        maximum == 0 ? 0 : remaining == long.MaxValue ? long.MaxValue : remaining + 1;

    private static string DisplayTarget(string target) =>
        string.IsNullOrWhiteSpace(target) ? Environment.MachineName : target;

}

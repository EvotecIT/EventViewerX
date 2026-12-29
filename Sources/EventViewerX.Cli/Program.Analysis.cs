using System.Globalization;
using EventViewerX.Presentation;
using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> MeasureAsync(CliArguments options, CancellationToken token) {
        ValidateQuerySource(options);
        ValidateOccurrenceOptions(options);
        EventAggregationDefinition definition = CreateAggregationDefinition(options);
        _ = EventAggregationEngine.CreateAccumulator(definition);
        EventAggregationResult result;
        IReadOnlyList<EventReportCoverage> coverage = [];
        if (options.Get("store") is string storePath) {
            EventStoreQuery query = CreateStoreQuery(options);
            EventDuplicateMode duplicateMode = options.GetEnum("duplicates", EventDuplicateMode.None);
            if (duplicateMode != EventDuplicateMode.None) {
                if (options.Has("explain")) {
                    return WriteJson(new {
                        ExecutionMode = EventAggregationExecutionMode.Managed,
                        Reason = "Occurrence grouping must retain source observations before aggregation, so stored pushdown is disabled."
                    });
                }
                EventReport stored = await new EventStore(storePath)
                    .ReadReportAsync(query, options.Get("title"), token)
                    .ConfigureAwait(false);
                result = AggregateOccurrences(stored, definition, options);
            } else if (options.Has("explain")) {
                EventStoreAggregationPlan plan = await new EventStore(storePath)
                    .PlanAggregationAsync(query, definition, token)
                    .ConfigureAwait(false);
                return WriteJson(plan);
            } else {
                result = await new EventStore(storePath)
                    .AggregateAsync(query, definition, token)
                    .ConfigureAwait(false);
                // The store counts without returning the events, so only complete groups can show that a field is missing.
                if (definition.Top == 0 && result.Rows.Count > 0) {
                    WarnAboutMissingFields(definition.GroupBy.Where(field => result.Rows.All(row =>
                        !row.Group.TryGetValue(field, out object? value) || value is null or "")), []);
                }
            }
        } else {
            if (options.Has("explain")) {
                throw new ArgumentException("measure --explain is available for --store execution planning.");
            }
            EventReport report = options.Get("context-store") != null
                ? await QueryGroupPolicyReportAsync(options, token).ConfigureAwait(false)
                : await EventReportEngine.QueryAsync(CreateRequest(options), token).ConfigureAwait(false);
            coverage = report.Coverage;
            if (report.Rows.Count > 0) {
                HashSet<string> known = GetFieldNames(report);
                WarnAboutMissingFields(definition.GroupBy.Where(field => !known.Contains(field)), known);
            }
            result = options.GetEnum("duplicates", EventDuplicateMode.None) == EventDuplicateMode.None
                ? EventAggregationEngine.Aggregate(report, definition)
                : AggregateOccurrences(report, definition, options);
        }
        token.ThrowIfCancellationRequested();
        bool written = false;
        if (options.Get("html") is string html) {
            Console.WriteLine(EventAggregationHtmlRenderer.Save(result, html, options.Get("title")));
            written = true;
        }
        if (options.Get("excel") is string excel) {
            Console.WriteLine(EventAggregationExcelRenderer.Save(result, excel, options.Get("title")));
            written = true;
        }
        if (options.Get("csv") is string csv) {
            EventReport aggregationReport = EventAggregationReportFactory.Create(result, options.Get("title"));
            Console.WriteLine(EventReportCsvRenderer.Save(aggregationReport, csv));
            written = true;
        }
        if (!written) {
            _ = ShowsViews(options) ? WriteView(EventConsoleViews.Measures(result, AllAsJson)) : WriteJson(result);
        }
        // A failed log is named, and --require-complete turns it into exit code 2, as with query and report.
        bool limitReached = !result.IsComplete && coverage.All(static source => source.Succeeded);
        return CompleteQuery(
            new EventReportSummary(result.InputRows, result.InputRows, limitReached, result.Diagnostic, coverage), options, token);
    }

    private static HashSet<string> GetFieldNames(EventReport report) {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (EventReportSection section in report.Sections) {
            foreach (EventReportRow row in section.Rows) {
                names.UnionWith(row.ToNormalizedDictionary(section).Keys);
                names.UnionWith(row.Values.Keys);
            }
        }
        return names;
    }

    private static void WarnAboutMissingFields(IEnumerable<string> fields, IReadOnlyCollection<string> known) {
        foreach (string field in fields) {
            Console.Error.WriteLine($"No event has the --group-by field '{field}', so they are all in one group." +
                (CliValues.Closest(field, known) is string closest ? $" Did you mean {closest}?" : " 'evx types --type TYPE' lists the fields."));
        }
    }

    private static Task<EventReport> QueryGroupPolicyReportAsync(
        CliArguments options,
        CancellationToken cancellationToken = default) {
        var query = new GroupPolicyAuditQuery {
            ContextStore = new SqliteEventContextStore(options.Require("context-store")),
            AuthorizationContext = options.Get("context-authorization"),
            Paths = NullWhenEmpty(options.GetMany("path")),
            MachineNames = NullWhenEmpty(options.GetMany("collector")) ?? NullWhenEmpty(options.GetMany("machine")),
            CollectorLogName = options.GetMany("collector").Length == 0 ? null : "ForwardedEvents",
            StartTime = options.GetStart(),
            EndTime = options.GetTime("end"),
            MaxEvents = options.GetLong("max"),
            MaxCandidates = options.GetLong("max-candidates"),
            MaxConcurrency = options.GetInt("concurrency", 8),
            RemoteMessageText = options.Has("remote-message-text"),
            Oldest = true
        };
        return GroupPolicyAuditReportEngine.QueryAsync(query, options.Get("title"), cancellationToken);
    }

    private static EventReport ApplyOccurrenceGrouping(EventReport report, CliArguments options) {
        EventDuplicateMode mode = options.GetEnum("duplicates", EventDuplicateMode.None);
        if (mode == EventDuplicateMode.None) {
            return report;
        }
        EventOccurrenceResult result = GroupOccurrences(report, options);
        return EventOccurrenceReportFactory.Create(result, report, options.Get("title"));
    }

    private static EventAggregationResult AggregateOccurrences(
        EventReport report,
        EventAggregationDefinition definition,
        CliArguments options) {

        EventOccurrenceResult occurrences = GroupOccurrences(report, options);
        EventReport representatives = EventOccurrenceReportFactory.CreateRepresentatives(
            occurrences,
            report,
            options.Get("title"));
        return EventAggregationEngine.Aggregate(representatives, definition);
    }

    private static EventOccurrenceResult GroupOccurrences(EventReport report, CliArguments options) {
        return EventOccurrenceEngine.Group(report.Rows, CreateOccurrenceOptions(options));
    }

    private static void ValidateOccurrenceOptions(CliArguments options) =>
        EventOccurrenceEngine.ValidateOptions(CreateOccurrenceOptions(options));

    private static EventOccurrenceOptions CreateOccurrenceOptions(CliArguments options) =>
        new() {
            Mode = options.GetEnum("duplicates", EventDuplicateMode.None),
            Window = options.GetDuration("occurrence-window") ?? TimeSpan.FromSeconds(10),
            MaximumObservations = options.GetInt("maximum-occurrence-observations", 100000),
            MaximumGroups = options.GetInt("maximum-occurrence-groups", 25000)
        };

    private static EventAggregationDefinition CreateAggregationDefinition(CliArguments options) {
        EventAggregationMeasure[] measures = options.GetMany("measure")
            .Select(ParseAggregationMeasure)
            .ToArray();
        return new EventAggregationDefinition {
            GroupBy = options.GetMany("group-by"),
            Bucket = options.GetEnum("bucket", EventAggregationBucket.None),
            TimeZoneId = options.Get("timezone") ?? "UTC",
            Measures = measures.Length == 0
                ? new[] { new EventAggregationMeasure { Operation = EventAggregationOperation.Count, OutputName = "Count" } }
                : measures,
            Top = options.GetInt("top"),
            TopScope = options.GetEnum("top-scope", EventAggregationTopScope.GlobalGroup),
            RankingMeasure = options.Get("ranking-measure"),
            WindowStart = options.GetTime("window-start"),
            WindowEnd = options.GetTime("window-end"),
            MaximumGroups = options.GetInt("maximum-groups", 25000),
            MaximumDistinctValues = options.GetInt("maximum-distinct", 100000),
            MaximumStateBytes = options.GetLong("maximum-state-bytes", 64L * 1024L * 1024L)
        };
    }

    private static EventAggregationMeasure ParseAggregationMeasure(string value) {
        string[] parts = value.Split(new[] { ':' }, 4);
        if (!Enum.TryParse(parts[0], ignoreCase: true, out EventAggregationOperation operation) || !Enum.IsDefined(operation)) {
            string[] operations = Enum.GetNames<EventAggregationOperation>();
            throw new CliUsageException($"--measure starts with {CliValues.Join(operations)}, not '{parts[0]}'." +
                (CliValues.Closest(parts[0], operations) is string closest ? $" Did you mean {closest}?" : string.Empty), "measure");
        }
        return new EventAggregationMeasure {
            Operation = operation,
            Field = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null,
            OutputName = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null,
            RateUnit = parts.Length > 3 && parts[3].Length > 0
                ? CliValues.ParseDuration(parts[3], "The time in --measure")
                : operation == EventAggregationOperation.Rate ? TimeSpan.FromHours(1) : null
        };
    }
}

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
            bool grouped = options.GetEnum("duplicates", EventDuplicateMode.None) != EventDuplicateMode.None;
            var missing = new HashSet<string>(definition.GroupBy, StringComparer.OrdinalIgnoreCase);
            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void CheckFields(EventReportRow row, EventReportSection section) {
                if (missing.Count == 0) { return; }
                known.UnionWith(row.ToNormalizedDictionary(section).Keys);
                known.UnionWith(row.Values.Keys);
                missing.ExceptWith(known);
            }
            if (grouped || options.Get("context-store") != null) {
                EventReport report = options.Get("context-store") != null
                    ? await QueryGroupPolicyReportAsync(options, token).ConfigureAwait(false)
                    : await EventReportEngine.QueryAsync(CreateRequest(options), token).ConfigureAwait(false);
                coverage = report.Coverage;
                foreach (EventReportSection section in report.Sections) {
                    foreach (EventReportRow row in section.Rows) { CheckFields(row, section); }
                }
                result = grouped
                    ? AggregateOccurrences(report, definition, options)
                    : EventAggregationEngine.Aggregate(report, definition);
            } else {
                EventReportRequest request = CreateRequest(options);
                if (!options.Has("read-mode")) { request.ReadMode = ChooseReadMode(request, definition); }
                (result, EventReportSummary summary) = await EventAggregationEngine
                    .AggregateAsync(request, definition, CheckFields, token).ConfigureAwait(false);
                coverage = summary.Coverage;
            }
            if (known.Count > 0) { WarnAboutMissingFields(missing, known); }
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

    /// <summary>Leaves out the message, which is the slowest part of an event, when plain events are counted without it.</summary>
    private static EventReadMode ChooseReadMode(EventReportRequest request, EventAggregationDefinition definition) {
        // The name of a level comes with the message.
        string[] rendered = [nameof(EventReportRow.Message), nameof(EventReportRow.Level), "LevelDisplayName"];
        return request.Types is { Count: > 0 } || request.Definition != null || request.Predicate != null ||
               definition.GroupBy.Concat(definition.Measures.Select(static measure => measure.Field))
                   .Any(field => rendered.Contains(field, StringComparer.OrdinalIgnoreCase))
            ? request.ReadMode
            : EventReadMode.StructuredData;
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
            MessageCulture = ParseLanguage(options.Get("language")).Language,
            MessageFile = OpenMessages(options.Get("messages")),
            FallbackMessageCulture = ParseLanguage(options.Get("language")).Fallback,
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
        if (EventAggregationMeasure.TryParse(value, out EventAggregationMeasure? measure, out string? wrongOperation, out string? wrongUnit)) {
            return measure!;
        }
        if (wrongUnit != null) {
            throw new CliUsageException($"The time in --measure accepts {DurationText.Forms}, not '{wrongUnit}'.", "measure");
        }
        string[] operations = Enum.GetNames<EventAggregationOperation>();
        throw new CliUsageException($"--measure starts with {CliValues.Join(operations)}, not '{wrongOperation}'." +
            (CliValues.Closest(wrongOperation!, operations) is string closest ? $" Did you mean {closest}?" : string.Empty), "measure");
    }
}

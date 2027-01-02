using System.Text.Json;
using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> QueryAsync(CliArguments options, CancellationToken token) {
        ValidateQuerySource(options);
        ValidateQuerySummary(options);
        ValidateOccurrenceOptions(options);
        if (options.Get("store") is string storePath) {
            EventStoreQuery storedQuery = CreateStoreQuery(options);
            if (options.Has("explain")) {
                if (storedQuery.Predicate == null) {
                    throw new ArgumentException("--explain requires --where.");
                }
                EventStoreQueryPlan plan = await new EventStore(storePath)
                    .PlanAsync(storedQuery, token)
                    .ConfigureAwait(false);
                return WriteJson(plan);
            }
            if (options.Has("stream")) {
                EventStoreRowReadResult streamed = await new EventStore(storePath)
                    .StreamRowsAsync(storedQuery, (row, rowToken) => {
                        rowToken.ThrowIfCancellationRequested();
                        Console.WriteLine(JsonSerializer.Serialize(EventReportJsonProjection.Project(row), JsonOptions));
                        return Task.CompletedTask;
                    }, token).ConfigureAwait(false);
                return CompleteQuery(new EventReportSummary(streamed.RowsRead, streamed.EventsScanned,
                    streamed.ScanLimitReached, streamed.CompletenessDiagnostic), options, token);
            }
            EventReport stored = await new EventStore(storePath)
                .ReadReportAsync(storedQuery, options.Get("title"), token)
                .ConfigureAwait(false);
            return WriteRows(ApplyOccurrenceGrouping(stored, options), options, token);
        }
        if (options.Get("context-store") != null) {
            EventReport contextual = await QueryGroupPolicyReportAsync(options, token).ConfigureAwait(false);
            await WriteStoreIfRequestedAsync(contextual, options, token).ConfigureAwait(false);
            return WriteRows(ApplyOccurrenceGrouping(contextual, options), options, token);
        }
        EventReportRequest request = CreateRequest(options);
        if (request.Types is { Count: > 0 }) { EventTypeCatalog.GetSources(request.Types); }
        CollectionCheckpointContext? checkpoint =
            await PrepareCollectionCheckpointAsync(request, options, token)
                .ConfigureAwait(false);
        if (options.Has("explain")) {
            EventPredicate predicate = request.Predicate ??
                throw new ArgumentException("--explain requires --where.");
            if (request.Types != null && request.Types.Count > 0) {
                predicate = EventPredicateBuilder.ForTypes(request.Types).Normalize(predicate);
            }
            EventPredicatePlan plan = request.Definition != null
                ? EventDefinitionEngine.PlanPredicate(
                    request.Definition,
                    predicate,
                    request.Collectors != null && request.Collectors.Count > 0
                        ? "ForwardedEvents"
                        : null)
                : request.Collectors != null && request.Collectors.Count > 0
                    ? EventPredicatePlanner.PlanManaged(
                        predicate,
                        "ForwardedEvents uses the Windows Server 2025 safe '*' reader, so typed filtering is bounded and managed.")
                    : EventPredicatePlanner.Plan(predicate);
            return WriteJson(plan);
        }
        if (options.Has("stream") || StreamsByDefault(options)) {
            EventReportSummary summary = await EventReportEngine.StreamRowsAsync(request, (row, section, rowToken) => {
                rowToken.ThrowIfCancellationRequested();
                Console.WriteLine(JsonSerializer.Serialize(EventReportJsonProjection.Project(row, section), JsonOptions));
                return Task.CompletedTask;
            }, token).ConfigureAwait(false);
            return CompleteQuery(summary, options, token);
        }
        EventReport report = await EventReportEngine.QueryAsync(request, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (checkpoint != null) {
            report = await WriteCheckpointedStoreAsync(report, checkpoint, token)
                .ConfigureAwait(false);
        } else {
            await WriteStoreIfRequestedAsync(report, options, token).ConfigureAwait(false);
        }
        return WriteRows(ApplyOccurrenceGrouping(report, options), options, token);
    }

    /// <summary>JSON lines need no other event, so they are written at once unless an option needs all of them.</summary>
    private static bool StreamsByDefault(CliArguments options) =>
        !ShowsViews(options) && options.Get("write-store") == null && options.Get("checkpoint") == null &&
        options.GetEnum("duplicates", EventDuplicateMode.None) == EventDuplicateMode.None;
}

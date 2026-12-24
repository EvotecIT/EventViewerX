using EventViewerX;

namespace EventViewerX.Cli;

/// <summary>
/// Creates the queries of detect commands that name a log or a saved file. Rules can name more event IDs than one
/// Windows filter accepts. A large filter then becomes several, and each event is still returned once and in order.
/// </summary>
internal static class DetectionSourceQuery {
    /// <summary>Creates the query for a log, or for the events that a collector received from that log.</summary>
    internal static EventLogBatchQuery ForLog(
        string logName,
        string? machineName,
        bool isCollector,
        EventFilter filter,
        long maximumEvents) {

        if (isCollector || string.Equals(
                logName, ForwardedEventsQuerySafety.ChannelName, StringComparison.OrdinalIgnoreCase)) {
            // Windows must not filter this log, so its events are filtered while they are read.
            EventLogBatchQuery forwarded = EventLogQueryFactory.ForChannels(
                new[] { ForwardedEventsQuerySafety.ChannelName },
                new[] { machineName },
                filter,
                new EventLogQueryOptions {
                    Oldest = true,
                    ReadMode = EventReadMode.StructuredDataAndMessage,
                    MaxEvents = maximumEvents
                });
            foreach (EventLogChannelQuery query in forwarded.ChannelQueries) {
                // A managed time limit ends the read at the first event after it. Computers forward their events
                // late and out of order, so the limits are part of the filter here and every event is checked.
                DateTime? start = query.ManagedStartTimeUtc;
                DateTime? end = query.ManagedEndTimeUtc;
                query.ManagedStartTimeUtc = null;
                query.ManagedEndTimeUtc = null;
                Func<EventObject, bool>? matchesFilter = query.ManagedPredicate;
                query.ManagedPredicate = source =>
                    (!isCollector || string.Equals(source.OriginalLogName, logName, StringComparison.OrdinalIgnoreCase)) &&
                    (start == null && end == null || ForwardedEventsQuerySafety.ShouldInclude(source, start, end)) &&
                    (matchesFilter == null || matchesFilter(source));
            }
            return forwarded;
        }
        return CreateBatch(EventLogBatchQuery.ForChannels(
            EventFilterPartitioner.Partition(filter).Select(partition => new EventLogChannelQuery(logName) {
                MachineName = machineName,
                XPath = EventFilterCompiler.BuildXPath(partition),
                Oldest = true,
                ReadMode = EventReadMode.StructuredDataAndMessage
            })), maximumEvents);
    }

    /// <summary>Creates the query for a saved file.</summary>
    internal static EventLogBatchQuery ForFile(
        string path,
        ISavedEventReader? savedEventReader,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        EventFilter filter,
        long maximumEvents) =>
        CreateBatch(EventLogBatchQuery.ForFiles(
            EventFilterPartitioner.Partition(filter).Select(partition => new EventLogFileQuery(path) {
                XPath = EventFilterCompiler.BuildXPath(partition),
                SavedEventReader = savedEventReader,
                SavedEventDiagnosticHandler = diagnosticHandler,
                Oldest = true,
                ReadMode = EventReadMode.StructuredDataAndMessage
            })), maximumEvents);

    private static EventLogBatchQuery CreateBatch(EventLogBatchQuery batch, long maximumEvents) {
        // Merging also keeps an event that two filters select from being returned twice.
        EventLogBatchQuery query = batch.ChannelQueries.Count + batch.FileQueries.Count > 1
            ? EventLogBatchConsolidator.Consolidate(batch)
            : batch;
        query.MaxEvents = maximumEvents;
        return query;
    }
}

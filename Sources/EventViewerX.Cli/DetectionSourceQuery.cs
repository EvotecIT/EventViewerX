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
        long maximumEvents,
        EventReadMode readMode) {

        if (isCollector || string.Equals(
                logName, ForwardedEventsQuerySafety.ChannelName, StringComparison.OrdinalIgnoreCase)) {
            // Windows must not filter this log, so its events are filtered while they are read.
            EventLogBatchQuery forwarded = EventLogQueryFactory.ForChannels(
                new[] { ForwardedEventsQuerySafety.ChannelName },
                new[] { machineName },
                filter,
                new EventLogQueryOptions {
                    Oldest = true,
                    ReadMode = readMode,
                    MaxEvents = maximumEvents
                });
            if (!isCollector) {
                return forwarded;
            }
            foreach (EventLogChannelQuery query in forwarded.ChannelQueries) {
                Func<EventObject, bool>? matchesFilter = query.ManagedPredicate;
                query.ManagedPredicate = source =>
                    string.Equals(source.OriginalLogName, logName, StringComparison.OrdinalIgnoreCase) &&
                    (matchesFilter == null || matchesFilter(source));
            }
            return forwarded;
        }
        return CreateBatch(EventLogBatchQuery.ForChannels(
            EventFilterPartitioner.Partition(filter).Select(partition => new EventLogChannelQuery(logName) {
                MachineName = machineName,
                XPath = EventFilterCompiler.BuildXPath(partition),
                Oldest = true,
                ReadMode = readMode
            })), maximumEvents);
    }

    /// <summary>Creates the query for a saved file.</summary>
    internal static EventLogBatchQuery ForFile(
        string path,
        ISavedEventReader? savedEventReader,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        EventFilter filter,
        long maximumEvents,
        EventReadMode readMode,
        SavedEventRuleFilter? ruleFilter = null) =>
        CreateBatch(EventLogBatchQuery.ForFiles(
            EventFilterPartitioner.Partition(filter).Select(partition => new EventLogFileQuery(path) {
                XPath = EventFilterCompiler.BuildXPath(partition),
                SavedEventReader = savedEventReader,
                RuleFilter = ruleFilter,
                SavedEventDiagnosticHandler = diagnosticHandler,
                Oldest = true,
                ReadMode = readMode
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

using EventViewerX.Reporting;

namespace EventViewerX.Cli;

internal static partial class Program {
    /// <summary>One log to watch.</summary>
    /// <param name="TargetLog">Log that Windows reads.</param>
    /// <param name="OriginalLogName">Log that a forwarded event comes from, or null without a collector.</param>
    /// <param name="Filter">Events to watch.</param>
    /// <param name="CheckpointContainer">Name of the remembered position.</param>
    /// <param name="LegacyCheckpointContainers">Names that earlier versions gave the same position.</param>
    private sealed record WatchSource(
        string TargetLog, string? OriginalLogName, EventFilter Filter, string CheckpointContainer, string[] LegacyCheckpointContainers);

    private static WatchSource[] CreateLogWatchSources(string[] logs, EventFilter filter, string? machine, bool isCollector) {
        string[] names = logs;
        if (!isCollector) {
            (names, _) = EventLogCatalog.ResolveNames(
                logs, providers: null, machine, credential: null, EventLogAuthentication.Default, CancellationToken.None);
        } else if (HasPattern(logs) || HasPattern(filter.ProviderNames ?? [])) {
            throw new ArgumentException("--collector needs full names in --log and --provider, because forwarded events come from other computers.");
        }
        // The position belongs to this question. Another filter starts on its own.
        string question = string.Join('\n', DescribeFilter(filter));
        return names.Distinct(StringComparer.OrdinalIgnoreCase).Select(log => {
            string targetLog = isCollector ? ForwardedEventsQuerySafety.ChannelName : log;
            return new WatchSource(
                targetLog,
                isCollector ? log : null,
                filter,
                CreateWatchCheckpointContainer(targetLog.ToUpperInvariant(), log.ToUpperInvariant() + "\n" + question),
                []);
        }).ToArray();
    }

    /// <summary>Event IDs, providers and levels, written the same way whatever their order. They are part of saved positions.</summary>
    internal static string[] DescribeFilter(EventFilter filter) => [
        string.Join(',', (filter.EventIds ?? []).Order()),
        string.Join(',', (filter.ProviderNames ?? []).Select(static name => name.ToUpperInvariant()).Order(StringComparer.Ordinal)),
        string.Join(',', (filter.Levels ?? []).Order())
    ];

    /// <summary>
    /// Writes the events of a source as XPath, which is part of saved positions. Windows never runs this text,
    /// so a source with more event IDs than one XPath can hold is written in several parts.
    /// </summary>
    internal static string DescribeSource(string logName, IReadOnlyList<int> eventIds, IReadOnlyList<string> providers, bool isCollector) =>
        string.Join('\n', EventFilterPartitioner.Partition(new EventFilter {
            EventIds = eventIds.Distinct().Order().ToArray(),
            ProviderNames = EventSelection.NullWhenEmpty(providers)
        }).Select(part => EventDefinitionCompiler.BuildSourceXPath(logName, part.EventIds!, part.ProviderNames, isCollector)));

    private static WatchSource[] CreateTypedWatchSources(
        EventType[] types, EventDefinition? definition, EventMonitoringPreset? preset, bool isCollector) {

        IEnumerable<(string LogName, IReadOnlyList<int> EventIds, IReadOnlyList<string> Providers)> sources = definition != null
            ? definition.Sources.Select(static source => (source.LogName, source.EventIds, source.ProviderNames))
            : EventTypeCatalog.GetSources(types).Select(static source => (source.LogName, source.EventIds, source.ProviderNames));
        // Earlier versions had no presets, so only event types have positions with an older name.
        IReadOnlyDictionary<string, HashSet<int>> legacyEventIds = definition == null && preset == null
            ? EventTypeCatalog.GetSourceMap(types)
            : new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
        return sources.Select(source => {
            string targetLog = isCollector ? ForwardedEventsQuerySafety.ChannelName : source.LogName;
            string xpath = DescribeSource(source.LogName, source.EventIds, source.Providers, isCollector);
            string? legacyLog = legacyEventIds.Keys.FirstOrDefault(log => string.Equals(log, source.LogName, StringComparison.OrdinalIgnoreCase));
            string[] legacyContainers = legacyLog == null
                ? []
                : [CreateWatchCheckpointContainer(
                    isCollector ? ForwardedEventsQuerySafety.ChannelName : legacyLog,
                    DescribeSource(legacyLog, legacyEventIds[legacyLog].ToArray(), [], isCollector))];
            return new WatchSource(
                targetLog,
                isCollector ? source.LogName : null,
                new EventFilter { EventIds = source.EventIds, ProviderNames = EventSelection.NullWhenEmpty(source.Providers) },
                CreateWatchCheckpointContainer(targetLog, preset == null ? xpath : preset + "\n" + xpath),
                legacyContainers);
        }).ToArray();
    }

    /// <summary>
    /// Returns the fields that evx query writes for the same event. Values and NormalizedValues also stay as nested
    /// objects, where earlier versions had all of the typed fields.
    /// </summary>
    internal static Dictionary<string, object?> ProjectWatched(object record, Dictionary<string, EventReportSection> sections) {
        EventReportProjection projection = EventReportEngine.CreateProjection(record);
        EventReportSectionDefinition definition = projection.Section;
        if (!sections.TryGetValue(definition.Key, out EventReportSection? section)) {
            section = new EventReportSection(
                definition.Name, definition.DisplayName, definition.Description, definition.Kind, definition.Columns, []);
            sections.Add(definition.Key, section);
        }
        return new Dictionary<string, object?>(EventReportJsonProjection.Project(projection.Row, section), StringComparer.OrdinalIgnoreCase) {
            [nameof(EventReportRow.Values)] = projection.Row.Values,
            [nameof(EventReportRow.NormalizedValues)] = projection.Row.NormalizedValues
        };
    }
}

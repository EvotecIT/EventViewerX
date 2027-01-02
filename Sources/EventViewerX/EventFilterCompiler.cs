using System.Collections;
using System.Globalization;
using System.Xml;

namespace EventViewerX;

/// <summary>
/// Compiles typed event filters into the Windows Event Log XPath and structured XML query formats.
/// </summary>
public static class EventFilterCompiler {
    /// <summary>Maximum predicate expressions accepted by the Windows Event Log XPath engine.</summary>
    public const int MaximumXPathExpressions = 22;

    /// <summary>Counts the native XPath expressions required by a typed filter.</summary>
    public static int CountExpressions(EventFilter? filter) {
        if (filter == null) {
            return 0;
        }
        return WindowsEventFilterBuilder.CountWinEventFilterExpressions(
            ToInvariantStrings(filter.EventIds),
            ToInvariantStrings(filter.RecordIds),
            filter.StartTime,
            filter.EndTime,
            NormalizeLiterals(filter.Data),
            NormalizeStrings(filter.ProviderNames),
            filter.Keywords?.ToArray(),
            filter.Levels?
                .Select(static value =>
                    ((System.Diagnostics.Tracing.EventLevel)value).ToString())
                .ToArray(),
            NormalizeStrings(filter.UserIds),
            ToHashtables(filter.NamedData),
            ToHashtables(filter.ExcludedNamedData),
            ToInvariantStrings(filter.ExcludedEventIds),
            filter.MinimumRecordIdExclusive,
            filter.MaximumRecordIdExclusive);
    }

    /// <summary>Builds a native Windows Event Log XPath expression.</summary>
    public static string BuildXPath(EventFilter? filter) {
        EventSelection.Ensure(filter, nameof(filter));
        if (filter == null || !filter.HasAny) {
            return "*";
        }
        if (HasExcludedNamedData(filter)) {
            throw new ArgumentException(
                "ExcludedNamedData requires a structured QueryList Suppress clause and cannot be compiled as raw XPath. Use BuildChannelQueryXml or BuildFileQueryXml.",
                nameof(filter));
        }
        if (filter.StartTime.HasValue &&
            filter.EndTime.HasValue &&
            filter.StartTime.Value.ToUniversalTime() > filter.EndTime.Value.ToUniversalTime()) {
            throw new ArgumentException(
                "StartTime must be less than or equal to EndTime.",
                nameof(filter));
        }

        string[]? levels = ToInvariantStrings(filter.Levels);
#pragma warning disable CS0618 // Only the direct use is discouraged.
        return WindowsEventFilterBuilder.BuildWinEventFilter(
            id: ToInvariantStrings(filter.EventIds),
            eventRecordId: ToInvariantStrings(filter.RecordIds),
            startTime: filter.StartTime,
            endTime: filter.EndTime,
            data: NormalizeLiterals(filter.Data),
            providerName: NormalizeStrings(filter.ProviderNames),
            keywords: filter.Keywords?.ToArray(),
            level: levels,
            userId: NormalizeStrings(filter.UserIds),
            namedDataFilter: ToHashtables(filter.NamedData),
            namedDataExcludeFilter: ToHashtables(filter.ExcludedNamedData),
            excludeId: ToInvariantStrings(filter.ExcludedEventIds),
            xpathOnly: true,
            minimumEventRecordIdExclusive: filter.MinimumRecordIdExclusive,
            maximumEventRecordIdExclusive: filter.MaximumRecordIdExclusive);
#pragma warning restore CS0618
    }

    /// <summary>Adds an original-channel predicate for records read from a collector log such as ForwardedEvents.</summary>
    public static string AddOriginalChannelPredicate(string xpath, string originalChannel) {
        if (string.IsNullOrWhiteSpace(originalChannel)) {
            throw new ArgumentException("Original channel cannot be empty.", nameof(originalChannel));
        }
        string channelLiteral = WindowsEventFilterBuilder.FormatXPathStringLiteral(
            originalChannel.Trim(),
            nameof(originalChannel));
        if (xpath == "*") {
            return $"*[System[Channel={channelLiteral}]]";
        }
        if (string.IsNullOrWhiteSpace(xpath) || xpath.IndexOf("<QueryList", StringComparison.OrdinalIgnoreCase) >= 0) {
            throw new ArgumentException("The filter must be a native XPath expression.", nameof(xpath));
        }
        return $"(*[System[Channel={channelLiteral}]]) and ({xpath})";
    }

    /// <summary>Adds the saved position of a checkpoint to an expression that is already complete.</summary>
    internal static string AddMinimumRecordId(string xpath, long? minimumExclusive) => minimumExclusive is not { } minimum
        ? xpath
        : $"({xpath}) and (*[System[EventRecordID>{minimum.ToString(CultureInfo.InvariantCulture)}]])";

    /// <summary>
    /// Builds a structured XML query that can select and suppress records across several channels.
    /// </summary>
    public static string BuildChannelQueryXml(
        IEnumerable<string> logNames,
        EventFilter? select = null,
        EventFilter? suppress = null) {

        return BuildQueryXml(
            logNames,
            filePaths: false,
            select,
            NormalizeSuppression(suppress));
    }

    /// <summary>
    /// Builds a structured channel query with several suppression expressions.
    /// Multiple suppressions are combined as a union, which permits an equivalent
    /// partitioned suppression filter to exceed the native per-XPath expression limit.
    /// </summary>
    public static string BuildChannelQueryXmlWithSuppressions(
        IEnumerable<string> logNames,
        EventFilter? select,
        IEnumerable<EventFilter> suppressions) {

        return BuildQueryXml(
            logNames,
            filePaths: false,
            select,
            NormalizeSuppressions(suppressions));
    }

    /// <summary>
    /// Builds one structured channel query whose Select clauses are a native
    /// union. This preserves one-record delivery when a logical filter is
    /// partitioned across several overlapping XPath expressions.
    /// </summary>
    public static string BuildChannelUnionQueryXml(
        IEnumerable<string> logNames,
        IEnumerable<EventFilter> selects,
        IEnumerable<EventFilter>? suppressions = null) {

        return BuildUnionQueryXml(
            logNames,
            filePaths: false,
            selects,
            suppressions);
    }

    /// <summary>
    /// Builds one structured offline-file query whose Select clauses are a native union.
    /// </summary>
    public static string BuildFileUnionQueryXml(
        IEnumerable<string> paths,
        IEnumerable<EventFilter> selects,
        IEnumerable<EventFilter>? suppressions = null) {

        return BuildUnionQueryXml(
            paths,
            filePaths: true,
            selects,
            suppressions);
    }

    private static string BuildUnionQueryXml(
        IEnumerable<string> sources,
        bool filePaths,
        IEnumerable<EventFilter> selects,
        IEnumerable<EventFilter>? suppressions) {

        if (selects == null) {
            throw new ArgumentNullException(
                nameof(selects));
        }
        EventFilter[] selectFilters =
            selects
                .Where(static filter => filter != null)
                .ToArray();
        if (selectFilters.Length == 0) {
            throw new ArgumentException(
                "At least one selection filter is required.",
                nameof(selects));
        }
        string[] shared = BuildSuppressXPaths(suppressions ?? Array.Empty<EventFilter>());
        // A Suppress applies to its whole Query element, so only filters that leave out the same events share one.
        // Windows returns an event once, also when several Query elements select it.
        var clauses = new List<QueryClauses>();
        var known = new Dictionary<string, QueryClauses>(StringComparer.Ordinal);
        foreach (EventFilter select in selectFilters) {
            string[] suppressXPaths = shared
                .Concat(BuildSuppressXPaths(EventFilterPartitioner.PartitionNamedDataSuppression(
                    CreateExcludedNamedDataSuppression(select))))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
            string key = string.Join("\n", suppressXPaths);
            if (!known.TryGetValue(key, out QueryClauses? group)) {
                group = new QueryClauses(suppressXPaths);
                known.Add(key, group);
                clauses.Add(group);
            }
            group.Add(BuildXPath(WithoutExcludedNamedData(select)));
        }
        return BuildQueryXmlCore(
            NormalizeSources(sources, filePaths),
            filePaths,
            clauses);
    }

    private static string[] BuildSuppressXPaths(IEnumerable<EventFilter> suppressions) =>
        NormalizeSuppressions(suppressions)
            .Select(BuildXPath)
            .Where(static xpath => xpath != "*")
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    /// <summary>Content of one Query element: the events it selects and the ones it leaves out of them.</summary>
    private sealed class QueryClauses {
        private readonly HashSet<string> _known = new(StringComparer.Ordinal);
        private readonly List<string> _selects = new();

        internal QueryClauses(IReadOnlyList<string> suppressions, params string[] selects) {
            Suppressions = suppressions;
            foreach (string select in selects) { Add(select); }
        }

        internal void Add(string select) {
            if (_known.Add(select)) { _selects.Add(select); }
        }

        internal IReadOnlyList<string> Selects => _selects;
        internal IReadOnlyList<string> Suppressions { get; }
    }

    /// <summary>
    /// Builds a structured XML query that can select and suppress records across several event-log files.
    /// </summary>
    public static string BuildFileQueryXml(
        IEnumerable<string> paths,
        EventFilter? select = null,
        EventFilter? suppress = null) {

        return BuildQueryXml(
            paths,
            filePaths: true,
            select,
            NormalizeSuppression(suppress));
    }

    /// <summary>
    /// Builds a structured file query with several suppression expressions.
    /// Multiple suppressions are combined as a union.
    /// </summary>
    public static string BuildFileQueryXmlWithSuppressions(
        IEnumerable<string> paths,
        EventFilter? select,
        IEnumerable<EventFilter> suppressions) {

        return BuildQueryXml(
            paths,
            filePaths: true,
            select,
            NormalizeSuppressions(suppressions));
    }

    private static string BuildQueryXml(
        IEnumerable<string> sources,
        bool filePaths,
        EventFilter? select,
        IReadOnlyList<EventFilter> suppressions) {

        if (sources == null) {
            throw new ArgumentNullException(nameof(sources));
        }
        string[] normalizedSources =
            NormalizeSources(
                sources,
                filePaths);

        EventFilter? namedDataSuppression =
            CreateExcludedNamedDataSuppression(select);
        EventFilter? normalizedSelect =
            WithoutExcludedNamedData(select);
        var combinedSuppressions =
            new List<EventFilter>(suppressions);
        if (namedDataSuppression != null) {
            combinedSuppressions.Add(
                namedDataSuppression);
        }
        return BuildQueryXmlCore(
            normalizedSources,
            filePaths,
            new[] {
                new QueryClauses(
                    BuildSuppressXPaths(combinedSuppressions),
                    BuildXPath(normalizedSelect))
            });
    }

    private static string BuildQueryXmlCore(
        IReadOnlyList<string> normalizedSources,
        bool filePaths,
        IReadOnlyList<QueryClauses> clauses) {

        var builder = new StringBuilder();
        var settings = new XmlWriterSettings {
            OmitXmlDeclaration = true,
            Indent = false,
            NewLineHandling = NewLineHandling.None
        };
        using (XmlWriter writer = XmlWriter.Create(builder, settings)) {
            writer.WriteStartElement("QueryList");
            int id = 0;
            foreach (string normalizedSource in normalizedSources) {
                string source = filePaths
                    ? EventLogStructuredQueryParser
                        .CreateFileSourceIdentity(
                            normalizedSource)
                    : normalizedSource;
                foreach (QueryClauses query in clauses) {
                    writer.WriteStartElement("Query");
                    writer.WriteAttributeString(
                        "Id",
                        id++.ToString(CultureInfo.InvariantCulture));
                    writer.WriteAttributeString("Path", source);
                    foreach (string selectXPath in query.Selects) {
                        writer.WriteStartElement("Select");
                        writer.WriteAttributeString("Path", source);
                        writer.WriteString(selectXPath);
                        writer.WriteEndElement();
                    }
                    foreach (string suppressXPath in query.Suppressions) {
                        writer.WriteStartElement("Suppress");
                        writer.WriteAttributeString("Path", source);
                        writer.WriteString(suppressXPath);
                        writer.WriteEndElement();
                    }
                    writer.WriteEndElement();
                }
            }
            writer.WriteEndElement();
        }
        return builder.ToString();
    }

    private static string[] NormalizeSources(
        IEnumerable<string> sources,
        bool filePaths) {

        if (sources == null) {
            throw new ArgumentNullException(
                nameof(sources));
        }
        string[] normalizedSources = sources
            .Select(source =>
                source?.Trim() ?? string.Empty)
            .Where(static source =>
                source.Length > 0)
            .Distinct(
                filePaths ? FileSystemPathIdentity.Comparer : StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalizedSources.Length == 0) {
            throw new ArgumentException(
                "At least one event source is required.",
                nameof(sources));
        }
        return normalizedSources;
    }

    private static IReadOnlyList<EventFilter> NormalizeSuppression(EventFilter? suppress) {
        EventSelection.Ensure(suppress, nameof(suppress));
        return suppress?.HasAny == true ? new[] { suppress } : Array.Empty<EventFilter>();
    }

    private static IReadOnlyList<EventFilter> NormalizeSuppressions(
        IEnumerable<EventFilter> suppressions) {

        if (suppressions == null) {
            throw new ArgumentNullException(nameof(suppressions));
        }
        EventFilter[] given = suppressions.Where(static filter => filter != null).ToArray();
        foreach (EventFilter filter in given) {
            EventSelection.Ensure(filter, nameof(suppressions));
        }
        EventFilter[] normalized = given.Where(static filter => filter.HasAny).ToArray();
        if (normalized.Any(HasExcludedNamedData)) {
            throw new ArgumentException(
                "A suppression filter cannot itself contain ExcludedNamedData. Put excluded named values on the select filter so they can be translated into a positive Suppress clause.",
                nameof(suppressions));
        }
        if (normalized.Any(static filter =>
                CountExpressions(filter) > MaximumXPathExpressions)) {
            throw new ArgumentException(
                $"Every suppression partition must fit within {MaximumXPathExpressions} native XPath expressions.",
                nameof(suppressions));
        }
        return normalized;
    }

    internal static bool HasExcludedNamedData(
        EventFilter? filter) {

        return (filter?.ExcludedNamedData?.Count ?? 0) > 0;
    }

    /// <summary>
    /// Separates named-data exclusions from a typed selection filter.
    /// Windows represents the exclusions as a positive QueryList Suppress
    /// filter because raw XPath inequality drops events where the field is absent.
    /// </summary>
    /// <param name="filter">Typed source filter.</param>
    /// <param name="select">Equivalent selection filter without named-data exclusions.</param>
    /// <param name="suppress">Positive named-data filter to emit as a Suppress clause, or null.</param>
    public static void SplitNamedDataExclusions(
        EventFilter? filter,
        out EventFilter? select,
        out EventFilter? suppress) {

        suppress =
            CreateExcludedNamedDataSuppression(
                filter);
        select =
            WithoutExcludedNamedData(
                filter);
    }

    internal static EventFilter? CreateExcludedNamedDataSuppression(
        EventFilter? filter) {

        return HasExcludedNamedData(filter)
            ? new EventFilter {
                NamedData = filter!.ExcludedNamedData
            }
            : null;
    }

    internal static EventFilter? WithoutExcludedNamedData(
        EventFilter? source) {

        if (source == null ||
            !HasExcludedNamedData(source)) {
            return source;
        }
        return new EventFilter {
            EventIds = source.EventIds,
            RecordIds = source.RecordIds,
            MinimumRecordIdExclusive =
                source.MinimumRecordIdExclusive,
            MaximumRecordIdExclusive =
                source.MaximumRecordIdExclusive,
            ProviderNames = source.ProviderNames,
            Levels = source.Levels,
            Keywords = source.Keywords,
            StartTime = source.StartTime,
            EndTime = source.EndTime,
            UserIds = source.UserIds,
            Data = source.Data,
            NamedData = source.NamedData,
            ExcludedEventIds = source.ExcludedEventIds
        };
    }

    private static string[]? ToInvariantStrings<T>(
        IReadOnlyList<T>? values) where T : struct, IFormattable {

        return values?.Count > 0
            ? values.Select(static value =>
                value.ToString(null, CultureInfo.InvariantCulture)).ToArray()
            : null;
    }

    internal static string[]? NormalizeStrings(
        IReadOnlyList<string>? values) {

        if (values == null || values.Count == 0) {
            return null;
        }
        string[] normalized = values
            .Select(static value => value?.Trim() ?? string.Empty)
            .Where(static value => value.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return normalized.Length == 0 ? null : normalized;
    }

    internal static string[]? NormalizeLiterals(
        IReadOnlyList<string>? values) {

        if (values == null || values.Count == 0) {
            return null;
        }
        return values
            .Select(static value => value ?? string.Empty)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static Hashtable[]? ToHashtables(
        IReadOnlyDictionary<string, IReadOnlyList<string>>? values) {

        if (values == null || values.Count == 0) {
            return null;
        }
        var table = new Hashtable(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, IReadOnlyList<string>> entry in values) {
            table[entry.Key] = entry.Value?.ToArray() ?? Array.Empty<string>();
        }
        return new[] { table };
    }
}

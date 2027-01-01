using System.Xml.Linq;

namespace EventViewerX;

/// <summary>Resolves high-level event sources and builds one native, bounded query batch.</summary>
public static class EventQueryPlanner {
    /// <summary>Resolves and explains every source and native partition without reading events.</summary>
    public static EventQueryExplanation Explain(EventQueryDefinition definition,
        CancellationToken cancellationToken = default) => Explain(CreateBatch(definition, cancellationToken));

    /// <summary>Explains an already resolved batch and any managed stages supplied by its consumer.</summary>
    public static EventQueryExplanation Explain(EventLogBatchQuery batch,
        IEnumerable<string>? managedStages = null, long candidateLimit = 0, long? resultLimit = null) {
        if (batch == null) {
            throw new ArgumentNullException(nameof(batch));
        }
        if (candidateLimit < 0 || resultLimit < 0) {
            throw new ArgumentOutOfRangeException(candidateLimit < 0 ? nameof(candidateLimit) : nameof(resultLimit));
        }
        return new EventQueryExplanation(batch, (managedStages ?? Array.Empty<string>()).ToArray(),
            candidateLimit: candidateLimit, resultLimit: resultLimit);
    }

    /// <summary>Builds a reusable native query batch from a high-level definition.</summary>
    public static EventLogBatchQuery CreateBatch(
        EventQueryDefinition definition,
        CancellationToken cancellationToken = default) {

        if (definition == null) {
            throw new ArgumentNullException(nameof(definition));
        }
        EventLogQueryOptions options = definition.Options ??
            throw new ArgumentException("Options cannot be null.", nameof(definition));
        EventSelection.Ensure(definition.Filter, nameof(definition));
        EventSelection.Ensure(definition.Suppress, nameof(definition));
        EventSelection.EnsureNames(definition.LogNames, nameof(definition.LogNames), nameof(definition));
        EventSelection.EnsureNames(definition.Paths, nameof(definition.Paths), nameof(definition));
        EventSelection.EnsureNames(definition.ProviderNames, nameof(definition.ProviderNames), nameof(definition));
        bool structuredQueryUsesFiles = ValidateSource(definition);
        options = EventLogQueryFactory.SnapshotAndValidate(options);
        ValidateCredentialTargets(
            definition,
            options,
            structuredQueryUsesFiles);
        if (definition.Filter?.HasAny == true && !string.IsNullOrWhiteSpace(definition.FilterXPath)) {
            throw new ArgumentException("Filter and FilterXPath cannot be combined.", nameof(definition));
        }

        if (HasValues(definition.ProviderNames) && definition.Filter?.ProviderNames is { Count: > 0 } filtered &&
            !new HashSet<string>(definition.ProviderNames!.Select(static name => name.Trim()), StringComparer.OrdinalIgnoreCase).SetEquals(filtered.Select(static name => name.Trim()))) {
            throw new ArgumentException(
                "ProviderNames already selects the providers, so Filter.ProviderNames must be empty or name the same ones.",
                nameof(definition));
        }

        EventLogBatchQuery batch;
        if (HasValues(definition.LogNames)) {
            batch = CreateChannelBatch(definition, options, cancellationToken);
        } else if (HasValues(definition.ProviderNames)) {
            batch = CreateProviderBatch(definition, options, cancellationToken);
        } else if (HasValues(definition.Paths)) {
            batch = CreateFileBatch(definition, options);
        } else {
            batch = CreateStructuredBatch(definition, options);
        }
        ValidateBookmarkFanOut(batch, options);
        return batch;
    }

    private static EventLogBatchQuery CreateChannelBatch(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        CancellationToken cancellationToken) {

        return ForEachMachine(definition, options, cancellationToken, machine => ResolveChannels(definition, options, machine, cancellationToken));
    }

    private static Func<IEnumerable<EventLogBatchQuery>> ResolveChannels(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        string? machine,
        CancellationToken cancellationToken) {

        var catalog = CreateCatalogQuery(machine, options);
        string[] channels = EventLogCatalog.GetChannelNames(
                catalog,
                definition.LogNames,
                definition.IncludeAnalyticAndDebugChannels,
                cancellationToken)
            .ToArray();
        if (channels.Length == 0) {
            throw new ArgumentException($"No event log matches '{string.Join("', '", definition.LogNames!)}'.", nameof(definition));
        }
        channels = EventLogCatalog.WithMissingNames(channels, definition.LogNames!);
        EventFilter filter = ResolveProviderPatterns(
            definition.Filter,
            catalog,
            cancellationToken);
        EventFilter? suppress = definition.Suppress?.HasAny == true
            ? ResolveProviderPatterns(definition.Suppress, catalog, cancellationToken, optional: true)
            : null;
        return () => BuildChannels(definition, options, machine, channels, filter, suppress);
    }

    private static IEnumerable<EventLogBatchQuery> BuildChannels(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        string? machine,
        string[] channels,
        EventFilter filter,
        EventFilter? suppress) {

        var batches = new List<EventLogBatchQuery>();
        if (suppress != null) {
            if (channels.Contains(ForwardedEventsQuerySafety.ChannelName, StringComparer.OrdinalIgnoreCase)) {
                batches.Add(EventLogQueryFactory.ForForwardedEvents(machine, filter, suppress, CopyOptions(options, machine)));
                channels = channels.Where(static name => !string.Equals(name, ForwardedEventsQuerySafety.ChannelName, StringComparison.OrdinalIgnoreCase)).ToArray();
                if (channels.Length == 0) { return batches; }
            }
            IReadOnlyList<EventFilter> suppressions = EventFilterPartitioner.Partition(suppress);
            foreach (EventFilter part in EventFilterPartitioner.Partition(filter)) {
                batches.Add(CreateStructuredBatch(new EventQueryDefinition {
                    QueryXml = EventFilterCompiler.BuildChannelQueryXmlWithSuppressions(channels, part, suppressions),
                    MachineNames = new[] { machine },
                    TolerateQueryErrors = definition.TolerateQueryErrors
                }, options));
            }
            return batches;
        }
        EventLogQueryOptions targetOptions = CopyOptions(options, machine);
        batches.Add(string.IsNullOrWhiteSpace(definition.FilterXPath)
            ? EventLogQueryFactory.ForChannels(channels, new[] { machine }, filter, targetOptions)
            : CreateRawChannelBatch(channels, machine, definition.FilterXPath!, targetOptions));
        return batches;
    }

    private static EventLogBatchQuery CreateProviderBatch(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        CancellationToken cancellationToken) {

        return ForEachMachine(definition, options, cancellationToken, machine => ResolveProviders(definition, options, machine, cancellationToken));
    }

    private static Func<IEnumerable<EventLogBatchQuery>> ResolveProviders(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        string? machine,
        CancellationToken cancellationToken) {

        var catalog = CreateCatalogQuery(machine, options);
        string[] providers = EventLogCatalog.GetProviderNames(
                catalog,
                definition.ProviderNames,
                cancellationToken)
            .ToArray();
        if (providers.Length == 0) {
            throw new ArgumentException($"No registered event provider matches {string.Join(", ", definition.ProviderNames!)}.", nameof(definition));
        }
        string[] channels = EventLogCatalog.ResolveProviderChannels(
                catalog,
                providers,
                cancellationToken)
            .ToArray();
        if (channels.Length == 0) {
            throw new ArgumentException("The matching providers are not linked to any event channels.", nameof(definition));
        }
        // Windows reads analytic and debug logs only from the oldest event. When there is no other log, the error says so.
        if (!options.Oldest && !definition.IncludeAnalyticAndDebugChannels &&
            EventLogCatalog.WithoutAnalyticAndDebug(catalog, channels, cancellationToken) is { Count: > 0 } readable) {
            channels = readable.ToArray();
        }
        if (!string.IsNullOrWhiteSpace(definition.FilterXPath)) {
            string queryXml = BuildProviderQueryXml(channels, providers, NormalizeXPath(definition.FilterXPath!));
            return () => new[] { CreateStructuredBatch(new EventQueryDefinition {
                QueryXml = queryXml,
                MachineNames = new[] { machine },
                TolerateQueryErrors = definition.TolerateQueryErrors
            }, options) };
        }
        EventFilter filter = definition.Filter?.Clone() ?? new EventFilter();
        filter.ProviderNames = providers;
        EventLogQueryOptions targetOptions = CopyOptions(options, machine);
        return () => new[] { EventLogQueryFactory.ForChannels(
            channels,
            new[] { machine },
            filter,
            targetOptions) };
    }

    /// <summary>
    /// The expression stays as it was written, whatever its form. The events of other providers are suppressed, which is the same as
    /// a second condition.
    /// </summary>
    private static string BuildProviderQueryXml(string[] channels, string[] providers, string xpath) {
        // Windows accepts a limited number of conditions in one expression.
        const int providersInExpression = 10;
        var queries = new List<XElement>();
        for (int start = 0; start < providers.Length; start += providersInExpression) {
            string others = "*[System[Provider[" + string.Join(" and ", providers.Skip(start).Take(providersInExpression)
                .Select(static name => "@Name!=" + WindowsEventFilterBuilder.FormatXPathStringLiteral(name, nameof(EventQueryDefinition.ProviderNames)))) + "]]]";
            queries.AddRange(channels.Select((channel, index) => new XElement("Query",
                new XAttribute("Id", queries.Count + index), new XAttribute("Path", channel),
                new XElement("Select", new XAttribute("Path", channel), xpath),
                new XElement("Suppress", new XAttribute("Path", channel), others))).ToArray());
        }
        return new XElement("QueryList", queries).ToString(SaveOptions.DisableFormatting);
    }

    /// <summary>
    /// Names are looked up on each computer before its events are read. With ContinueOnError, a computer that can't be
    /// asked is reported like one that can't be read, and the others go on. A wrong option or filter is always an error.
    /// </summary>
    private static EventLogBatchQuery ForEachMachine(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        CancellationToken cancellationToken,
        Func<string?, Func<IEnumerable<EventLogBatchQuery>>> resolve) {

        var batches = new List<EventLogBatchQuery>();
        foreach (string? machine in NormalizeMachines(definition.MachineNames)) {
            cancellationToken.ThrowIfCancellationRequested();
            _ = EventLogCatalog.SnapshotAndValidate(CreateCatalogQuery(machine, options));
            Func<IEnumerable<EventLogBatchQuery>> build;
            try {
                build = resolve(machine);
            } catch (Exception exception) when (options.ContinueOnError && exception is not OperationCanceledException) {
                options.FailureHandler?.Invoke(new EventLogQueryFailure(
                    string.Join(", ", definition.LogNames ?? definition.ProviderNames!), machine, exception));
                continue;
            }
            batches.AddRange(build());
        }
        return batches.Count == 0 ? EventLogBatchQuery.CreateEmpty(options) : Combine(batches);
    }

    private static EventLogBatchQuery CreateFileBatch(
        EventQueryDefinition definition,
        EventLogQueryOptions options) {

        string[] paths = ExpandFilePaths(definition.Paths!);
        if (paths.Length == 0) {
            throw new FileNotFoundException("The supplied event-log paths did not match any files.");
        }
        return string.IsNullOrWhiteSpace(definition.FilterXPath)
            ? EventLogQueryFactory.ForFiles(paths, definition.Filter, CopyOptions(options, null))
            : CreateRawFileBatch(paths, definition.FilterXPath!, CopyOptions(options, null));
    }

    private static EventLogBatchQuery CreateStructuredBatch(
        EventQueryDefinition definition,
        EventLogQueryOptions options) {

        string queryXml = definition.QueryXml!.Trim();
        var queries = NormalizeMachines(definition.MachineNames)
            .Select(machine => Configure(
                new EventLogStructuredQuery(queryXml) {
                    SourceKind = EventLogQuerySourceKind.Auto,
                    MachineName = EventLogTarget.IsLocalMachine(machine) ? null : machine,
                    TolerateQueryErrors = definition.TolerateQueryErrors
                },
                CopyOptions(options, machine)))
            .ToArray();
        return Finalize(EventLogBatchQuery.ForStructured(queries), options);
    }

    private static EventLogBatchQuery CreateRawChannelBatch(
        IEnumerable<string> channels,
        string? machine,
        string xpath,
        EventLogQueryOptions options) {

        string normalizedXPath = NormalizeXPath(xpath);
        EventLogChannelQuery[] queries = channels.Select(channel => Configure(
            new EventLogChannelQuery(channel) {
                MachineName = EventLogTarget.IsLocalMachine(machine) ? null : machine,
                Credential = EventLogTarget.IsLocalMachine(machine) ? null : options.Credential,
                Authentication = options.Authentication,
                XPath = normalizedXPath
            },
            options)).ToArray();
        return Finalize(EventLogBatchQuery.ForChannels(queries), options);
    }

    private static EventLogBatchQuery CreateRawFileBatch(
        IEnumerable<string> paths,
        string xpath,
        EventLogQueryOptions options) {

        if (options.Credential != null) {
            throw new ArgumentException("Offline file queries cannot use credentials.", nameof(options));
        }
        string normalizedXPath = NormalizeXPath(xpath);
        EventLogFileQuery[] queries = paths.Select(path => Configure(
            new EventLogFileQuery(path) { XPath = normalizedXPath },
            options)).ToArray();
        return Finalize(EventLogBatchQuery.ForFiles(queries), options);
    }

    private static EventLogBatchQuery Combine(IReadOnlyList<EventLogBatchQuery> batches) {
        if (batches.Count == 1) {
            return batches[0];
        }
        return EventLogBatchConsolidator.Consolidate(EventLogBatchQuery.Combine(batches));
    }

    private static EventLogBatchQuery Finalize(EventLogBatchQuery batch, EventLogQueryOptions options) {
        batch.MaxEvents = options.MaxEvents;
        batch.MaxConcurrency = options.MaxConcurrency;
        batch.ContinueOnError = options.ContinueOnError;
        batch.FailureHandler = options.FailureHandler;
        return EventLogBatchConsolidator.Consolidate(batch);
    }

    private static EventLogChannelQuery Configure(EventLogChannelQuery query, EventLogQueryOptions options) {
        query.Oldest = options.Oldest;
        query.ReadMode = options.ReadMode;
        query.MessageCulture = options.MessageCulture;
        query.RemoteMessageText = options.RemoteMessageText;
        query.MessageFile = options.MessageFile;
        query.FallbackMessageCulture = options.FallbackMessageCulture;
        query.MaxEvents = options.MaxEvents;
        query.IncludeBookmark = options.IncludeBookmark;
        query.BookmarkXml = options.BookmarkXml;
        query.BookmarkOffset = options.BookmarkOffset;
        query.StrictBookmark = options.StrictBookmark;
        query.RemoteConnectionTimeoutMilliseconds = options.RemoteConnectionTimeoutMilliseconds;
        query.RemoteReadTimeoutMilliseconds = options.RemoteReadTimeoutMilliseconds;
        query.BufferCapacity = options.BufferCapacity;
        query.RpcEndpointPort = options.RpcEndpointPort;
        return query;
    }

    private static EventLogFileQuery Configure(EventLogFileQuery query, EventLogQueryOptions options) {
        query.Oldest = options.Oldest;
        query.ReadMode = options.ReadMode;
        query.MessageCulture = options.MessageCulture;
        query.MessageFile = options.MessageFile;
        query.FallbackMessageCulture = options.FallbackMessageCulture;
        query.MaxEvents = options.MaxEvents;
        query.IncludeBookmark = options.IncludeBookmark;
        query.BookmarkXml = options.BookmarkXml;
        query.BookmarkOffset = options.BookmarkOffset;
        query.StrictBookmark = options.StrictBookmark;
        return query;
    }

    private static EventLogStructuredQuery Configure(EventLogStructuredQuery query, EventLogQueryOptions options) {
        query.Credential = EventLogTarget.IsLocalMachine(query.MachineName) ? null : options.Credential;
        query.Authentication = options.Authentication;
        query.Oldest = options.Oldest;
        query.ReadMode = options.ReadMode;
        query.MessageCulture = options.MessageCulture;
        query.RemoteMessageText = options.RemoteMessageText;
        query.MessageFile = options.MessageFile;
        query.FallbackMessageCulture = options.FallbackMessageCulture;
        query.MaxEvents = options.MaxEvents;
        query.IncludeBookmark = options.IncludeBookmark;
        query.BookmarkXml = options.BookmarkXml;
        query.BookmarkOffset = options.BookmarkOffset;
        query.StrictBookmark = options.StrictBookmark;
        query.RemoteConnectionTimeoutMilliseconds = options.RemoteConnectionTimeoutMilliseconds;
        query.RemoteReadTimeoutMilliseconds = options.RemoteReadTimeoutMilliseconds;
        query.BufferCapacity = options.BufferCapacity;
        query.RpcEndpointPort = options.RpcEndpointPort;
        return query;
    }

    private static EventLogCatalogQuery CreateCatalogQuery(string? machine, EventLogQueryOptions options) {
        return new EventLogCatalogQuery {
            MachineName = EventLogTarget.IsLocalMachine(machine) ? null : machine,
            Credential = EventLogTarget.IsLocalMachine(machine) ? null : options.Credential,
            Authentication = options.Authentication,
            ConnectionTimeoutMilliseconds = options.RemoteConnectionTimeoutMilliseconds,
            Culture = options.MessageCulture
        };
    }

    private static EventLogQueryOptions CopyOptions(EventLogQueryOptions options, string? machine) {
        return new EventLogQueryOptions {
            Oldest = options.Oldest,
            ReadMode = options.ReadMode,
            MessageCulture = options.MessageCulture,
            RemoteMessageText = options.RemoteMessageText,
            MessageFile = options.MessageFile,
            FallbackMessageCulture = options.FallbackMessageCulture,
            MaxEvents = options.MaxEvents,
            MaxEventsScanned = options.MaxEventsScanned,
            IncludeBookmark = options.IncludeBookmark,
            BookmarkXml = options.BookmarkXml,
            BookmarkOffset = options.BookmarkOffset,
            StrictBookmark = options.StrictBookmark,
            Credential = EventLogTarget.IsLocalMachine(machine) ? null : options.Credential,
            Authentication = options.Authentication,
            RemoteConnectionTimeoutMilliseconds = options.RemoteConnectionTimeoutMilliseconds,
            RemoteReadTimeoutMilliseconds = options.RemoteReadTimeoutMilliseconds,
            BufferCapacity = options.BufferCapacity,
            RpcEndpointPort = options.RpcEndpointPort,
            MaxConcurrency = options.MaxConcurrency,
            ContinueOnError = options.ContinueOnError,
            FailureHandler = options.FailureHandler
        };
    }

    private static EventFilter ResolveProviderPatterns(
        EventFilter? source,
        EventLogCatalogQuery catalog,
        CancellationToken cancellationToken,
        bool optional = false) {

        EventFilter filter = source?.Clone() ?? new EventFilter();
        if (filter.ProviderNames?.Any(ContainsWildcard) != true) {
            return filter;
        }
        string[] providers = EventLogCatalog.GetProviderNames(
                catalog,
                filter.ProviderNames,
                cancellationToken)
            .ToArray();
        if (providers.Length == 0) {
            if (optional) {
                // Without a provider the filter would leave out more, not less.
                filter.ProviderNames = new[] { "__EventViewerX_No_Matching_Provider__" };
                return filter;
            }
            throw new ArgumentException(
                "The provider patterns in Filter did not match any registered providers.",
                nameof(source));
        }
        filter.ProviderNames = providers;
        return filter;
    }

    private static bool ContainsWildcard(string value) {
        return value?.IndexOf('*') >= 0 || value?.IndexOf('?') >= 0;
    }

    internal static string[] ExpandFilePaths(IReadOnlyList<string> paths) {
        var output = new HashSet<string>(FileSystemPathIdentity.Comparer);
        foreach (string value in FileSystemPathIdentity.NormalizeUnresolvedPaths(paths)) {
            bool containsWildcard = FileSystemPathIdentity.ContainsWildcard(value);
            if (!containsWildcard) {
                string fullPath = FileSystemPathIdentity.GetFullPath(value);
                if (Directory.Exists(fullPath)) {
                    foreach (string file in Directory.EnumerateFiles(fullPath, "*.evtx", SearchOption.TopDirectoryOnly)) {
                        output.Add(FileSystemPathIdentity.GetFullPath(file));
                    }
                    continue;
                }
                if (!File.Exists(fullPath)) {
                    throw new FileNotFoundException($"Event log file '{fullPath}' was not found.", fullPath);
                }
                output.Add(fullPath);
                continue;
            }
            foreach (string file in ExpandFilePattern(value)) {
                output.Add(file);
            }
        }
        return output.OrderBy(static path => path, FileSystemPathIdentity.Comparer).ToArray();
    }

    private static IEnumerable<string> ExpandFilePattern(string pattern) {
        string root = Path.GetPathRoot(pattern) ?? string.Empty;
        if (FileSystemPathIdentity.ContainsWildcard(root)) {
            throw new ArgumentException(
                "Wildcards are not supported in a path root, UNC server name, or UNC share name.",
                nameof(pattern));
        }
        string remainder = pattern.Substring(root.Length);
        string[] segments = remainder.Split(
            new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar },
            StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) {
            yield break;
        }

        var directories = new HashSet<string>(FileSystemPathIdentity.Comparer) {
            string.IsNullOrEmpty(root)
                ? Directory.GetCurrentDirectory()
                : FileSystemPathIdentity.GetFullPath(root)
        };
        for (int index = 0; index < segments.Length - 1; index++) {
            string segment = segments[index];
            var next = new HashSet<string>(FileSystemPathIdentity.Comparer);
            foreach (string directory in directories) {
                if (FileSystemPathIdentity.ContainsWildcard(segment)) {
                    if (!Directory.Exists(directory)) {
                        continue;
                    }
                    foreach (string match in Directory.EnumerateDirectories(
                                 directory,
                                 segment,
                                 SearchOption.TopDirectoryOnly)) {
                        next.Add(FileSystemPathIdentity.GetFullPath(match));
                    }
                    continue;
                }

                string candidate = FileSystemPathIdentity.GetFullPath(
                    Path.Combine(directory, segment));
                if (Directory.Exists(candidate)) {
                    next.Add(candidate);
                }
            }
            directories = next;
            if (directories.Count == 0) {
                yield break;
            }
        }

        string filePattern = segments[segments.Length - 1];
        foreach (string directory in directories) {
            foreach (string file in Directory.EnumerateFiles(
                         directory,
                         filePattern,
                         SearchOption.TopDirectoryOnly)) {
                yield return FileSystemPathIdentity.GetFullPath(file);
            }
        }
    }

    private static string?[] NormalizeMachines(IReadOnlyList<string?>? machines) {
        return EventLogTarget.NormalizeMachineNames(machines).ToArray();
    }

    private static string NormalizeXPath(string xpath) {
        string normalized = xpath?.Trim() ?? string.Empty;
        if (normalized.Length == 0) {
            throw new ArgumentException("FilterXPath cannot be empty.", nameof(xpath));
        }
        return normalized;
    }

    private static bool ValidateSource(EventQueryDefinition definition) {
        int sourceCount = (HasValues(definition.LogNames) ? 1 : 0) +
                          (HasValues(definition.Paths) ? 1 : 0) +
                          (HasValues(definition.ProviderNames) ? 1 : 0) +
                          (!string.IsNullOrWhiteSpace(definition.QueryXml) ? 1 : 0);
        if (sourceCount != 1) {
            throw new ArgumentException(
                "Exactly one of LogNames, Paths, ProviderNames, or QueryXml must be supplied.",
                nameof(definition));
        }
        if (!string.IsNullOrWhiteSpace(definition.QueryXml) &&
            (definition.Filter?.HasAny == true || !string.IsNullOrWhiteSpace(definition.FilterXPath))) {
            throw new ArgumentException("QueryXml cannot be combined with Filter or FilterXPath.", nameof(definition));
        }
        bool structuredQueryUsesFiles =
            !string.IsNullOrWhiteSpace(definition.QueryXml) &&
            new EventLogStructuredQuery(definition.QueryXml!)
                .ResolveSources()
                .Any(static source =>
                    source.Kind == EventLogQuerySourceKind.File);
        if ((HasValues(definition.Paths) || structuredQueryUsesFiles) &&
            HasExplicitMachineTargets(definition.MachineNames)) {
            throw new ArgumentException("Offline Paths cannot be combined with MachineNames.", nameof(definition));
        }
        return structuredQueryUsesFiles;
    }

    private static void ValidateCredentialTargets(
        EventQueryDefinition definition,
        EventLogQueryOptions options,
        bool structuredQueryUsesFiles) {

        if (options.Credential == null) {
            return;
        }
        if (HasValues(definition.Paths) ||
            structuredQueryUsesFiles ||
            NormalizeMachines(definition.MachineNames)
                .Any(EventLogTarget.IsLocalMachine)) {
            throw new ArgumentException(
                "Credential can only be used when every query target is a remote computer.",
                nameof(definition));
        }
    }

    private static void ValidateBookmarkFanOut(EventLogBatchQuery batch, EventLogQueryOptions options) {
        if (string.IsNullOrWhiteSpace(options.BookmarkXml)) {
            return;
        }
        int sources = batch.ChannelQueries.Count + batch.FileQueries.Count + batch.StructuredQueries.Count;
        if (sources != 1) {
            throw new ArgumentException("BookmarkXml requires exactly one native query source.", nameof(options));
        }
    }

    private static bool HasValues<T>(IReadOnlyList<T>? values) {
        return values != null && values.Count > 0;
    }

    private static bool HasExplicitMachineTargets(
        IReadOnlyList<string?>? machineNames) {

        return machineNames != null &&
               machineNames.Any(static machine =>
                   !string.IsNullOrWhiteSpace(machine));
    }
}

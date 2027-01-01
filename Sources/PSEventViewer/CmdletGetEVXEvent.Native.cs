using System.Collections;
using System.Net;

namespace PSEventViewer;

public sealed partial class CmdletGetEVXEvent {
    private void ProcessNativeEvents(
        CancellationToken cancellationToken,
        List<object>? results) {

        EventLogBatchQuery batch = CreateNativeBatch();
        EventQueryExecutionInfo? info = ExecutionInfo == null ? null : new EventQueryExecutionInfo();
        if (ExecutionInfo != null) {
            ExecutionInfo.Value = info;
        }
        long delivered = 0;
        bool limitReached = false;
        foreach (EventLogChannelQuery query in batch.ChannelQueries.Where(static query => query.ManagedMaxEventsScanned > 0)) {
            query.ManagedScanLimitReached = () => Volatile.Write(ref limitReached, true);
        }
        try {
            foreach (EventObject eventObject in info == null
                ? EventLogBatchEngine.Read(batch, cancellationToken)
                : EventLogBatchEngine.Read(batch, info, cancellationToken)) {
                cancellationToken.ThrowIfCancellationRequested();
                delivered++;
                ProcessEventResult(eventObject, results, info);
                if (OutputLimitReached) {
                    break;
                }
            }
        } finally {
            if (info != null) {
                info.EventsEmitted = delivered - info.ManagedRejections;
            }
        }
        if (!OutputLimitReached && MaxEventsScanned > 0 && (delivered >= MaxEventsScanned || Volatile.Read(ref limitReached))) {
            if (info != null) { info.ScanLimitReached = true; }
            WarnAboutScanLimit();
        }
    }

    private EventLogBatchQuery CreateNativeBatch() {
        if (!RequiresSpecializedBatch()) {
            return CreatePlannerBatch();
        }
        switch (ParameterSetName) {
            case "Channel":
                return CreateChannelBatch(
                    NormalizeRequiredValues(LogName, nameof(LogName)),
                    CreateCommandFilter(),
                    suppress: null,
                    FilterXPath);
            case "Path":
                return CreateFileBatch(
                    ExpandFilePaths(Path, nameof(Path)),
                    CreateCommandFilter(),
                    suppress: null,
                    FilterXPath);
            case "Provider":
                ValidateRawXPathCombination(FilterXPath, CreateCommandFilter());
                return CreateProviderBatch(
                    CreateCommandFilter(),
                    suppress: null);
            case "Hashtable":
                return CreateFilterHashtableBatch();
            case "Xml":
                return CreateStructuredBatch(
                    FilterXml!.OuterXml,
                    EventLogQuerySourceKind.Auto);
            default:
                throw new InvalidOperationException(
                    $"Parameter set '{ParameterSetName}' is not a native query parameter set.");
        }
    }

    private void WarnAboutScanLimit() =>
        WriteWarning($"The limit of {MaxEventsScanned} checked events was reached, so matching events may be missing. Raise -MaxEventsScanned or narrow the query.");

    private bool RequiresSpecializedBatch() {
        return UsesCheckpoint ||
               ParameterSetName == "Hashtable" ||
               (ParameterSetName == "Channel" && ContainsWildcard(ProviderName)) ||
               (ParameterSetName == "Path" &&
                (_resolvedSavedEventReader != null ||
                 ContainsWildcard(
                    ResolveNativeFilter()?.ProviderNames ?? ProviderName)));
    }

    private EventLogBatchQuery CreatePlannerBatch() {
        EventFilter? filter = ParameterSetName == "Xml"
            ? null
            : CreateCommandFilter();
        var definition = new EventQueryDefinition {
            LogNames = ParameterSetName == "Channel"
                ? NormalizeRequiredValues(LogName, nameof(LogName))
                : null,
            ProviderNames = ParameterSetName == "Provider"
                ? NormalizeRequiredValues(
                    ProviderName ?? Array.Empty<string>(),
                    nameof(ProviderName))
                : null,
            Paths = ParameterSetName == "Path"
                ? ExpandFilePaths(Path, nameof(Path))
                : null,
            QueryXml = ParameterSetName == "Xml"
                ? FilterXml!.OuterXml
                : null,
            MachineNames = ParameterSetName == "Path"
                ? null
                : MachineName,
            Filter = filter,
            FilterXPath = FilterXPath,
            IncludeAnalyticAndDebugChannels = Force.IsPresent,
            TolerateQueryErrors = TolerateQueryErrors.IsPresent,
            Options = new EventLogQueryOptions {
                Oldest = EffectiveOldest,
                ReadMode = ReadMode,
                MessageCulture = MessageCulture,
                RemoteMessageText = RemoteMessageText,
                MessageFile = OpenMessageFile(),
                FallbackMessageCulture = FallbackMessageCulture,
                MaxEvents = GetNativeCandidateLimit(),
                MaxEventsScanned = MaxEventsScanned,
                IncludeBookmark = IncludeBookmark.IsPresent,
                BookmarkXml = BookmarkXml,
                BookmarkOffset = BookmarkOffset,
                StrictBookmark = !IgnoreStaleBookmark,
                Credential = Credential?.GetNetworkCredential(),
                Authentication = Authentication,
                RemoteConnectionTimeoutMilliseconds =
                    EffectiveRemoteConnectionTimeoutMilliseconds,
                RemoteReadTimeoutMilliseconds =
                    EffectiveRemoteReadTimeoutMilliseconds,
                BufferCapacity = BufferCapacity > 0
                    ? BufferCapacity
                    : 64,
                MaxConcurrency = DisableParallel.IsPresent
                    ? 1
                    : MaxConcurrency,
                ContinueOnError = ReportsUnreadableLogs,
                FailureHandler = failure => WriteError(EventReadError.ForSource(failure.Exception, "EVXEventQuerySourceFailed", failure.Source, failure.MachineName))
            }
        };
        return EventQueryPlanner.CreateBatch(definition, CancelToken);
    }

    private EventLogBatchQuery CreateFilterHashtableBatch() {
        Hashtable[] hashtables = GetFilterHashtables();
        PowerShellEventFilterBinding[] bindings =
            hashtables
                .Select(PowerShellEventFilterAdapter.Bind)
                .ToArray();
        bool usesFiles =
            bindings.Any(static binding =>
                binding.UsesFiles);
        bool usesRemoteCapableSource =
            bindings.Any(static binding =>
                binding.UsesChannels ||
                binding.ProviderOnly);
        if (usesFiles &&
            !usesRemoteCapableSource &&
            (MachineName?.Any(static machine => !EventLogTarget.IsLocalMachine(machine)) == true ||
             Credential != null)) {
            throw new PSArgumentException(
                "Saved files are read by this computer with your own account, so a FilterHashtable that has only Path accepts no Credential and no other computer in MachineName. Use a network path such as \\\\SRV01\\Logs\\Security.evtx.");
        }

        _findsLogs |= bindings.Any(static binding => binding.ProviderOnly);
        var batches = new List<EventLogBatchQuery>();
        int fileCount = 0;
        foreach (PowerShellEventFilterBinding binding in
                 bindings) {
            if (binding.ProviderOnly) {
                batches.Add(CreateProviderBatch(
                    binding.Select,
                    binding.Suppress));
                continue;
            }
            if (binding.UsesChannels) {
                batches.Add(CreateChannelBatch(
                    binding.LogNames,
                    binding.Select,
                    binding.Suppress,
                    rawXPath: null));
            }
            if (binding.UsesFiles) {
                IReadOnlyList<string> files = ExpandFilePaths(binding.Paths, nameof(FilterHashtable));
                fileCount += files.Count;
                batches.Add(CreateFileBatch(
                    files,
                    binding.Select,
                    binding.Suppress,
                    rawXPath: null,
                    allowManagedProviderFilter:
                        bindings.Length == 1,
                    allowRemoteBatchContext: true));
            }
        }
        // A pattern in one filter decides for all of them, and so do files that are spread over several filters.
        _readsSeveralFiles |= fileCount > 1;
        batches.ForEach(ConfigureBatch);
        EventLogBatchQuery batch = batches.Count == 1
            ? batches[0]
            : EventLogBatchQuery.Combine(batches);
        if (batches.Count > 1) {
            // The filters together return up to MaxEvents. A limit on each of them would keep overlapping filters apart
            // and return an event once per filter.
            foreach (EventLogChannelQuery query in batch.ChannelQueries) { query.MaxEvents = 0; }
            foreach (EventLogFileQuery query in batch.FileQueries) { query.MaxEvents = 0; }
            foreach (EventLogStructuredQuery query in batch.StructuredQueries) { query.MaxEvents = 0; }
        }
        batch = ConsolidateAndValidateBookmarkFanOut(batch);
        ConfigureBatch(batch);
        return batch;
    }

    private Hashtable[] GetFilterHashtables() {
        Hashtable[] hashtables = FilterHashtable?
            .Where(static table => table != null)
            .ToArray() ?? Array.Empty<Hashtable>();
        if (hashtables.Length == 0) {
            throw new PSArgumentException(
                "FilterHashtable requires at least one hashtable.");
        }
        return hashtables;
    }

    private EventLogBatchQuery CreateProviderBatch(
        EventFilter filter,
        EventFilter? suppress) {

        EventFilterCompiler.SplitNamedDataExclusions(
            filter,
            out EventFilter? selectFilter,
            out EventFilter? namedDataSuppression);
        filter = selectFilter!;
        IReadOnlyList<EventFilter> namedDataSuppressions =
            PartitionSuppressions(namedDataSuppression);
        string[] providerPatterns = NormalizeRequiredValues(
            filter.ProviderNames ?? Array.Empty<string>(),
            nameof(ProviderName));
        IReadOnlyList<string?> machines =
            EventLogTarget.NormalizeMachineNames(MachineName);
        ValidateRemoteCredentialTargets(machines);
        var channels = new List<EventLogChannelQuery>();
        var structured = new List<EventLogStructuredQuery>();
        foreach (string? machine in machines) {
            var catalogQuery = new EventLogCatalogQuery {
                MachineName = machine,
                Credential = Credential?.GetNetworkCredential(),
                Authentication = Authentication,
                ConnectionTimeoutMilliseconds =
                    EffectiveRemoteConnectionTimeoutMilliseconds,
                Culture = MessageCulture
            };
            EventProviderCatalogResult[] providers;
            try {
                providers = EventLogCatalog
                    .GetProviders(
                        catalogQuery,
                        providerPatterns,
                        CancelToken)
                    .ToArray();
            } catch (Exception exception) {
                if (!ContinueOnError) {
                    throw;
                }
                WriteError(new ErrorRecord(
                    exception,
                    "EVXProviderDiscoveryFailed",
                    ErrorCategory.ResourceUnavailable,
                    machine));
                continue;
            }
            foreach (EventProviderCatalogResult failure in providers
                         .Where(static result => !result.Success)) {
                if (!ContinueOnError) {
                    throw failure.Exception!;
                }
                WriteError(new ErrorRecord(
                    failure.Exception!,
                    "EVXProviderMetadataFailed",
                    ErrorCategory.ReadError,
                    failure.ProviderName));
            }

            EventProviderMetadataSnapshot[] successful = providers
                .Where(static result => result.Success)
                .Select(static result => result.Provider!)
                .ToArray();
            EventFilter? machineSuppress = suppress;
            if (suppress != null &&
                ContainsWildcard(suppress.ProviderNames)) {
                machineSuppress = ExpandProviderPatterns(
                    suppress,
                    machine,
                    suppressFilter: true);
            }
            IReadOnlyList<EventFilter> suppressions =
                PartitionSuppressions(machineSuppress);
            if (namedDataSuppressions.Count > 0) {
                suppressions = suppressions
                    .Concat(namedDataSuppressions)
                    .ToArray();
            }
            string[] linkedLogs = successful
                .SelectMany(static provider => provider.LogLinks)
                .Select(static link => link.LogName)
                .Where(static log => !string.IsNullOrWhiteSpace(log))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
            var readableLogs = new HashSet<string>(linkedLogs, StringComparer.OrdinalIgnoreCase);
            // Windows reads analytic and debug logs only from the oldest event, and a pattern needs Force for them.
            // When there is no other log, the error says so.
            string[] exactLogs = !EffectiveOldest
                ? Array.Empty<string>()
                : successful
                    .Where(provider => providerPatterns.Contains(provider.Name, StringComparer.OrdinalIgnoreCase))
                    .SelectMany(static provider => provider.LogLinks)
                    .Select(static link => link.LogName)
                    .ToArray();
            string[] otherLogs = linkedLogs.Except(exactLogs, StringComparer.OrdinalIgnoreCase).ToArray();
            if (!Force.IsPresent && otherLogs.Length > 0) {
                string[] readable = exactLogs
                    .Concat(EventLogCatalog.WithoutAnalyticAndDebug(catalogQuery, otherLogs, CancelToken))
                    .ToArray();
                if (readable.Length > 0) {
                    readableLogs.IntersectWith(readable);
                }
            }
            foreach (IGrouping<string, EventProviderMetadataSnapshot> group in
                     successful
                         .SelectMany(
                             provider => provider.LogLinks,
                             static (provider, link) => new {
                                 Provider = provider,
                                 Link = link
                             })
                         .Where(static item =>
                             !string.IsNullOrWhiteSpace(item.Link.LogName))
                         .GroupBy(
                             static item => item.Link.LogName,
                             static item => item.Provider,
                             StringComparer.OrdinalIgnoreCase)) {
                if (!readableLogs.Contains(group.Key)) {
                    continue;
                }
                EventFilter sourceFilter = WithProviders(
                    CopyFilterWithCheckpoint(
                        filter,
                        machine,
                        group.Key),
                    group
                        .Select(static provider => provider.Name)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray());
                IReadOnlyList<EventFilter> partitions =
                    EventFilterPartitioner.Partition(
                        sourceFilter);
                string[] partitionQueries =
                    suppressions.Count == 0
                        ? partitions
                            .Select(
                                EventFilterCompiler
                                    .BuildXPath)
                            .ToArray()
                        : partitions
                            .Select(partition =>
                                EventFilterCompiler
                                    .BuildChannelQueryXmlWithSuppressions(
                                        new[] {
                                            group.Key
                                        },
                                        partition,
                                        suppressions))
                            .ToArray();
                string? batchSourceIdentity =
                    CreateBatchSourceIdentity(
                        partitionQueries);
                foreach (string partitionQuery in
                         partitionQueries) {
                    if (suppressions.Count == 0) {
                        channels.Add(CreateChannelQuery(
                            group.Key,
                            machine,
                            partitionQuery,
                            batchSourceIdentity));
                    } else {
                        structured.Add(CreateStructuredQuery(
                            partitionQuery,
                            EventLogQuerySourceKind.Channel,
                            machine,
                            batchSourceIdentity));
                    }
                }
            }
        }

        if (channels.Count + structured.Count == 0) {
            throw new ItemNotFoundException(
                $"No event channels are linked to provider pattern(s): {string.Join(", ", providerPatterns)}.");
        }
        var batches = new List<EventLogBatchQuery>();
        if (channels.Count > 0) {
            batches.Add(EventLogBatchQuery.ForChannels(channels));
        }
        if (structured.Count > 0) {
            batches.Add(EventLogBatchQuery.ForStructured(structured));
        }
        EventLogBatchQuery batch = batches.Count == 1
            ? batches[0]
            : EventLogBatchQuery.Combine(batches);
        batch = ConsolidateAndValidateBookmarkFanOut(batch);
        ConfigureBatch(batch);
        return batch;
    }

    private EventLogBatchQuery CreateChannelBatch(
        IReadOnlyList<string> logNames,
        EventFilter filter,
        EventFilter? suppress,
        string? rawXPath) {

        IReadOnlyList<string?> machines =
            EventLogTarget.NormalizeMachineNames(MachineName);
        ValidateRemoteCredentialTargets(machines);
        ValidateRawXPathCombination(rawXPath, filter);
        _findsLogs |= ContainsWildcard(logNames);
        EventFilterCompiler
            .SplitNamedDataExclusions(
                filter,
                out EventFilter? selectFilter,
                out EventFilter? namedDataSuppression);
        EventFilter wholeFilter = filter;
        filter = selectFilter!;
        IReadOnlyList<EventFilter>
            namedDataSuppressions =
                PartitionSuppressions(
                    namedDataSuppression);
        bool useStructured =
            !UsesCheckpoint &&
            string.IsNullOrWhiteSpace(rawXPath) &&
            (namedDataSuppressions.Count > 0 ||
             suppress != null ||
             logNames.Count > 1 ||
             (filter.ProviderNames?.Count ?? 0) > 0);
        var channels = new List<EventLogChannelQuery>();
        var structured = new List<EventLogStructuredQuery>();
        foreach (string? machine in machines) {
            if (!TryFindNames(machine, logNames, () => ExpandChannelPatterns(logNames, machine), out IReadOnlyList<string> machineLogNames)) {
                continue;
            }
            string? forwarded = machineLogNames.FirstOrDefault(static log =>
                string.Equals(log, ForwardedEventsQuerySafety.ChannelName, StringComparison.OrdinalIgnoreCase));
            if (forwarded != null && string.IsNullOrWhiteSpace(rawXPath)) {
                channels.AddRange(CreateForwardedQueries(forwarded, wholeFilter, suppress, machine));
                machineLogNames = machineLogNames.Where(log => log != forwarded).ToArray();
                if (machineLogNames.Count == 0) { continue; }
            }
            if (!TryFindNames(machine, logNames, () => ContainsWildcard(filter.ProviderNames)
                    ? ExpandProviderPatterns(filter, machine, suppressFilter: false)
                    : filter, out EventFilter machineFilter)) {
                continue;
            }
            EventFilter? machineSuppress = suppress;
            if (suppress != null &&
                ContainsWildcard(suppress.ProviderNames)) {
                machineSuppress = ExpandProviderPatterns(
                    suppress,
                    machine,
                    suppressFilter: true);
            }
            IReadOnlyList<EventFilter> suppressions =
                PartitionSuppressions(machineSuppress);
            if (namedDataSuppressions.Count > 0) {
                suppressions = suppressions
                    .Concat(namedDataSuppressions)
                    .ToArray();
            }

            if (!string.IsNullOrWhiteSpace(rawXPath)) {
                foreach (string logName in machineLogNames) {
                    channels.Add(CreateChannelQuery(
                        logName,
                        machine,
                        rawXPath!));
                }
                continue;
            }

            if (!UsesCheckpoint) {
                IReadOnlyList<EventFilter> chunks =
                    EventFilterPartitioner.Partition(
                        machineFilter);
                if (useStructured) {
                    string[] partitionQueries =
                        chunks
                            .Select(chunk =>
                                EventFilterCompiler
                                    .BuildChannelQueryXmlWithSuppressions(
                                        machineLogNames,
                                        chunk,
                                        suppressions))
                            .ToArray();
                    string? batchSourceIdentity =
                        CreateBatchSourceIdentity(
                            partitionQueries);
                    foreach (string partitionQuery in
                             partitionQueries) {
                        structured.Add(CreateStructuredQuery(
                            partitionQuery,
                            EventLogQuerySourceKind.Channel,
                            machine,
                            batchSourceIdentity));
                    }
                    continue;
                }
            }

            foreach (string logName in machineLogNames) {
                EventFilter sourceFilter = CopyFilterWithCheckpoint(
                    machineFilter,
                    machine,
                    logName);
                IReadOnlyList<EventFilter> chunks =
                    EventFilterPartitioner.Partition(
                        sourceFilter);
                string[] partitionQueries =
                    suppressions.Count > 0
                        ? chunks
                            .Select(chunk =>
                                EventFilterCompiler
                                    .BuildChannelQueryXmlWithSuppressions(
                                        new[] {
                                            logName
                                        },
                                        chunk,
                                        suppressions))
                            .ToArray()
                        : chunks
                            .Select(
                                EventFilterCompiler
                                    .BuildXPath)
                            .ToArray();
                string? batchSourceIdentity =
                    CreateBatchSourceIdentity(
                        partitionQueries);
                foreach (string partitionQuery in
                         partitionQueries) {
                    if (suppressions.Count > 0) {
                        structured.Add(CreateStructuredQuery(
                            partitionQuery,
                            EventLogQuerySourceKind.Channel,
                            machine,
                            batchSourceIdentity));
                    } else {
                        channels.Add(CreateChannelQuery(
                            logName,
                            machine,
                            partitionQuery,
                            batchSourceIdentity));
                    }
                }
            }
        }
        EventLogBatchQuery batch = structured.Count + channels.Count == 0
            ? EventLogBatchQuery.CreateEmpty(new EventLogQueryOptions())
            : structured.Count == 0
            ? EventLogBatchQuery.ForChannels(channels)
            : channels.Count == 0
                ? EventLogBatchQuery.ForStructured(structured)
                : EventLogBatchQuery.Combine(new[] { EventLogBatchQuery.ForStructured(structured), EventLogBatchQuery.ForChannels(channels) });
        batch = ConsolidateAndValidateBookmarkFanOut(batch);
        ConfigureBatch(batch);
        return batch;
    }

    /// <summary>Finds the names on one of several computers. One without a match must not keep the others from being read.</summary>
    private bool TryFindNames<T>(string? machine, IReadOnlyList<string> logNames, Func<T> find, out T found) {
        try {
            found = find();
            return true;
        } catch (Exception exception) when (MachineName?.Count > 1 && exception is not (OperationCanceledException or PipelineStoppedException)) {
            WriteError(EventReadError.ForSource(exception, "EVXEventQuerySourceFailed", string.Join(", ", logNames), machine));
            found = default!;
            return false;
        }
    }

    /// <summary>Windows must not filter this log, so its filter is applied here.</summary>
    private IReadOnlyList<EventLogChannelQuery> CreateForwardedQueries(string logName, EventFilter filter, EventFilter? suppress, string? machine) {
        if (ContainsWildcard(filter.ProviderNames) || ContainsWildcard(suppress?.ProviderNames)) {
            throw new PSArgumentException("ForwardedEvents needs full provider names, because its events come from other computers.", nameof(ProviderName));
        }
        EventFilter source = CopyFilterWithCheckpoint(filter, machine, logName);
        EventLogQueryOptions options = CreateChannelFactoryOptions(machine);
        if (UsesCheckpoint) {
            options.IncludeBookmark = true;
            options.BookmarkXml = GetCheckpointBookmark(machine, logName);
            options.StrictBookmark = false;
        }
        return (suppress == null
            ? EventLogQueryFactory.ForChannels(new[] { logName }, new[] { machine }, source, options)
            : EventLogQueryFactory.ForForwardedEvents(machine, source, suppress, options)).ChannelQueries;
    }

    private EventLogQueryOptions CreateChannelFactoryOptions(
        string? machineName) {

        return new EventLogQueryOptions {
            Oldest = EffectiveOldest,
            ReadMode = ReadMode,
            MessageCulture = MessageCulture,
            RemoteMessageText = RemoteMessageText,
            MessageFile = OpenMessageFile(),
            FallbackMessageCulture = FallbackMessageCulture,
            MaxEvents = GetNativeCandidateLimit(),
            MaxEventsScanned = MaxEventsScanned,
            IncludeBookmark = IncludeBookmark,
            BookmarkXml = BookmarkXml,
            BookmarkOffset = BookmarkOffset,
            StrictBookmark = !IgnoreStaleBookmark,
            Credential = EventLogTarget.IsLocalMachine(machineName)
                ? null
                : Credential?.GetNetworkCredential(),
            Authentication = Authentication,
            RemoteConnectionTimeoutMilliseconds =
                EffectiveRemoteConnectionTimeoutMilliseconds,
            RemoteReadTimeoutMilliseconds =
                EffectiveRemoteReadTimeoutMilliseconds,
            BufferCapacity = BufferCapacity > 0 ? BufferCapacity : 64,
            MaxConcurrency = DisableParallel.IsPresent ? 1 : MaxConcurrency,
            ContinueOnError = ContinueOnError.IsPresent
        };
    }

    private EventFilter ExpandProviderPatterns(
        EventFilter filter,
        string? machineName,
        bool suppressFilter) {

        string[] patterns = NormalizeRequiredValues(
            filter.ProviderNames ?? Array.Empty<string>(),
            nameof(ProviderName));
        var catalogQuery = new EventLogCatalogQuery {
            MachineName = machineName,
            Credential = Credential?.GetNetworkCredential(),
            Authentication = Authentication,
            ConnectionTimeoutMilliseconds =
                EffectiveRemoteConnectionTimeoutMilliseconds,
            Culture = MessageCulture
        };
        string[] providers = EventLogCatalog
            .GetProviderNames(
                catalogQuery,
                patterns,
                CancelToken)
            .ToArray();
        if (providers.Length == 0) {
            if (!suppressFilter) {
                throw new ItemNotFoundException(
                    $"No event providers match pattern(s) '{string.Join(", ", patterns)}' on '{machineName ?? Environment.MachineName}'.");
            }
            providers = new[] {
                "__EventViewerX_No_Matching_Provider__"
            };
        }
        return WithProviders(filter, providers);
    }

    private static bool ContainsWildcard(
        IReadOnlyList<string>? values) {

        return values?.Any(static value =>
            value.IndexOf('*') >= 0 ||
            value.IndexOf('?') >= 0) == true;
    }


}

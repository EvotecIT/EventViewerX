namespace PSEventViewer;

public sealed partial class CmdletGetEVXEvent {
    private async Task ProcessTypeAsync(CancellationToken token, EventPredicate? predicate) {
        // let's find the events prepared for search
        List<EventType> typeList = Type.ToList();
        int typeThreads = DisableParallel.IsPresent
            ? 1
            : MaxConcurrency;
        var typeQueryInfo = new EventTypeQueryExecutionInfo();
        if (ExecutionInfo != null) {
            ExecutionInfo.Value = typeQueryInfo;
        }
        Func<EventTypeRecord, bool>? typeResultPredicate = MessageRegex == null
            ? null
            : eventObject => MessageMatches(eventObject.SourceEvent);
        EventEnrichmentOptions? enrichmentOptions = ResolveDns
            ? new EventEnrichmentOptions {
                ResolveDns = true,
                DnsTimeoutMilliseconds = DnsTimeoutMs,
                DnsMaxConcurrency = DnsMaxConcurrency,
                RetryDnsOnTransient = false
            }
            : null;
        var typeQuery =
            new EventTypeQuery(typeList) {
                Paths = Path.Length == 0
                    ? null
                    : ExpandFilePaths(Path, nameof(Path)),
                SavedEventReader = _resolvedSavedEventReader,
                SavedEventDiagnosticHandler = _resolvedSavedEventReader != null
                    ? WriteSavedEventDiagnostic
                    : null,
                MachineNames = Collector ?? MachineName,
                CollectorLogName = Collector == null
                    ? null
                    : "ForwardedEvents",
                StartTime = StartTime,
                EndTime = EndTime,
                TimePeriod = TimePeriod,
                SourceLogName = null,
                SourceEventIds = null,
                SourceRecordIds = EventRecordId,
                MaxConcurrency =
                    typeThreads,
                MaxEvents = RemainingEvents,
                MaxCandidates =
                    MaxEventsScanned,
                MinimumRecordIdExclusiveResolver =
                    GetCheckpointLowerBound,
                CandidateObserver =
                    candidate =>
                        TrackCheckpointProgress(
                            candidate),
                Oldest = EffectiveOldest,
                ReadMode =
                    ReadMode,
                ResultPredicate =
                    typeResultPredicate,
                Predicate = predicate,
                Enrichment =
                    enrichmentOptions,
                MessageCulture =
                    MessageCulture,
                RemoteMessageText = RemoteMessageText,
                MessageFile = OpenMessageFile(),
                FallbackMessageCulture =
                    FallbackMessageCulture,
                Credential =
                    Credential?.GetNetworkCredential(),
                Authentication =
                    Authentication,
                RemoteConnectionTimeoutMilliseconds =
                    EffectiveRemoteConnectionTimeoutMilliseconds,
                RemoteReadTimeoutMilliseconds =
                    EffectiveRemoteReadTimeoutMilliseconds,
                BufferCapacity =
                    BufferCapacity > 0
                        ? BufferCapacity
                        : 64,
                FileFailureHandler = FileFailureHandler,
                ContinueOnRemoteFailure =
                    ContinueOnError.IsPresent ||
                    ((Collector ?? MachineName)?.Count ?? 0) > 1 ||
                    Collector == null && HasSeveralLogs(EventTypeCatalog.GetSources(typeList).Select(static source => source.LogName)),
                IncludeBookmark =
                    IncludeBookmark.IsPresent || UsesCheckpoint && Collector != null,
                BookmarkXmlResolver = GetCheckpointBookmark,
                StrictBookmark = false
            };
        if (Explain.IsPresent) {
            WriteObject(EventTypeEngine.Explain(typeQuery));
            return;
        }
        await foreach (EventTypeRecord eventObject in
                       EventTypeEngine.ReadAsync(
                           typeQuery,
                           typeQueryInfo,
                           token)) {
            token.ThrowIfCancellationRequested();
            if (!TrackCheckpointProgress(eventObject.SourceEvent)) {
                continue;
            }
            object output = ExpandData
                ? GetExpandedObject(eventObject, eventObject.SourceEvent)
                : eventObject;
            WriteObjectWithBackpressure(output);
            _eventsOutput++;
            // With ExecutionInfo the engine looks for one more event, to know whether the limit left any out.
            if (OutputLimitReached && ExecutionInfo == null) {
                break;
            }
        }
        if (typeQueryInfo.ScanLimitReached && !OutputLimitReached) { WarnAboutScanLimit(); }
        WriteNamedTargetFailures(
            typeQueryInfo.TargetFailures);
    }

    // One missing log doesn't hide the events of the others. It becomes an error of its own, as with several -LogName values.
    private static bool HasSeveralLogs(IEnumerable<string> logNames) =>
        logNames.Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any();

    private async Task ProcessDefinitionAsync(CancellationToken token, EventPredicate? predicate) {
        EventDefinition definition = ResolveEventDefinition();
        if (Collector != null && MachineName != null) {
            throw new PSArgumentException(
                "-Collector and -MachineName cannot be used together. Use -Collector for ForwardedEvents or -MachineName for direct source queries.");
        }
        var query = new EventDefinitionQuery(definition) {
            Paths = Path.Length == 0 ? null : ExpandFilePaths(Path, nameof(Path)),
            SavedEventReader = _resolvedSavedEventReader,
            SavedEventDiagnosticHandler = _resolvedSavedEventReader != null ? WriteSavedEventDiagnostic : null,
            MachineNames = Collector ?? MachineName,
            CollectorLogName = Collector == null ? null : "ForwardedEvents",
            StartTime = StartTime,
            EndTime = EndTime,
            TimePeriod = TimePeriod,
            RecordIds = EventRecordId,
            MaxEvents = RemainingEvents,
            MaxCandidates = MaxEventsScanned,
            MaxConcurrency = DisableParallel.IsPresent ? 1 : MaxConcurrency,
            Oldest = EffectiveOldest,
            ReadMode = ReadMode,
            IncludeBookmark = IncludeBookmark.IsPresent || UsesCheckpoint && Collector != null,
            BookmarkXmlResolver = GetCheckpointBookmark,
            StrictBookmark = false,
            Credential = Credential?.GetNetworkCredential(),
            Authentication = Authentication,
            RemoteConnectionTimeoutMilliseconds = EffectiveRemoteConnectionTimeoutMilliseconds,
            RemoteReadTimeoutMilliseconds = EffectiveRemoteReadTimeoutMilliseconds,
            BufferCapacity = BufferCapacity > 0 ? BufferCapacity : 64,
            MessageCulture = MessageCulture,
            RemoteMessageText = RemoteMessageText,
            MessageFile = OpenMessageFile(),
            FallbackMessageCulture = FallbackMessageCulture,
            Predicate = predicate,
            ResultPredicate = MessageRegex == null ? null : record => MessageMatches(record.SourceEvent),
            MinimumRecordIdExclusiveResolver = GetCheckpointLowerBound,
            CandidateObserver = candidate => TrackCheckpointProgress(candidate),
            FileFailureHandler = FileFailureHandler,
            ContinueOnRemoteFailure = ContinueOnError.IsPresent || ((Collector ?? MachineName)?.Count ?? 0) > 1 ||
                Collector == null && HasSeveralLogs(definition.Sources.Select(static source => source.LogName))
        };
        var info = new EventDefinitionQueryExecutionInfo();
        if (Explain.IsPresent) {
            WriteObject(EventDefinitionEngine.Explain(query));
            return;
        }
        if (ExecutionInfo != null) {
            ExecutionInfo.Value = info;
        }
        await foreach (CustomEventRecord record in EventDefinitionEngine.ReadAsync(query, info, token)) {
            token.ThrowIfCancellationRequested();
            if (!TrackCheckpointProgress(record.SourceEvent)) {
                continue;
            }
            PSObject output = new(record);
            foreach (KeyValuePair<string, object?> value in record.Values.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)) {
                if (output.Properties[value.Key] == null) {
                    output.Properties.Add(new PSNoteProperty(value.Key, value.Value));
                }
            }
            if (ExpandData.IsPresent) {
                foreach (KeyValuePair<string, string> value in record.SourceEvent.Data.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)) {
                    if (output.Properties[value.Key] == null) {
                        output.Properties.Add(new PSNoteProperty(value.Key, value.Value));
                    }
                }
            }
            WriteObjectWithBackpressure(output);
            _eventsOutput++;
            // With ExecutionInfo the engine looks for one more event, to know whether the limit left any out.
            if (OutputLimitReached && ExecutionInfo == null) {
                break;
            }
        }
        if (info.ScanLimitReached && !OutputLimitReached) { WarnAboutScanLimit(); }
        WriteNamedTargetFailures(info.TargetFailures);
    }

}
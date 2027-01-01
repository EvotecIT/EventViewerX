using System.Runtime.CompilerServices;

namespace PSEventViewer;

public sealed partial class CmdletWatchEVXEvent {
    private EventDefinition? _definition;
    private EventPredicate? _predicate;
    private bool _typed;

    private int ConnectionTimeout => SessionTimeoutMs > 0 ? SessionTimeoutMs : Settings.SessionTimeoutMs;

    /// <summary>Turns a type, preset, definition or typed filter into the types or definition to watch and their filter.</summary>
    private void ResolveTypedSource() {
        object? where = Where;
        switch (ParameterSetName) {
            case "Type":
                break;
            case "Preset":
                EventMonitoringPresetDefinition preset = EventMonitoringPresetCatalog.Get(Preset!.Value);
                Type = preset.Types.ToArray();
                _predicate = preset.Predicate?.Clone();
                break;
            case "Definition":
                _definition = Unwrap(Definition) switch {
                    EventDefinition typed => typed,
                    string path => EventDefinition.Load(path),
                    _ => throw new PSArgumentException("Definition must be an EventDefinition or the path of a JSON file.", nameof(Definition))
                };
                _definition.Validate();
                break;
            case "TypedFilter":
                if (Unwrap(Filter) is not PowerShellEventPredicateBuilder builder || !builder.Type.HasValue && builder.Definition == null) {
                    throw new PSArgumentException("A filter without a log needs the object returned by New-EVXFilter -Type or -Definition.", nameof(Filter));
                }
                if (builder.Type.HasValue) { Type = new[] { builder.Type.Value }; } else { _definition = builder.Definition; }
                where = builder.Predicate;
                break;
            default:
                if (ExpandData && !MyInvocation.BoundParameters.ContainsKey(nameof(ReadMode))) { ReadMode = EventReadMode.StructuredDataAndMessage; }
                CmdletGetEVXEvent.RequireReadMode(ReadMode, ExpandData, MessageRegex != null);
                return;
        }
        _typed = true;
        if (!MyInvocation.BoundParameters.ContainsKey(nameof(ReadMode))) { ReadMode = EventReadMode.StructuredDataAndMessage; }
        CmdletGetEVXEvent.RequireReadMode(ReadMode, ExpandData, MessageRegex != null, typed: true);
        EventPredicateBuilder fields = _definition != null ? EventPredicateBuilder.ForDefinition(_definition) : EventPredicateBuilder.ForTypes(Type);
        EventPredicate? predicate = PowerShellEventPredicateAdapter.Resolve(where, nameof(Where), fields);
        _predicate = _predicate != null && predicate != null ? EventPredicate.AllOf(_predicate, predicate) : _predicate ?? predicate;
        if (_predicate != null) { _predicate = fields.Normalize(_predicate); }
        CmdletGetEVXEvent.RequireMessage(ReadMode, _predicate, _definition);
    }

    private async IAsyncEnumerable<(object Record, EventObject Source)> ReadAsync(
        DateTime? start,
        Action<EventLogSubscriptionFailure> lost,
        [EnumeratorCancellation] CancellationToken token) {
        var options = new EventWatchOptions { FailureHandler = lost, IncludeExisting = StartTime.HasValue || TimePeriod.HasValue };
        bool Matches(EventObject source) => MessageRegex == null || MessageRegex.IsMatch(source.Message ?? string.Empty);
        List<string?>? computers = Collector ?? MachineName;
        string? collectorLog = Collector == null ? null : "ForwardedEvents";
        if (_definition != null) {
            var query = new EventDefinitionQuery(_definition) {
                MachineNames = computers, CollectorLogName = collectorLog, StartTime = start, Predicate = _predicate,
                ResultPredicate = record => Matches(record.SourceEvent), MaxConcurrency = MaxConcurrency, ReadMode = ReadMode, RemoteMessageText = RemoteMessageText,
                Credential = Credential?.GetNetworkCredential(), Authentication = Authentication,
                RemoteConnectionTimeoutMilliseconds = ConnectionTimeout, MessageCulture = MessageCulture, FallbackMessageCulture = FallbackMessageCulture
            };
            await foreach (CustomEventRecord record in EventWatchEngine.WatchAsync(query, options, token)) { yield return (record, record.SourceEvent); }
        } else if (_typed) {
            var query = new EventTypeQuery(Type) {
                MachineNames = computers, CollectorLogName = collectorLog, StartTime = start, Predicate = _predicate,
                ResultPredicate = record => Matches(record.SourceEvent), MaxConcurrency = MaxConcurrency, ReadMode = ReadMode, RemoteMessageText = RemoteMessageText,
                Credential = Credential?.GetNetworkCredential(), Authentication = Authentication,
                RemoteConnectionTimeoutMilliseconds = ConnectionTimeout, MessageCulture = MessageCulture, FallbackMessageCulture = FallbackMessageCulture
            };
            await foreach (EventTypeRecord record in EventWatchEngine.WatchAsync(query, options, token)) { yield return (record, record.SourceEvent); }
        } else {
            (EventQueryDefinition Query, bool IncludeExisting)[] selections = CreateNativeQueries(start);
            EventQueryDefinition[] queries = selections.Select(static selection => selection.Query).ToArray();
            // Windows never lets anyone subscribe to an analytic or debug log. Many providers have one beside their other logs.
            var unsupported = new List<EventLogSubscriptionFailure>();
            var named = new HashSet<string>(queries.SelectMany(static query => query.LogNames ?? Array.Empty<string>()), StringComparer.OrdinalIgnoreCase);
            bool providers = queries.Any(static query => query.ProviderNames != null);
            options.FailureHandler = failure => {
                if (providers && CannotSubscribe(failure.Exception) && !named.Contains(failure.LogName)) { unsupported.Add(failure); } else { lost(failure); }
            };
            // A start time of one filter must not bring back the old events of the others.
            IEnumerable<(EventWatchEngine.Plan, bool)> plans = EventLogTarget.NormalizeMachineNames(MachineName).SelectMany(machine => selections
                .GroupBy(static selection => selection.IncludeExisting, static selection => selection.Query)
                .Select(group => (new EventWatchEngine.Plan((failed, stop) => Plan(group.ToArray(), machine, failed, stop)), group.Key)));
            await foreach (EventObject record in EventWatchEngine.WatchAsync(plans, options, MaxConcurrency, token)) {
                if (Matches(record)) { yield return (record, record); }
            }
            // The watch ended by itself, so nothing else is left that could explain it.
            foreach (EventLogSubscriptionFailure failure in unsupported) { lost(failure); }
        }
    }

    /// <summary>A query that finds no log must not stop the others of the same computer.</summary>
    private EventLogBatchQuery? Plan(EventQueryDefinition[] queries, string? machine, Action<EventLogSubscriptionFailure> failed, CancellationToken token) {
        var found = new List<EventLogBatchQuery>();
        foreach (EventQueryDefinition query in queries) {
            try {
                found.Add(Plan(query, machine, token));
            } catch (Exception exception) when (exception is not OperationCanceledException) {
                string source = Shorten(query.LogNames ?? query.ProviderNames ?? new[] { "The query" }, query.LogNames != null ? "logs" : "providers");
                failed(new EventLogSubscriptionFailure(source, machine, exception, terminal: true));
            }
        }
        // Together Windows returns an event once that matches several queries.
        return found.Count == 0 ? null : EventLogBatchConsolidator.Consolidate(EventLogBatchQuery.Combine(found));
    }

    private EventLogBatchQuery Plan(EventQueryDefinition query, string? machine, CancellationToken token) {
        bool local = EventLogTarget.IsLocalMachine(machine);
        return EventQueryPlanner.CreateBatch(new EventQueryDefinition {
            LogNames = query.LogNames,
            ProviderNames = query.ProviderNames,
            QueryXml = query.QueryXml,
            MachineNames = new[] { machine },
            Filter = query.Filter,
            Suppress = query.Suppress,
            FilterXPath = query.FilterXPath,
            Options = new EventLogQueryOptions {
                ReadMode = ReadMode,
                MessageCulture = MessageCulture,
                FallbackMessageCulture = FallbackMessageCulture,
                RemoteMessageText = RemoteMessageText,
                Credential = local ? null : Credential?.GetNetworkCredential(),
                Authentication = Authentication,
                RemoteConnectionTimeoutMilliseconds = ConnectionTimeout
            }
        }, token);
    }

    private (EventQueryDefinition Query, bool IncludeExisting)[] CreateNativeQueries(DateTime? start) {
        switch (ParameterSetName) {
            case "Hashtable":
                PowerShellEventFilterBinding[] bindings = FilterHashtable!.Select(PowerShellEventFilterAdapter.Bind).ToArray();
                return bindings.Select(static binding => {
                    if (binding.UsesFiles) { throw new PSArgumentException("Saved event files can't be watched. Use Get-EVXEvent to read them.", nameof(FilterHashtable)); }
                    if (binding.Select.EndTime.HasValue) { throw new PSArgumentException("A watch has no EndTime. Use -TimeOut or -MaxEvents.", nameof(FilterHashtable)); }
                    if (binding.ProviderOnly && binding.Suppress?.HasAny == true) { throw new PSArgumentException("SuppressHashFilter needs a LogName in a watch.", nameof(FilterHashtable)); }
                    return (new EventQueryDefinition {
                        LogNames = binding.ProviderOnly ? null : binding.LogNames,
                        ProviderNames = binding.ProviderOnly ? binding.Select.ProviderNames : null,
                        Filter = binding.Select,
                        Suppress = binding.Suppress
                    }, binding.Select.StartTime.HasValue);
                }).ToArray();
            case "Xml":
                return new[] { (new EventQueryDefinition { QueryXml = FilterXml!.OuterXml }, false) };
            default:
                EventFilter filter = CreateFilter(start);
                return new[] { (new EventQueryDefinition {
                    LogNames = ParameterSetName == "Channel" ? LogName : null,
                    ProviderNames = ParameterSetName == "Provider" ? ProviderName : null,
                    Filter = filter,
                    FilterXPath = FilterXPath
                }, filter.StartTime.HasValue || TimePeriod.HasValue) };
        }
    }

    private EventFilter CreateFilter(DateTime? start) {
        if (Filter != null) {
            string[] conflicting = new[] { nameof(EventId), ParameterSetName == "Channel" ? nameof(ProviderName) : nameof(EventId), nameof(Keywords), nameof(Level), nameof(StartTime), nameof(TimePeriod), nameof(UserId), nameof(NamedDataFilter), nameof(NamedDataExcludeFilter) }
                .Where(MyInvocation.BoundParameters.ContainsKey).Distinct().ToArray();
            if (conflicting.Length > 0) { throw new PSArgumentException("Filter can't be combined with " + string.Join(", ", conflicting) + "."); }
            EventFilter filter = Unwrap(Filter) as EventFilter ?? throw new PSArgumentException("LogName and ProviderName need a filter from New-EVXFilter without Type or Definition.", nameof(Filter));
            if (filter.EndTime.HasValue) { throw new PSArgumentException("A watch has no EndTime. Use -TimeOut or -MaxEvents.", nameof(Filter)); }
            return filter;
        }
        return PowerShellEventFilterAdapter.CreateFilter(EventId, null, ParameterSetName == "Channel" ? ProviderName : null, Level, Keywords, start, null, null, UserId, null, NamedDataFilter, NamedDataExcludeFilter, null);
    }

    private static object? Unwrap(object? value) {
        while (value is PSObject wrapper && wrapper.BaseObject != value) { value = wrapper.BaseObject; }
        return value;
    }

    /// <summary>The title of the screen.</summary>
    private string Describe() {
        string ids = EventId == null || EventId.Length == 0 ? string.Empty : " " + Shorten(EventId.Select(static id => id.ToString(System.Globalization.CultureInfo.InvariantCulture)), "event IDs");
        return _definition?.Name ?? ParameterSetName switch {
            "Channel" => Shorten(LogName, "logs") + ids,
            "Provider" => Shorten(ProviderName!, "providers") + ids,
            "Preset" => Preset!.Value.ToString(),
            "Hashtable" or "Xml" => "Events",
            _ => Shorten(Type.Select(static type => type.ToString()), "event types")
        };
    }

    private static string Shorten(IEnumerable<string> names, string many) {
        string[] all = names.ToArray();
        return all.Length > 4 ? $"{all.Length} {many}" : string.Join(", ", all);
    }
}

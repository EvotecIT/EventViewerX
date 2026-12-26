namespace EventViewerX;

/// <summary>
/// Collects events for one evaluation and keeps only those that a rule can use. The result is the same as
/// evaluating every event, because an event without a matching rule changes nothing but the observation count.
/// </summary>
internal sealed class EventDetectionInput {
    private readonly EventDetectionPlan _plan;
    private readonly EventDetectionEngineOptions _options;
    private readonly bool _keepAll;
    private readonly List<EventObservation> _kept = new();
    // A reader can check events on several threads.
    private readonly ConcurrentDictionary<EventDetectionPlan.CompiledRule, bool> _failedRules = new();
    private readonly DistinctNames _typeNames = new();
    private readonly DistinctNames _sourceLogs = new();
    private readonly DistinctNames _providerNames = new();
    private EventObservation? _last;
    private bool _isLastKept;

    /// <summary>Creates the input. <paramref name="keepAll"/> also keeps the events that no rule matches, for reports.</summary>
    internal EventDetectionInput(EventDetectionPlan plan, EventDetectionEngineOptions options, bool keepAll) {
        _plan = plan;
        _options = options;
        _keepAll = keepAll;
    }

    /// <summary>
    /// Gets the filter with which a reader can already drop the data of events that no rule can use, or null when
    /// every event is kept. Such events still have to be added, because they are counted.
    /// </summary>
    internal SavedEventRuleFilter? RuleFilter => _keepAll
        ? null
        : (source, data) => CanUse(EventObservation.CreateDeferred(source, data));

    /// <summary>Gets the number of events added, including those that were not kept.</summary>
    internal long Count { get; private set; }

    internal int KeptCount => _kept.Count;
    internal IReadOnlyList<string> TypeNames => _typeNames.Values;
    internal IReadOnlyList<string> SourceLogs => _sourceLogs.Values;
    internal IReadOnlyList<string> ProviderNames => _providerNames.Values;

    /// <summary>Adds an event, which must not change until the evaluation is finished.</summary>
    internal void Add(EventObject source, EventTypeRecord? typedRecord) {
        // Most events match no rule, so their fields and identity are created only when something reads them.
        EventObservation observation = typedRecord == null
            ? EventObservation.CreateDeferred(source)
            : EventObservation.Create(source, typedRecord);
        Count++;
        _typeNames.Add(observation.TypeName);
        _sourceLogs.Add(observation.SourceLog);
        _providerNames.Add(observation.ProviderName);
        // The evaluation looks at one event beyond its limit, to report that the limit was reached.
        if (_options.MaximumObservations > 0 && Count - 1 > _options.MaximumObservations) {
            return;
        }
        bool keep = _keepAll || (source.IsUsedByRule ?? CanUse(observation));
        if (keep) {
            _kept.Add(observation);
            observation.Compact();
        }
        // Events are evaluated in time order, so the latest one is the one beyond the limit.
        if (_options.MaximumObservations > 0 &&
            (_last == null || EventDetectionEngine.CompareObservations(observation, _last) >= 0)) {
            _last = observation;
            _isLastKept = keep;
        }
    }

    private bool CanUse(EventObservation observation) =>
        _plan.CanUse(observation, _options.MaximumCandidateRules, _failedRules);

    internal EventDetectionExecutionResult Evaluate(EventDetectionCoverage coverage) {
        if (_options.MaximumObservations > 0 && Count > _options.MaximumObservations && !_isLastKept) {
            _kept.Add(_last!);
            _isLastKept = true;
        }
        long evaluated = _options.MaximumObservations > 0
            ? Math.Min(Count, _options.MaximumObservations + 1)
            : Count;
        return EventDetectionEngine.EvaluateKept(
            _kept, evaluated - _kept.Count, _plan, _options.WithCoverage(coverage));
    }

    private sealed class DistinctNames {
        private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _values = new();
        private string? _previous;

        internal IReadOnlyList<string> Values => _values;

        internal void Add(string value) {
            if (string.Equals(value, _previous, StringComparison.Ordinal)) {
                return;
            }
            _previous = value;
            if (!string.IsNullOrWhiteSpace(value) && _names.Add(value)) {
                _values.Add(value);
            }
        }
    }
}

namespace EventViewerX;

/// <summary>
/// Collects events for one evaluation and keeps only those that a rule can use. The result is the same as
/// evaluating every event, because an event without a matching rule changes nothing but the observation count.
/// </summary>
internal sealed class EventDetectionInput {
    private readonly EventDetectionPlan _plan;
    private readonly EventDetectionEngineOptions _options;
    private readonly bool _keepAll;
    private readonly bool _findingsOnly;
    private readonly List<EventObservation> _kept = new();
    // A reader can check events on several threads.
    private readonly ConcurrentDictionary<EventDetectionPlan.CompiledRule, bool> _failedRules = new();
    private readonly DistinctNames _typeNames = new();
    private readonly DistinctNames _sourceLogs = new();
    private readonly DistinctNames _providerNames = new();
    private EventObservation? _last;
    private bool _isLastKept;

    /// <summary>
    /// Creates the input. <paramref name="keepAll"/> also keeps the events that no rule matches, for reports.
    /// <paramref name="findingsOnly"/> releases an event as soon as its findings are certain. Then only
    /// <see cref="Stream"/> can be used, and the evidence of a finding has no event to read.
    /// </summary>
    internal EventDetectionInput(
        EventDetectionPlan plan,
        EventDetectionEngineOptions options,
        bool keepAll,
        bool findingsOnly = false) {

        if (keepAll && findingsOnly) {
            throw new ArgumentException("Events cannot be kept and released at the same time.", nameof(findingsOnly));
        }
        _findingsOnly = findingsOnly;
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
    /// <param name="source">The event.</param>
    /// <param name="projection">The types that the rules need, or null when no rule asks for a type.</param>
    internal void Add(EventObject source, EventTypeProjectionPlan? projection) {
        EventObservation observation = projection == null
            ? EventObservation.CreateDeferred(source)
            : EventObservation.Create(source, projection);
        // Most events match no rule, so their fields and identity are created only when something reads them.
        bool isTyped = projection != null && observation.TypeName != EventObservation.GenericTypeName;
        if (projection != null && !isTyped) {
            observation = EventObservation.CreateDeferred(source);
        }
        Count++;
        _typeNames.Add(observation.TypeName);
        foreach (EventObservation other in observation.OtherTypes) {
            _typeNames.Add(other.TypeName);
        }
        _sourceLogs.Add(observation.SourceLog);
        _providerNames.Add(observation.ProviderName);
        // The evaluation looks at one event beyond its limit, to report that the limit was reached.
        if (_options.MaximumObservations > 0 && Count - 1 > _options.MaximumObservations) {
            return;
        }
        bool keep = _keepAll || (source.IsUsedByRule ?? CanUse(observation));
        if (keep) {
            _kept.Add(observation);
            // Another record can use the event of a typed one, and reordering counts the size of its fields.
            EventDetectionPlan.CompiledRule[]? matches =
                _findingsOnly && !isTyped && _options.EventTimeOrdering == null
                    ? _plan.GetSettledMatches(observation, _options.MaximumCandidateRules, _failedRules)
                    : null;
            if (matches != null) {
                observation.Settle(matches);
            } else {
                observation.Compact();
            }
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

    /// <summary>Evaluates the events and keeps all of them and their findings.</summary>
    internal EventDetectionExecutionResult Evaluate(EventDetectionCoverage coverage, CancellationToken cancellationToken = default) {
        if (_findingsOnly) {
            throw new InvalidOperationException("The events were released. Read the findings one at a time.");
        }
        long unused = CompleteInput();
        return EventDetectionEngine.EvaluateKept(_kept, unused, _plan, _options.WithCoverage(coverage), cancellationToken);
    }

    /// <summary>
    /// Evaluates the events and returns the same findings one at a time, without keeping what was evaluated.
    /// It can be used once, because the events are gone afterwards.
    /// </summary>
    internal IEnumerable<EventDetectionFinding> Stream(EventDetectionCoverage coverage, CancellationToken cancellationToken = default) {
        long unused = CompleteInput();
        return EventDetectionEngine.StreamKept(_kept, unused, _plan, _options.WithCoverage(coverage), cancellationToken);
    }

    /// <summary>Adds the event beyond the limit when it is missing and returns the number of events that no rule can use.</summary>
    private long CompleteInput() {
        if (_options.MaximumObservations > 0 && Count > _options.MaximumObservations && !_isLastKept) {
            _kept.Add(_last!);
            _isLastKept = true;
        }
        long evaluated = _options.MaximumObservations > 0
            ? Math.Min(Count, _options.MaximumObservations + 1)
            : Count;
        return evaluated - _kept.Count;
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

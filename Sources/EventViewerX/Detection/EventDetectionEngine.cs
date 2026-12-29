using System.Globalization;
using System.Runtime.CompilerServices;

namespace EventViewerX;

/// <summary>Executes immutable detection plans against live or offline observation streams.</summary>
public static partial class EventDetectionEngine {
    /// <summary>Explains every rule decision for one observation without changing stateful evaluator state.</summary>
    public static IReadOnlyList<EventDetectionRuleTrace> Explain(
        EventObservation observation,
        EventDetectionPlan plan,
        EventDetectionCoverage? coverage = null) {

        if (observation == null) {
            throw new ArgumentNullException(nameof(observation));
        }
        if (plan == null) {
            throw new ArgumentNullException(nameof(plan));
        }
        EventDetectionCoverage effectiveCoverage = coverage ?? EventDetectionCoverage.Unknown();
        return plan.CompiledRules.Select(rule => {
            try { return CreateTrace(rule, observation, effectiveCoverage); }
            catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException and not OperationCanceledException) {
                return new EventDetectionRuleTrace(rule.Definition.RuleId, rule.Definition.Title, observation.Identity,
                    rule.Definition.Kind, false, false, "Evaluation error: " + exception.Message, Array.Empty<string>(),
                    new[] { Condition("Evaluation", false, exception.GetType().FullName + ": " + exception.Message) });
            }
        }).ToArray();
    }

    private static EventDetectionRuleTrace CreateTrace(
        EventDetectionPlan.CompiledRule rule,
        EventObservation observation,
        EventDetectionCoverage coverage) {

        bool eventId = rule.EventIds.Count == 0 || rule.EventIds.Contains(observation.EventId);
        bool type = rule.EventTypeNames.Count == 0 || rule.EventTypeNames.Contains(observation.TypeName);
        bool channel = rule.Channels.Count == 0 || rule.Channels.Contains(observation.SourceLog);
        bool provider = rule.Providers.Count == 0 || rule.Providers.Contains(observation.ProviderName);
        bool predicate = eventId && type && channel && provider && rule.MatchesPredicate(observation);
        bool accepted = eventId && type && channel && provider && predicate;
        bool suppressed = accepted && rule.IsSuppressed(observation);
        string[] matchingSteps = accepted
            ? rule.GetMatchingStepIndexes(observation)
                .Select(index => rule.Steps[index].Definition.Name)
                .ToArray()
            : Array.Empty<string>();
        var conditions = new[] {
            Condition("EventId", eventId, rule.EventIds.Count == 0
                ? "No event-ID restriction."
                : $"Observed {observation.EventId}; required {string.Join(",", rule.EventIds.OrderBy(static value => value))}."),
            Condition("EventType", type, rule.EventTypeNames.Count == 0
                ? "No typed-projection restriction."
                : $"Observed {observation.TypeName}; required {string.Join(",", rule.EventTypeNames.OrderBy(static value => value, StringComparer.OrdinalIgnoreCase))}."),
            Condition("Channel", channel, rule.Channels.Count == 0
                ? "No source-channel restriction."
                : $"Observed {observation.SourceLog}; required {string.Join(",", rule.Channels.OrderBy(static value => value, StringComparer.OrdinalIgnoreCase))}."),
            Condition("Provider", provider, rule.Providers.Count == 0
                ? "No provider restriction."
                : $"Observed {observation.ProviderName}; required {string.Join(",", rule.Providers.OrderBy(static value => value, StringComparer.OrdinalIgnoreCase))}."),
            Condition("Predicate", predicate, predicate
                ? "The semantic field predicate matched or the rule has no predicate."
                : "The semantic field predicate did not match, or a preceding selector rejected the observation."),
            Condition("Suppression", !suppressed, suppressed
                ? "Environment tuning suppressed this otherwise matching observation."
                : "No tuning suppression matched."),
            Condition("Coverage", coverage.IsComplete, coverage.IsComplete
                ? "Declared collection coverage is complete."
                : string.Join(" ", coverage.Failures.Concat(new[] { "Required source coverage is incomplete or undeclared." })))
        };
        string outcome;
        if (!coverage.IsComplete) {
            outcome = "Evidence unavailable or collection coverage incomplete.";
        } else if (!accepted) {
            EventDetectionConditionResult failed = conditions.First(static condition => !condition.Satisfied);
            outcome = $"Rejected by {failed.Condition}: {failed.Detail}";
        } else if (suppressed) {
            outcome = "Matched selectors and predicate but was suppressed by tuning.";
        } else if (rule.Definition.Kind == EventDetectionRuleKind.Stateless) {
            outcome = "Matched all selectors and the semantic predicate.";
        } else {
            outcome = "Accepted as a stateful candidate; the complete rule depends on bounded correlation state.";
        }
        return new EventDetectionRuleTrace(
            rule.Definition.RuleId,
            rule.Definition.Title,
            observation.Identity,
            rule.Definition.Kind,
            accepted,
            suppressed,
            outcome,
            matchingSteps,
            conditions);
    }

    private static EventDetectionConditionResult Condition(string name, bool satisfied, string detail) =>
        new(name, satisfied, detail);
    /// <summary>Projects raw events once and streams findings without requiring storage.</summary>
    public static IEnumerable<EventDetectionFinding> Stream(
        IEnumerable<EventObject> events,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null) {

        if (events == null) {
            throw new ArgumentNullException(nameof(events));
        }
        if (plan == null) {
            throw new ArgumentNullException(nameof(plan));
        }
        EventTypeProjectionPlan? projectionPlan = plan.RequiredEventTypes.Count == 0
            ? null
            : EventTypeCatalog.CompileProjectionPlan(plan.RequiredEventTypes);
        IEnumerable<EventObservation> observations = events.Select(source => {
            if (source == null) {
                throw new ArgumentException("Events cannot contain null values.", nameof(events));
            }
            EventTypeRecord? typed = projectionPlan == null
                ? null
                : EventTypeCatalog.CreateEventRule(source, projectionPlan);
            return EventObservation.Create(source, typed);
        });
        return Stream(observations, plan, options);
    }

    /// <summary>Streams findings while evaluating an ordered observation sequence.</summary>
    public static IEnumerable<EventDetectionFinding> Stream(
        IEnumerable<EventObservation> observations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null) => StreamCore(observations, plan, options, default);

    /// <summary>Streams ordered findings with cancellation between observations and rule evaluations.</summary>
    public static IEnumerable<EventDetectionFinding> Stream(IEnumerable<EventObservation> observations,
        EventDetectionPlan plan, EventDetectionEngineOptions? options, CancellationToken cancellationToken) =>
        StreamCore(observations, plan, options, cancellationToken);

    private static IEnumerable<EventDetectionFinding> StreamCore(
        IEnumerable<EventObservation> observations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options,
        CancellationToken cancellationToken,
        long unusedObservations = 0) {

        if (observations == null) {
            throw new ArgumentNullException(nameof(observations));
        }
        var evaluator = new Evaluator(plan, options, cancellationToken);
        evaluator.CountUnused(unusedObservations);
        foreach (EventObservation observation in observations) {
            cancellationToken.ThrowIfCancellationRequested();
            if (observation == null) {
                throw new ArgumentException("Observations cannot contain null values.", nameof(observations));
            }
            foreach (EventDetectionFinding finding in evaluator.Process(observation)) {
                cancellationToken.ThrowIfCancellationRequested();
                yield return finding;
            }
        }
        foreach (EventDetectionFinding finding in evaluator.Complete()) {
            cancellationToken.ThrowIfCancellationRequested();
            yield return finding;
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Streams findings from an asynchronous live or offline observation source.</summary>
    public static async IAsyncEnumerable<EventDetectionFinding> StreamAsync(
        IAsyncEnumerable<EventObservation> observations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default) {

        if (observations == null) {
            throw new ArgumentNullException(nameof(observations));
        }
        var evaluator = new Evaluator(plan, options, cancellationToken);
        await foreach (EventObservation observation in observations
            .WithCancellation(cancellationToken)
            .ConfigureAwait(false)) {
            cancellationToken.ThrowIfCancellationRequested();
            if (observation == null) {
                throw new ArgumentException("Observations cannot contain null values.", nameof(observations));
            }
            foreach (EventDetectionFinding finding in evaluator.Process(observation)) {
                cancellationToken.ThrowIfCancellationRequested();
                yield return finding;
            }
        }
        foreach (EventDetectionFinding finding in evaluator.Complete()) {
            cancellationToken.ThrowIfCancellationRequested();
            yield return finding;
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Projects an asynchronous raw event stream once and emits findings as they occur.</summary>
    public static async IAsyncEnumerable<EventDetectionFinding> StreamAsync(
        IAsyncEnumerable<EventObject> events,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default) {

        if (events == null) {
            throw new ArgumentNullException(nameof(events));
        }
        if (plan == null) {
            throw new ArgumentNullException(nameof(plan));
        }
        EventTypeProjectionPlan? projectionPlan = plan.RequiredEventTypes.Count == 0
            ? null
            : EventTypeCatalog.CompileProjectionPlan(plan.RequiredEventTypes);
        var evaluator = new Evaluator(plan, options, cancellationToken);
        await foreach (EventObject source in events.WithCancellation(cancellationToken).ConfigureAwait(false)) {
            cancellationToken.ThrowIfCancellationRequested();
            if (source == null) {
                throw new ArgumentException("Events cannot contain null values.", nameof(events));
            }
            EventTypeRecord? typed = projectionPlan == null
                ? null
                : EventTypeCatalog.CreateEventRule(source, projectionPlan);
            EventObservation observation = EventObservation.Create(source, typed);
            foreach (EventDetectionFinding finding in evaluator.Process(observation)) {
                cancellationToken.ThrowIfCancellationRequested();
                yield return finding;
            }
        }
        foreach (EventDetectionFinding finding in evaluator.Complete()) {
            cancellationToken.ThrowIfCancellationRequested();
            yield return finding;
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Materializes a bounded observation dry run for diagnostics and tests.</summary>
    public static EventDetectionExecutionResult Evaluate(
        IEnumerable<EventObservation> observations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null) => Evaluate(observations, plan, options, default);

    /// <summary>Materializes a bounded dry run with cancellation during collection, sorting, and rule evaluation.</summary>
    public static EventDetectionExecutionResult Evaluate(
        IEnumerable<EventObservation> observations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options,
        CancellationToken cancellationToken) {

        if (observations == null) {
            throw new ArgumentNullException(nameof(observations));
        }
        if (plan == null) {
            throw new ArgumentNullException(nameof(plan));
        }
        EventObservation[] snapshot = SnapshotBounded(observations, options?.MaximumObservations ?? EventDetectionLimits.MaximumObservations, cancellationToken);
        if (snapshot.Any(static observation => observation == null)) {
            throw new ArgumentException("Observations cannot contain null values.", nameof(observations));
        }
        SortCancellable(snapshot, CompareObservations, cancellationToken);
        EventDetectionCoverage coverage = options?.Coverage ?? EventDetectionCoverage.Unknown();
        EventDetectionFinding[] findings = StreamCore(snapshot, plan, options, cancellationToken).ToArray();
        return new EventDetectionExecutionResult(
            GetEvaluatedItems(snapshot, options?.MaximumObservations ?? EventDetectionLimits.MaximumObservations),
            findings,
            coverage);
    }

    /// <summary>Evaluates the observations that <see cref="EventDetectionInput"/> kept, in the order of a complete run.</summary>
    internal static EventDetectionExecutionResult EvaluateKept(
        List<EventObservation> kept,
        long unusedObservations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions options,
        CancellationToken cancellationToken = default) {

        EventObservation[] ordered = kept.ToArray();
        SortCancellable(ordered, CompareObservations, cancellationToken);
        EventDetectionFinding[] findings = StreamCore(ReadCompact(ordered), plan, options, cancellationToken, unusedObservations).ToArray();
        long limit = options.MaximumObservations;
        bool isLimitReached = limit > 0 && ordered.Length + unusedObservations > limit;
        return new EventDetectionExecutionResult(
            isLimitReached ? ordered.Take(ordered.Length - 1).ToArray() : ordered,
            findings,
            options.Coverage ?? EventDetectionCoverage.Unknown());
    }

    /// <summary>
    /// Evaluates like <see cref="EvaluateKept"/>, but returns each finding when it is made and lets go of the events
    /// that no rule needs any more. This empties <paramref name="kept"/>.
    /// </summary>
    internal static IEnumerable<EventDetectionFinding> StreamKept(
        List<EventObservation> kept,
        long unusedObservations,
        EventDetectionPlan plan,
        EventDetectionEngineOptions options,
        CancellationToken cancellationToken = default) {

        EventObservation?[] ordered = kept.ToArray();
        kept.Clear();
        kept.Capacity = 0;
        Array.Sort(ordered, CompareObservations);
        return StreamCore(Take(ordered), plan, options, cancellationToken, unusedObservations);

        static IEnumerable<EventObservation> Take(EventObservation?[] observations) {
            for (int index = 0; index < observations.Length; index++) {
                EventObservation observation = observations[index]!;
                observations[index] = null;
                yield return observation;
                // A rule that combines events can still hold it.
                observation.Compact();
            }
        }
    }

    /// <summary>Drops the fields of each event after its evaluation. A rule that needs them later reads them again.</summary>
    private static IEnumerable<EventObservation> ReadCompact(EventObservation[] observations) {
        foreach (EventObservation observation in observations) {
            yield return observation;
            observation.Compact();
        }
    }

    /// <summary>Projects raw events and materializes a bounded dry run.</summary>
    public static EventDetectionExecutionResult Evaluate(
        IEnumerable<EventObject> events,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null) => Evaluate(events, plan, options, default);

    /// <summary>Projects raw events and evaluates a bounded dry run with cancellation between processing steps.</summary>
    public static EventDetectionExecutionResult Evaluate(
        IEnumerable<EventObject> events,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options,
        CancellationToken cancellationToken) {

        if (events == null) {
            throw new ArgumentNullException(nameof(events));
        }
        if (plan == null) {
            throw new ArgumentNullException(nameof(plan));
        }
        EventObject[] snapshot = SnapshotBounded(events, options?.MaximumObservations ?? EventDetectionLimits.MaximumObservations, cancellationToken);
        if (snapshot.Any(static source => source == null)) {
            throw new ArgumentException("Events cannot contain null values.", nameof(events));
        }
        SortCancellable(snapshot, CompareEvents, cancellationToken);
        EventTypeProjectionPlan? projectionPlan = plan.RequiredEventTypes.Count == 0
            ? null
            : EventTypeCatalog.CompileProjectionPlan(plan.RequiredEventTypes);
        EventObservation[] observations = snapshot.Select(source => {
            cancellationToken.ThrowIfCancellationRequested();
            EventTypeRecord? typed = projectionPlan == null
                ? null
                : EventTypeCatalog.CreateEventRule(source, projectionPlan);
            return EventObservation.Create(source, typed);
        }).ToArray();
        EventDetectionFinding[] findings = StreamCore(observations, plan, options, cancellationToken).ToArray();
        return new EventDetectionExecutionResult(
            GetEvaluatedItems(observations, options?.MaximumObservations ?? EventDetectionLimits.MaximumObservations),
            findings,
            options?.Coverage ?? EventDetectionCoverage.Unknown());
    }

    private static T[] GetEvaluatedItems<T>(T[] snapshot, long maximumObservations) {
        if (maximumObservations == 0 || snapshot.LongLength <= maximumObservations) {
            return snapshot;
        }
        return snapshot.Take(checked((int)maximumObservations)).ToArray();
    }

    private static T[] SnapshotBounded<T>(IEnumerable<T> source, long maximumObservations, CancellationToken cancellationToken) {
        if (maximumObservations < 0) {
            throw new ArgumentOutOfRangeException(nameof(maximumObservations));
        }
        var snapshot = new List<T>();
        cancellationToken.ThrowIfCancellationRequested();
        foreach (T item in source) {
            cancellationToken.ThrowIfCancellationRequested();
            snapshot.Add(item);
            if (maximumObservations > 0 && snapshot.Count > maximumObservations) {
                break;
            }
        }
        cancellationToken.ThrowIfCancellationRequested();
        return snapshot.ToArray();
    }

    private static void SortCancellable<T>(T[] items, Comparison<T> comparison, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        if (!cancellationToken.CanBeCanceled) {
            Array.Sort(items, comparison);
            return;
        }
        try {
            Array.Sort(items, (left, right) => {
                cancellationToken.ThrowIfCancellationRequested();
                return comparison(left, right);
            });
        } catch (InvalidOperationException exception) when (
            exception.InnerException is OperationCanceledException && cancellationToken.IsCancellationRequested) {
            // Array.Sort wraps comparer exceptions. Preserve the cancellation contract.
            cancellationToken.ThrowIfCancellationRequested();
            throw;
        }
        cancellationToken.ThrowIfCancellationRequested();
    }

    internal static int CompareObservations(EventObservation? left, EventObservation? right) {
        if (ReferenceEquals(left, right)) {
            return 0;
        }
        if (left == null) {
            return -1;
        }
        if (right == null) {
            return 1;
        }
        int result = left.EventTimeUtc.CompareTo(right.EventTimeUtc);
        if (result != 0) {
            return result;
        }
        result = Nullable.Compare(left.RecordId, right.RecordId);
        return result != 0
            ? result
            : string.Compare(left.Identity, right.Identity, StringComparison.Ordinal);
    }

    private static int CompareEvents(EventObject? left, EventObject? right) {
        if (ReferenceEquals(left, right)) {
            return 0;
        }
        if (left == null) {
            return -1;
        }
        if (right == null) {
            return 1;
        }
        int result = left.TimeCreated.CompareTo(right.TimeCreated);
        if (result != 0) {
            return result;
        }
        result = Nullable.Compare(left.RecordId, right.RecordId);
        if (result != 0) {
            return result;
        }
        result = string.Compare(left.SourceComputer, right.SourceComputer, StringComparison.OrdinalIgnoreCase);
        if (result != 0) {
            return result;
        }
        result = string.Compare(left.OriginalLogName, right.OriginalLogName, StringComparison.OrdinalIgnoreCase);
        return result != 0 ? result : left.Id.CompareTo(right.Id);
    }

    /// <summary>Executes a reusable fixture and compares exact finding IDs and multiplicity.</summary>
    public static EventDetectionFixtureResult TestFixture(
        EventDetectionFixture fixture,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null) {

        if (fixture == null) {
            throw new ArgumentNullException(nameof(fixture));
        }
        string name = fixture.Name?.Trim() ?? string.Empty;
        if (name.Length == 0) {
            throw new ArgumentException("Fixture Name is required.", nameof(fixture));
        }
        EventObservation[] observations = (fixture.Observations ?? Array.Empty<EventObservation>()).ToArray();
        string[] expected = (fixture.ExpectedRuleIds ?? Array.Empty<string>())
            .Select(static id => id?.Trim() ?? string.Empty)
            .ToArray();
        if (observations.Any(static item => item == null) || expected.Any(static id => id.Length == 0)) {
            throw new ArgumentException("Fixture observations and expected rule IDs cannot contain null or empty values.", nameof(fixture));
        }
        return new EventDetectionFixtureResult(name, Evaluate(observations, plan, options), expected);
    }

}

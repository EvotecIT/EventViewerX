using EventViewerX.Native;
using EventViewerX.Reporting;

namespace EventViewerX.Storage;

public sealed partial class EventStore {
    /// <summary>Reads stored event rows as canonical detection observations without losing evidence identity.</summary>
    public async Task<EventStoreObservationReadResult> ReadObservationsAsync(
        EventStoreQuery query,
        CancellationToken cancellationToken = default) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        var observations = new List<EventObservation>();
        bool legacyIdentity = false;
        EventStoreRowReadResult read = await StreamRowsAsync(query, (row, token) => {
            token.ThrowIfCancellationRequested();
            EventObject source = RestoreSource(row);
            string identity = row.ObservationIdentity;
            if (string.IsNullOrWhiteSpace(identity)) {
                identity = EventCheckpointBoundaryIdentity.Create(source);
                legacyIdentity = true;
            }
            DateTime received = (row.ReceivedTimeUtc ?? row.StoredTimeUtc ?? row.TimeCreated).ToUniversalTime();
            DateTime processed = (row.ProcessedTimeUtc ?? row.StoredTimeUtc ?? received).ToUniversalTime();
            if (processed < received) {
                throw new InvalidDataException(
                    $"Stored observation '{identity}' has a processed time earlier than its received time.");
            }
            observations.Add(EventObservation.Restore(
                source,
                identity,
                string.IsNullOrWhiteSpace(row.Type) ? "Generic" : row.Type,
                row.Values,
                received,
                processed));
            return Task.CompletedTask;
        }, cancellationToken).ConfigureAwait(false);
        string? diagnostic = read.CompletenessDiagnostic;
        if (legacyIdentity) {
            const string legacy = "One or more legacy rows predate durable observation identities; deterministic fallback identities were reconstructed from retained metadata.";
            diagnostic = string.IsNullOrWhiteSpace(diagnostic) ? legacy : diagnostic + " " + legacy;
        }
        return new EventStoreObservationReadResult(
            observations,
            read.EventsScanned,
            read.ScanLimitReached,
            diagnostic);
    }

    /// <summary>
    /// Evaluates a stored historical window. Stateful rules replay the selected retained history from its
    /// beginning so previously consumed threshold and temporal evidence retains its continuous-run meaning.
    /// Query and evaluator bounds apply to replay input; exhausting a bound makes collection incomplete.
    /// </summary>
    public async Task<EventDetectionExecutionResult> EvaluateDetectionAsync(
        EventStoreQuery query,
        EventDetectionPlan plan,
        EventDetectionEngineOptions? options = null,
        CancellationToken cancellationToken = default) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        if (plan == null) {
            throw new ArgumentNullException(nameof(plan));
        }
        EventStoreQuery historical = query.Snapshot();
        DateTime? resultStart = historical.StartTime;
        if (resultStart.HasValue && plan.MaximumStatefulWindow > TimeSpan.Zero) {
            historical.StartTime = null;
        }
        EventDetectionEngineOptions bounds = options ?? new EventDetectionEngineOptions();
        long maximumObservations = bounds.MaximumObservations;
        // Retain at most one extra observation so the evaluator can report its own
        // bound without materializing a potentially unlimited history first.
        if (maximumObservations > 0 && maximumObservations < long.MaxValue) {
            long replayLimit = maximumObservations + 1;
            historical.MaxEvents = historical.MaxEvents > 0
                ? Math.Min(historical.MaxEvents, replayLimit)
                : replayLimit;
        }
        historical.Oldest = true;
        ApplySafeDetectionSelectors(historical, plan);
        EventStoreObservationReadResult read = await ReadObservationsAsync(historical, cancellationToken)
            .ConfigureAwait(false);
        EventDetectionCoverage coverage = bounds.Coverage ?? EventDetectionCoverage.Unknown();
        if (!read.IsComplete) {
            coverage = coverage.WithFailures(new[] {
                read.CompletenessDiagnostic ?? "The stored historical candidate window was not exhaustive."
            });
        }
        var engineOptions = new EventDetectionEngineOptions(
            maximumObservations,
            bounds.MaximumGroups,
            bounds.MaximumStateObservations,
            bounds.MaximumStateBytes,
            bounds.MaximumCandidateRules,
            coverage).WithAbsenceWindow(bounds.AbsenceWindow);
        EventDetectionExecutionResult evaluated = EventDetectionEngine.Evaluate(
            CombineTypes(read.Observations), plan, engineOptions, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return evaluated.From(resultStart);
    }

    /// <summary>
    /// A store has a row for each type under which an event was written. For the rules it is one event with several
    /// types, as it is when a log is read. The row without a type comes first, because it has the data of the event.
    /// </summary>
    private static IReadOnlyList<EventObservation> CombineTypes(IReadOnlyList<EventObservation> observations) {
        // Without a record ID, several events can have the same identity. Then rows of one type are different events.
        EventObservation[][] events = observations.GroupBy(static item => item.Identity, StringComparer.Ordinal)
            .SelectMany(static rows => rows.First().RecordId == null && rows.GroupBy(static row => row.TypeName, StringComparer.Ordinal).Any(static type => type.Skip(1).Any())
                ? rows.Select(static row => new[] { row })
                : new[] { rows.ToArray() }).ToArray();
        if (events.Length == observations.Count) {
            return observations;
        }
        return events.Select(static rows => {
            EventObservation first = Array.Find(rows, static row => row.TypeName == EventObservation.GenericTypeName) ?? rows[0];
            first.OtherTypes = rows.Where(row => row != first && row.TypeName != first.TypeName).ToArray();
            // A rule without a type reads one row, so the columns of your own definitions have to be there too.
            EventObservation[] own = first.OtherTypes.Where(static row => !Enum.TryParse(row.TypeName, out EventType _)).ToArray();
            if (own.Length == 0) { return first; }
            EventObservation combined = first.WithMissingFields(own);
            combined.OtherTypes = first.OtherTypes;
            return combined;
        }).ToArray();
    }

    private static void ApplySafeDetectionSelectors(EventStoreQuery query, EventDetectionPlan plan) {
        if (query.Types is not { Count: > 0 } && query.DefinitionNames is not { Count: > 0 } &&
            query.DefinitionSchemas is not { Count: > 0 }) {
            EventType[][] perRuleTypes = plan.Rules.Select(GetSafeRuleTypes).ToArray();
            if (perRuleTypes.Length > 0 && perRuleTypes.All(static types => types.Length > 0)) {
                query.Types = perRuleTypes.SelectMany(static types => types).Distinct().ToArray();
            }
        }
        if (query.EventIds is { Count: > 0 }) {
            return;
        }
        int[][] perRule = plan.Rules
            .Select(GetSafeRuleEventIds)
            .ToArray();
        if (perRule.Length > 0 && perRule.All(static ids => ids.Length > 0)) {
            query.EventIds = perRule.SelectMany(static ids => ids).Distinct().ToArray();
        }
    }

    private static EventType[] GetSafeRuleTypes(EventDetectionRuleDefinition rule) {
        if (rule.EventTypes.Count > 0) {
            return EventTypeCatalog.Expand(rule.EventTypes).ToArray();
        }
        if (rule.Steps.Count == 0) { return Array.Empty<EventType>(); }
        EventType[][] perStep = rule.Steps.Select(static step => EventTypeCatalog.Expand(step.EventTypes).ToArray()).ToArray();
        return perStep.All(static types => types.Length > 0)
            ? perStep.SelectMany(static types => types).Distinct().ToArray()
            : Array.Empty<EventType>();
    }

    private static int[] GetSafeRuleEventIds(EventDetectionRuleDefinition rule) {
        // Native source IDs can change while stored type identities remain valid.
        // Only IDs explicitly present in the historical plan can safely bound its scan.
        int[] baseIds = rule.EventIds.Distinct().ToArray();
        if (baseIds.Length > 0) {
            return baseIds;
        }
        if (rule.Steps.Count == 0) {
            return Array.Empty<int>();
        }
        int[][] stepIds = rule.Steps
            .Select(static step => step.EventIds.Distinct().ToArray())
            .ToArray();
        return stepIds.All(static ids => ids.Length > 0)
            ? stepIds.SelectMany(static ids => ids).Distinct().ToArray()
            : Array.Empty<int>();
    }

    private static EventObject RestoreSource(EventReportRow row) {
        var metadata = new NativeEventMetadata(
            row.Provider ?? string.Empty,
            providerId: null,
            row.EventId,
            qualifiers: null,
            row.LevelValue,
            task: null,
            opcode: null,
            row.AuditSucceeded switch {
                true => (long)Keywords.AuditSuccess,
                false => (long)Keywords.AuditFailure,
                _ => null
            },
            row.TimeCreated.ToUniversalTime(),
            row.RecordId,
            row.ActivityId,
            row.RelatedActivityId,
            row.ProcessId,
            row.ThreadId,
            row.SourceLog ?? string.Empty,
            row.SourceComputer ?? string.Empty,
            userId: null,
            version: null);
        var message = new NativeEventMessage(
            metadata,
            row.Message ?? string.Empty,
            row.Level ?? string.Empty,
            string.Empty,
            string.Empty,
            Array.Empty<string>(),
            bookmark: null,
            cultureName: string.Empty,
            string.IsNullOrWhiteSpace(row.Message)
                ? EventMessageRenderStatus.NotRequested
                : EventMessageRenderStatus.Rendered,
            renderErrorCode: 0);
        var source = new EventObject(
            message,
            row.CollectorComputer ?? string.Empty,
            row.ContainerLog ?? row.SourceLog ?? string.Empty) {
            QuerySourceKind = row.SourceKind
        };
        foreach (KeyValuePair<string, object?> value in row.Values) {
            source.Data[value.Key] = FormatStoredValue(value.Value);
        }
        return source;
    }

    private static string FormatStoredValue(object? value) {
        if (value == null) {
            return string.Empty;
        }
        if (value is DateTime dateTime) {
            return dateTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }
        if (value is DateTimeOffset offset) {
            return offset.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);
        }
        return Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
    }
}

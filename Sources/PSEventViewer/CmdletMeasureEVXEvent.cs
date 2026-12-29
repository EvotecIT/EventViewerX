using System.Globalization;

namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Computes bounded event counts, distinct values, first/last observations, rates, and time trends.</para>
/// <para type="description">Uses the shared deterministic aggregation contract for pipeline events and safe SQLite pushdown for stored history.</para>
/// <para type="description">A single EventReport preserves its source-coverage evidence. Individual pipeline rows have unknown completeness because a pipeline cannot prove that it contains the complete source query.</para>
/// </summary>
/// <example>
///   <summary>Count failed logons by account</summary>
///   <code>Get-EVXEvent -Type ADUserLogonFailed -TimePeriod Last24Hours | Measure-EVXEvent -GroupBy Who</code>
///   <para>Returns one completeness-aware aggregation result containing deterministic rows.</para>
/// </example>
/// <example>
///   <summary>Create an hourly stored trend</summary>
///   <code>Measure-EVXEvent -FromStore C:\EventViewerX\events.db -Preset AuthenticationHealth -Bucket Hour -GroupBy Type</code>
///   <para>Applies the exact weak-authentication preset predicate and uses SQLite pushdown only when the selected fields preserve the shared semantics.</para>
/// </example>
/// <example>
///   <summary>Count distinct source computers</summary>
///   <code>Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last7Days | Measure-EVXEvent -GroupBy Type -Measure 'Count', 'DistinctCount:SourceComputer:Sources'</code>
///   <para>String measure specifications use Operation:Field:OutputName:RateUnit and can be mixed with typed measure objects or hashtables.</para>
/// </example>
[OutputType(typeof(EventAggregationResult))]
[OutputType(typeof(EventStoreAggregationPlan))]
[Cmdlet(VerbsDiagnostic.Measure, "EVXEvent", DefaultParameterSetName = "Input")]
public sealed class CmdletMeasureEVXEvent : AsyncPSCmdlet {
    private object? _firstInput;
    private bool _hasFirstInput;
    private EventAggregationAccumulator? _accumulator;

    /// <summary>Event rows, typed EventViewerX records, or one EventReport to aggregate. Supply an EventReport alone to preserve its completeness envelope.</summary>
    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "Input")]
    public object? InputObject { get; set; }

    /// <summary>SQLite EventStore path.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Store")]
    [FileSystemPath]
    public string? FromStore { get; set; }

    /// <summary>Stored built-in event types to include.</summary>
    [Parameter(ParameterSetName = "Store")]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Stored monitoring preset whose event types and exact semantic predicate are applied together.</summary>
    [Parameter(ParameterSetName = "Store")]
    public EventMonitoringPreset? Preset { get; set; }

    /// <summary>Stored definition names to include.</summary>
    [Parameter(ParameterSetName = "Store")]
    public string[] DefinitionName { get; set; } = Array.Empty<string>();

    /// <summary>Stored event lower time boundary.</summary>
    [Parameter(ParameterSetName = "Store")]
    public DateTime? StartTime { get; set; }

    /// <summary>Stored event upper time boundary.</summary>
    [Parameter(ParameterSetName = "Store")]
    public DateTime? EndTime { get; set; }

    /// <summary>Stored source computers to include.</summary>
    [Parameter(ParameterSetName = "Store")]
    public string[] SourceComputer { get; set; } = Array.Empty<string>();

    /// <summary>Canonical dimensions forming each group key.</summary>
    [Parameter]
    public string[] GroupBy { get; set; } = Array.Empty<string>();

    /// <summary>Calendar trend bucket.</summary>
    [Parameter]
    public EventAggregationBucket Bucket { get; set; }

    /// <summary>Timezone used for calendar buckets. UTC enables stored pushdown.</summary>
    [Parameter]
    public string TimeZoneId { get; set; } = "UTC";

    /// <summary>Typed measures, hashtables, or Operation:Field:OutputName:RateUnit strings. Count is used by default.</summary>
    [Parameter]
    public object[] Measure { get; set; } = Array.Empty<object>();

    /// <summary>Maximum ranked groups returned. Zero returns every group.</summary>
    [Parameter]
    [ValidateRange(0, int.MaxValue)]
    public int Top { get; set; }

    /// <summary>Global or per-bucket top-N scope.</summary>
    [Parameter]
    public EventAggregationTopScope TopScope { get; set; } = EventAggregationTopScope.GlobalGroup;

    /// <summary>Measure output used for top-N ranking.</summary>
    [Parameter]
    public string? RankingMeasure { get; set; }

    /// <summary>Explicit unbucketed rate interval start.</summary>
    [Parameter]
    public DateTime? WindowStart { get; set; }

    /// <summary>Explicit unbucketed rate interval end.</summary>
    [Parameter]
    public DateTime? WindowEnd { get; set; }

    /// <summary>Maximum aggregation groups retained.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumGroups { get; set; } = 25000;

    /// <summary>Maximum distinct values retained per measure.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumDistinctValues { get; set; } = 100000;

    /// <summary>Maximum approximate managed aggregation-state bytes.</summary>
    [Parameter]
    [ValidateRange(1, long.MaxValue)]
    public long MaximumStateBytes { get; set; } = 64L * 1024L * 1024L;

    /// <summary>Returns the selected stored execution owner without aggregating.</summary>
    [Parameter(ParameterSetName = "Store")]
    public SwitchParameter Explain { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (ParameterSetName == "Input" && InputObject != null) {
            object value = PowerShellEventInput.Unwrap(InputObject)!;
            if (!_hasFirstInput) {
                _firstInput = value;
                _hasFirstInput = true;
                return Task.CompletedTask;
            }
            if (_firstInput is EventReport || value is EventReport) {
                throw new PSArgumentException(
                    "An EventReport must be supplied as the only pipeline input.",
                    nameof(InputObject));
            }
            _accumulator ??= CreatePipelineAccumulator(_firstInput!);
            if (_accumulator.CanAcceptRows) {
                _accumulator.Add(value is EventReportRow row
                    ? row
                    : EventReportEngine.CreateRow(value));
            }
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task EndProcessingAsync() {
        EventAggregationDefinition definition = CreateDefinition();
        if (ParameterSetName == "Store") {
            int selectors = (Type.Length > 0 ? 1 : 0) +
                            (DefinitionName.Length > 0 ? 1 : 0) +
                            (Preset.HasValue ? 1 : 0);
            if (selectors > 1) {
                throw new PSArgumentException(
                    "Type, DefinitionName, and Preset are mutually exclusive stored selectors.");
            }
            EventStoreQuery query = Preset.HasValue
                ? EventStoreQuery.ForPreset(Preset.Value)
                : new EventStoreQuery();
            if (!Preset.HasValue && Type.Length > 0) {
                query.Types = Type;
            }
            query.DefinitionNames = DefinitionName.Length == 0 ? null : DefinitionName;
            query.StartTime = StartTime;
            query.EndTime = EndTime;
            query.SourceComputers = SourceComputer.Length == 0 ? null : SourceComputer;
            query.MaxEvents = 0;
            if (Explain.IsPresent) {
                EventStoreAggregationPlan plan = await new EventStore(FromStore!)
                    .PlanAggregationAsync(query, definition, CancelToken)
                    .ConfigureAwait(false);
                WriteObject(plan);
                return;
            }
            EventAggregationResult stored = await new EventStore(FromStore!)
                .AggregateAsync(query, definition, CancelToken)
                .ConfigureAwait(false);
            WriteObject(stored);
            return;
        }
        EventAggregationResult result;
        if (_hasFirstInput && _accumulator == null && _firstInput is EventReport existingReport) {
            result = EventAggregationEngine.Aggregate(existingReport, definition);
        } else {
            if (_accumulator == null) {
                _accumulator = EventAggregationEngine.CreateAccumulator(
                    definition,
                    EventAggregationInputCompleteness.Unknown);
                if (_hasFirstInput) {
                    _accumulator.Add(_firstInput is EventReportRow row
                        ? row
                        : EventReportEngine.CreateRow(_firstInput!));
                }
            }
            result = _accumulator.Complete();
        }
        WriteObject(result);
    }

    private EventAggregationAccumulator CreatePipelineAccumulator(object first) {
        EventAggregationAccumulator accumulator = EventAggregationEngine.CreateAccumulator(
            CreateDefinition(),
            EventAggregationInputCompleteness.Unknown);
        accumulator.Add(first is EventReportRow row
            ? row
            : EventReportEngine.CreateRow(first));
        return accumulator;
    }

    private EventAggregationDefinition CreateDefinition() => new() {
        GroupBy = GroupBy,
        Bucket = Bucket,
        TimeZoneId = TimeZoneId,
        Measures = Measure.Length == 0
            ? new[] { new EventAggregationMeasure { Operation = EventAggregationOperation.Count, OutputName = "Count" } }
            : Measure.Select(ParseMeasure).ToArray(),
        Top = Top,
        TopScope = TopScope,
        RankingMeasure = RankingMeasure,
        WindowStart = Local(WindowStart),
        WindowEnd = Local(WindowEnd),
        MaximumGroups = MaximumGroups,
        MaximumDistinctValues = MaximumDistinctValues,
        MaximumStateBytes = MaximumStateBytes
    };

    /// <summary>A time without a zone means local time, as in StartTime.</summary>
    private static DateTime? Local(DateTime? value) =>
        value is { Kind: DateTimeKind.Unspecified } time ? DateTime.SpecifyKind(time, DateTimeKind.Local) : value;

    private static TimeSpan? ParseRateUnit(EventAggregationOperation operation, string? text) {
        if (string.IsNullOrWhiteSpace(text)) { return operation == EventAggregationOperation.Rate ? TimeSpan.FromHours(1) : null; }
        return DurationText.TryParse(text!, out TimeSpan unit)
            ? unit
            : throw new PSArgumentException($"The rate unit accepts {DurationText.Forms}, not '{text}'.", nameof(Measure));
    }

    private static EventAggregationMeasure ParseMeasure(object value) {
        while (value is PSObject wrapper && wrapper.BaseObject != value) {
            value = wrapper.BaseObject;
        }
        if (value is EventAggregationMeasure typed) {
            return typed;
        }
        if (value is string text) {
            string[] parts = text.Split(new[] { ':' }, 4);
            if (!Enum.TryParse(parts[0], ignoreCase: true, out EventAggregationOperation operation) ||
                !Enum.IsDefined(typeof(EventAggregationOperation), operation)) {
                throw new PSArgumentException($"Unknown aggregation operation '{parts[0]}'.", nameof(Measure));
            }
            return new EventAggregationMeasure {
                Operation = operation,
                Field = parts.Length > 1 && parts[1].Length > 0 ? parts[1] : null,
                OutputName = parts.Length > 2 && parts[2].Length > 0 ? parts[2] : null,
                RateUnit = ParseRateUnit(operation, parts.Length > 3 ? parts[3] : null)
            };
        }
        if (value is IDictionary dictionary) {
            string operationText = Convert.ToString(dictionary["Operation"], CultureInfo.InvariantCulture) ?? string.Empty;
            if (!Enum.TryParse(operationText, ignoreCase: true, out EventAggregationOperation operation) ||
                !Enum.IsDefined(typeof(EventAggregationOperation), operation)) {
                throw new PSArgumentException("A measure hashtable requires a valid Operation.", nameof(Measure));
            }
            string? nullsText = Convert.ToString(dictionary["Nulls"], CultureInfo.InvariantCulture);
            EventAggregationNullPolicy nulls = string.IsNullOrWhiteSpace(nullsText)
                ? EventAggregationNullPolicy.Exclude
                : Enum.TryParse(nullsText, ignoreCase: true, out EventAggregationNullPolicy parsedNulls) &&
                  Enum.IsDefined(typeof(EventAggregationNullPolicy), parsedNulls)
                    ? parsedNulls
                    : throw new PSArgumentException("A measure hashtable contains an invalid Nulls value.", nameof(Measure));
            string? rateText = Convert.ToString(dictionary["RateUnit"], CultureInfo.InvariantCulture);
            return new EventAggregationMeasure {
                Operation = operation,
                Field = Convert.ToString(dictionary["Field"], CultureInfo.InvariantCulture),
                OutputName = Convert.ToString(dictionary["OutputName"], CultureInfo.InvariantCulture),
                Nulls = nulls,
                RateUnit = ParseRateUnit(operation, rateText)
            };
        }
        throw new PSArgumentException(
            "Measure values must be EventAggregationMeasure objects, hashtables, or Operation:Field:OutputName:RateUnit strings.",
            nameof(Measure));
    }
}

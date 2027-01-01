using System.Globalization;

namespace PSEventViewer;

/// <summary>Counts events: how many, how often, by whom and when.</summary>
/// <para>Returns totals, groups, distinct values, the first and last time, rates and trends over time, for events from the pipeline or from an event store. A store does the counting itself, so large histories stay fast.</para>
/// <para>For a report object, the result also says whether all sources were read. For single events from a pipeline that is unknown, because nobody can tell whether some are missing.</para>
/// <example>
///   <summary>Count failed logons by account</summary>
///   <code>Get-EVXEvent -Type ADUserLogonFailed -TimePeriod Last24Hours | Measure-EVXEvent -GroupBy ObjectAffected</code>
///   <para>Returns a row for each account with its number of failed sign-ins.</para>
/// </example>
/// <example>
///   <summary>Create an hourly stored trend</summary>
///   <code>Measure-EVXEvent -FromStore C:\EventViewerX\events.db -Preset AuthenticationHealth -Bucket Hour -GroupBy Type</code>
///   <para>Counts the events of the preset for every hour, from an event store.</para>
/// </example>
/// <example>
///   <summary>Count distinct source computers</summary>
///   <code>Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last7Days | Measure-EVXEvent -GroupBy Type -Measure 'Count', 'DistinctCount:SourceComputer:Sources'</code>
///   <para>A measure is written as Operation:Field:OutputName:RateUnit. Hashtables work too.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md">Show-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Watch-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Export-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[OutputType(typeof(EventAggregationResult))]
[OutputType(typeof(EventStoreAggregationPlan))]
[Cmdlet(VerbsDiagnostic.Measure, "EVXEvent", DefaultParameterSetName = "Input")]
public sealed class CmdletMeasureEVXEvent : AsyncPSCmdlet {
    private object? _firstInput;
    private bool _hasFirstInput;
    private EventAggregationAccumulator? _accumulator;
    private EventAggregationDefinition? _definition;

    /// <summary>Events to count, or one report. Only a report can say whether all sources were read.</summary>
    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "Input")]
    public object? InputObject { get; set; }

    /// <summary>SQLite EventStore path.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Store")]
    [FileSystemPath]
    [Selection(LeaveOutTo = "read the logs")]
    public string? FromStore { get; set; }

    /// <summary>Stored built-in event types to include.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Preset whose events to count in the store.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public EventMonitoringPreset? Preset { get; set; }

    /// <summary>Stored definition names to include.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public string[] DefinitionName { get; set; } = Array.Empty<string>();

    /// <summary>Stored event lower time boundary.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Stored event upper time boundary.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Stored source computers to include.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public string[] SourceComputer { get; set; } = Array.Empty<string>();

    /// <summary>Fields to group by, such as Who or Computer.</summary>
    [Parameter]
    public string[] GroupBy { get; set; } = Array.Empty<string>();

    /// <summary>Calendar trend bucket.</summary>
    [Parameter]
    public EventAggregationBucket Bucket { get; set; }

    /// <summary>Time zone for hours and days. UTC is the fastest for a store.</summary>
    [Parameter]
    public string TimeZoneId { get; set; } = "UTC";

    /// <summary>What to calculate, as Operation:Field:OutputName:RateUnit or a hashtable. Without it, the number of events.</summary>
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

    /// <summary>Start of the time range for a rate without buckets.</summary>
    [Parameter]
    public DateTime? WindowStart { get; set; }

    /// <summary>End of the time range for a rate without buckets.</summary>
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
                _accumulator.Add(CreateRow(value, _definition!));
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
                    _accumulator.Add(CreateRow(_firstInput!, definition));
                }
            }
            result = _accumulator.Complete();
        }
        WriteObject(result);
    }

    private EventAggregationAccumulator CreatePipelineAccumulator(object first) {
        _definition = CreateDefinition();
        EventAggregationAccumulator accumulator = EventAggregationEngine.CreateAccumulator(
            _definition,
            EventAggregationInputCompleteness.Unknown);
        accumulator.Add(CreateRow(first, _definition));
        return accumulator;
    }

    /// <summary>Refuses an event that was read without a field to count. Its empty value would make the result wrong.</summary>
    private static EventReportRow CreateRow(object value, EventAggregationDefinition definition) {
        if (value is EventReportRow row) {
            return row;
        }
        if (PowerShellEventInput.Source(value) is EventObject source && EventAggregationReadMode.FindProblem(
                definition, source.ReadMode, generic: value is EventObject, (value as CustomEventRecord)?.Definition) is string problem) {
            throw new PSArgumentException(problem + " Set -ReadMode of the command that reads the events.", nameof(InputObject));
        }
        return EventReportEngine.CreateRow(value);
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

    private static EventAggregationMeasure ParseMeasure(object value) {
        while (value is PSObject wrapper && wrapper.BaseObject != value) {
            value = wrapper.BaseObject;
        }
        if (value is EventAggregationMeasure typed) {
            return typed;
        }
        if (value is string text) {
            if (EventAggregationMeasure.TryParse(text, out EventAggregationMeasure? measure, out string? wrongOperation, out string? wrongUnit)) {
                return measure!;
            }
            throw new PSArgumentException(wrongUnit != null
                ? $"The rate unit accepts {DurationText.Forms}, not '{wrongUnit}'."
                : $"Unknown aggregation operation '{wrongOperation}'.", nameof(Measure));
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
            if (!EventAggregationMeasure.TryParse($"{operation}:::{rateText}", out EventAggregationMeasure? measure, out _, out string? wrongUnit)) {
                throw new PSArgumentException($"The rate unit accepts {DurationText.Forms}, not '{wrongUnit}'.", nameof(Measure));
            }
            measure!.Field = Convert.ToString(dictionary["Field"], CultureInfo.InvariantCulture);
            measure.OutputName = Convert.ToString(dictionary["OutputName"], CultureInfo.InvariantCulture);
            measure.Nulls = nulls;
            return measure;
        }
        throw new PSArgumentException(
            "Measure values must be EventAggregationMeasure objects, hashtables, or Operation:Field:OutputName:RateUnit strings.",
            nameof(Measure));
    }
}

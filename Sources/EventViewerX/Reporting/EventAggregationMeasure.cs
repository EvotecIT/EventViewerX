namespace EventViewerX.Reporting;

/// <summary>Typed descriptor for one aggregation measure.</summary>
public sealed class EventAggregationMeasure {
    /// <summary>Aggregation operation.</summary>
    public EventAggregationOperation Operation { get; set; } = EventAggregationOperation.Count;

    /// <summary>Semantic field operand. Count and Rate do not require one.</summary>
    public string? Field { get; set; }

    /// <summary>Unique result field name. A stable name is generated when omitted.</summary>
    public string? OutputName { get; set; }

    /// <summary>Null participation for operand-based measures.</summary>
    public EventAggregationNullPolicy Nulls { get; set; } = EventAggregationNullPolicy.Exclude;

    /// <summary>Rate unit. Required for Rate and ignored by other operations.</summary>
    public TimeSpan? RateUnit { get; set; }

    /// <summary>Reads OPERATION:FIELD:NAME:UNIT, where the later parts can be left out. A rate without a unit is per hour.</summary>
    /// <param name="text">Text from a command.</param>
    /// <param name="measure">The measure, or null when a part is wrong.</param>
    /// <param name="wrongOperation">The operation when it is not known.</param>
    /// <param name="wrongUnit">The unit when it is not a time.</param>
    internal static bool TryParse(string text, out EventAggregationMeasure? measure, out string? wrongOperation, out string? wrongUnit) {
        measure = null;
        wrongOperation = null;
        wrongUnit = null;
        string[] parts = text.Split(new[] { ':' }, 4);
        string? Part(int index) => parts.Length > index && parts[index].Length > 0 ? parts[index] : null;
        if (!Enum.TryParse(parts[0], ignoreCase: true, out EventAggregationOperation operation) ||
            !Enum.IsDefined(typeof(EventAggregationOperation), operation)) {
            wrongOperation = parts[0];
            return false;
        }
        TimeSpan? unit = operation == EventAggregationOperation.Rate ? TimeSpan.FromHours(1) : null;
        if (Part(3) is string typed) {
            if (!DurationText.TryParse(typed, out TimeSpan parsed)) {
                wrongUnit = typed;
                return false;
            }
            unit = parsed;
        }
        measure = new EventAggregationMeasure { Operation = operation, Field = Part(1), OutputName = Part(2), RateUnit = unit };
        return true;
    }
}

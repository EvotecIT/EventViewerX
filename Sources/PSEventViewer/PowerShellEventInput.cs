namespace PSEventViewer;

/// <summary>Reads the events that other commands of this module send through the pipeline.</summary>
internal static class PowerShellEventInput {
    internal const string WithoutFields =
        "The events were read without their fields, so rules that look at fields can't match them. Add -ReadMode StructuredDataAndMessage to Get-EVXEvent.";

    internal static object? Unwrap(object? value) {
        while (value is PSObject wrapper && wrapper.BaseObject != value) { value = wrapper.BaseObject; }
        return value;
    }

    /// <summary>Tells whether a value is null or the result of a command that returned nothing.</summary>
    internal static bool IsNull(object? value) =>
        value == null || ReferenceEquals(value, System.Management.Automation.Internal.AutomationNull.Value);

    /// <summary>Returns the raw event behind a typed, custom or stored record, or null when the value is something else.</summary>
    internal static EventObject? Source(object? value) => value switch {
        EventObject raw => raw,
        EventTypeRecord typed => typed.SourceEvent,
        CustomEventRecord custom => custom.SourceEvent,
        EventObservation observation => observation.SourceEvent,
        _ => null
    };

    internal static bool LacksFields(object? value) => Source(value)?.ReadMode is EventReadMode.Metadata or EventReadMode.Message;

    /// <summary>Creates what detection rules evaluate, with the typed properties that the plan needs.</summary>
    internal static EventObservation Observe(object? value, EventTypeProjectionPlan? projection) => value switch {
        EventObservation observation => observation,
        CustomEventRecord custom => EventObservation.FromCustomRecord(custom),
        EventTypeRecord typed when projection == null => EventObservation.Create(typed.SourceEvent, typed),
        _ => Source(value) is EventObject source
            ? EventObservation.Create(source, projection)
            : throw Unsupported(value)
    };

    internal static PSArgumentException Unsupported(object? value) => new(value is EventReportRow
        ? "Rows of an event store can't be piped here. Use Invoke-EVXDetection -FromStore."
        : $"InputObject must be an event from Get-EVXEvent, not {value?.GetType().Name ?? "null"}.");

    internal static EventTypeProjectionPlan? Projection(EventDetectionPlan? plan) =>
        plan == null || plan.RequiredEventTypes.Count == 0 ? null : EventTypeCatalog.CompileProjectionPlan(plan.RequiredEventTypes);
}

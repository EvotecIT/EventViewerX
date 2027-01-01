namespace EventViewerX.Reporting;

/// <summary>Knows how much of an event has to be read to group and measure it.</summary>
internal static class EventAggregationReadMode {
    // What a row has without the event data. Every other name can only be a field of the event.
    private static readonly HashSet<string> RowFields = new(
        new EventReportRow { Type = "Generic" }.ToNormalizedDictionary().Keys, StringComparer.OrdinalIgnoreCase);

    // Windows gives the name of a level together with the message.
    private static readonly HashSet<string> NamedWithMessage = new(StringComparer.OrdinalIgnoreCase) {
        nameof(EventReportRow.Message), nameof(EventReportRow.Level), nameof(EventObject.LevelDisplayName)
    };

    /// <summary>Returns the fastest mode that has every field. Typed events and definitions keep the mode of the request.</summary>
    internal static EventReadMode Choose(EventReportRequest request, EventAggregationDefinition definition) {
        if (request.Types is { Count: > 0 } || request.Definition != null) {
            return request.ReadMode;
        }
        string[] fields = GetFields(definition).ToArray();
        bool data = fields.Any(static field => !RowFields.Contains(field));
        return fields.Any(NamedWithMessage.Contains)
            ? data ? EventReadMode.StructuredDataAndMessage : EventReadMode.Message
            : data ? EventReadMode.StructuredData : EventReadMode.Metadata;
    }

    /// <summary>Returns why the mode can't measure these fields, or null when it can. A count of empty values would look right.</summary>
    internal static string? FindProblem(
        EventAggregationDefinition definition, EventReadMode readMode, bool generic, EventDefinition? eventDefinition = null) {

        bool fields = EventReadModeValidation.HasFields(readMode) || readMode == EventReadMode.RawXml;
        bool message = EventReadModeValidation.HasMessage(readMode);
        if (fields && message) {
            return null;
        }
        foreach (string field in GetFields(definition)) {
            if (!message && EventReadModeValidation.ComesFromMessage(field, eventDefinition)) {
                return $"'{field}' needs the message, which ReadMode {readMode} leaves out. Use {(generic ? "Message, StructuredDataAndMessage or Full" : "StructuredDataAndMessage or Full")}.";
            }
            if (!fields && generic && !RowFields.Contains(field)) {
                return $"'{field}' is a field of the event data, which ReadMode {readMode} leaves out. Use StructuredData, StructuredDataAndMessage or Full.";
            }
        }
        return null;
    }

    internal static void Ensure(EventReportRequest request, EventAggregationDefinition definition) {
        bool generic = request.Types is not { Count: > 0 } && request.Definition == null;
        if (FindProblem(definition, request.ReadMode, generic, request.Definition) is string problem) {
            throw new ArgumentException(problem, nameof(request));
        }
    }

    private static IEnumerable<string> GetFields(EventAggregationDefinition definition) =>
        (definition.GroupBy ?? Array.Empty<string>())
            .Concat((definition.Measures ?? Array.Empty<EventAggregationMeasure>()).Select(static measure => measure?.Field!))
            .Where(static field => !string.IsNullOrWhiteSpace(field))
            .Select(static field => field.Trim());
}

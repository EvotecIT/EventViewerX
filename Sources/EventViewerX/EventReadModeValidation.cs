namespace EventViewerX;

internal static class EventReadModeValidation {
    internal static void EnsureDefined(
        EventReadMode readMode,
        string parameterName) {

        if (!Enum.IsDefined(
                typeof(EventReadMode),
                readMode)) {
            throw new ArgumentOutOfRangeException(
                parameterName,
                readMode,
                "The event read mode is not supported.");
        }
    }

    internal static bool HasFields(EventReadMode readMode) =>
        readMode is EventReadMode.StructuredData or EventReadMode.StructuredDataAndMessage or EventReadMode.Full;

    internal static bool HasMessage(EventReadMode readMode) =>
        readMode is EventReadMode.Message or EventReadMode.StructuredDataAndMessage or EventReadMode.Full;

    // What an event only knows after Windows wrote its message.
    private static readonly HashSet<string> MessageProperties = new(StringComparer.OrdinalIgnoreCase) {
        nameof(EventObject.Message),
        nameof(EventObject.MessageSubject),
        nameof(EventObject.MessageData),
        nameof(EventObject.TaskDisplayName),
        nameof(EventObject.OpcodeDisplayName),
        nameof(EventObject.KeywordsDisplayNames)
    };

    /// <summary>Whether a field of a built-in type or of a definition is taken from the message.</summary>
    internal static bool ComesFromMessage(string field, EventDefinition? definition) {
        EventDefinitionField? own = definition?.Fields.FirstOrDefault(item =>
            string.Equals(item.Name, field, StringComparison.OrdinalIgnoreCase) ||
            item.Aliases?.Contains(field, StringComparer.OrdinalIgnoreCase) == true);
        return own == null
            ? string.Equals(field, nameof(EventObject.Message), StringComparison.OrdinalIgnoreCase)
            : own.Source is EventFieldSource.Message or EventFieldSource.MessageData ||
              own.Source == EventFieldSource.Metadata && MessageProperties.Contains(own.SourceName);
    }

    /// <summary>Returns the first field of a filter that needs the message when the mode leaves it out.</summary>
    internal static string? FindUnreadMessageField(EventPredicate? predicate, EventReadMode readMode, EventDefinition? definition) =>
        predicate == null || HasMessage(readMode)
            ? null
            : predicate.GetFields().FirstOrDefault(field => ComesFromMessage(field, definition));

    /// <summary>Refuses a filter on the message when the mode leaves it out, because every message would be empty.</summary>
    internal static void EnsureMessage(EventPredicate? predicate, EventReadMode readMode, EventDefinition? definition, string parameterName) {
        if (FindUnreadMessageField(predicate, readMode, definition) is string field) {
            throw new ArgumentException(
                $"The filter on '{field}' needs the message, so ReadMode must be StructuredDataAndMessage or Full.",
                parameterName);
        }
    }

    /// <summary>Refuses to read typed events without their fields, which would only be empty. Raw XML holds them too.</summary>
    internal static void EnsureFields(EventReadMode readMode, string parameterName) {
        EnsureDefined(readMode, parameterName);
        if (!HasFields(readMode) && readMode != EventReadMode.RawXml) {
            throw new ArgumentException(
                "Typed events need their fields, so ReadMode must be StructuredData, StructuredDataAndMessage, Full, or RawXml.",
                parameterName);
        }
    }
}

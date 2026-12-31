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

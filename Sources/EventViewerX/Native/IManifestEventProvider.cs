namespace EventViewerX.Native;

internal interface IManifestEventProvider {
    ManifestEventNativeResult Write(
        ManifestEventDefinition definition,
        IReadOnlyList<object?> payload,
        Guid? activityId,
        Guid? relatedActivityId);
}

/// <summary>Native status of one write and whether anything was collecting the event.</summary>
internal readonly struct ManifestEventNativeResult {
    internal ManifestEventNativeResult(uint status, bool hasListener) {
        Status = status;
        HasListener = hasListener;
    }

    internal uint Status { get; }

    internal bool HasListener { get; }
}

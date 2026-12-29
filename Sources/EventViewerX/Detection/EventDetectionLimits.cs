namespace EventViewerX;

/// <summary>The default bounds of a detection run, shared by the library, the module and the command-line tool.</summary>
internal static class EventDetectionLimits {
    internal const long MaximumObservations = 1_000_000;
    internal const int MaximumGroups = 25_000;
    internal const int MaximumStateObservations = 250_000;
    internal const long MaximumStateBytes = 256L * 1024 * 1024;
    internal const int MaximumCandidateRules = 10_000;
}

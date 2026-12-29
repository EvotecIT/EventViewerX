namespace EventViewerX;

/// <summary>Controls a stream of events that are still arriving.</summary>
public sealed class EventWatchOptions {
    /// <summary>
    /// Returns the matching events that are already in the logs first, then the new ones.
    /// Type and definition queries with a start time or period do this without the option.
    /// </summary>
    public bool IncludeExisting { get; set; }

    /// <summary>
    /// Receives every log or computer that can't be watched, one call at a time but on any thread. The others stay
    /// watched, and the stream ends when none is left. Without a handler the first such failure ends the stream with
    /// its exception.
    /// </summary>
    public Action<EventLogSubscriptionFailure>? FailureHandler { get; set; }

    internal EventWatchOptions Copy(bool includeExisting) => new() {
        IncludeExisting = IncludeExisting || includeExisting,
        FailureHandler = FailureHandler
    };
}

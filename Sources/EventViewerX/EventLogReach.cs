namespace EventViewerX;

/// <summary>
/// Answers whether a log still has everything from a requested start. Every reader that continues by itself uses it, so that
/// they agree on what a gap is.
/// </summary>
/// <remarks>
/// A log numbers its events from 1, and a full log drops the oldest ones. So nothing was dropped while the log starts with
/// position 1, no matter how new that event is. Otherwise the events before the oldest one are gone, and nobody can tell
/// whether they were written before or after the start. They only count as old when the oldest event that is left is older
/// than the start. A cleared log goes on with its numbers, so it looks the same as a full one.
/// </remarks>
internal static class EventLogReach {
    private const long FirstPosition = 1;

    /// <summary>Whether events since a time may be gone.</summary>
    /// <param name="oldestPosition">Position of the oldest event, or null when the log is empty.</param>
    /// <param name="oldestTimeUtc">Time of the oldest event.</param>
    /// <param name="sinceUtc">Time from which events are wanted.</param>
    internal static bool MayLackEventsSince(long? oldestPosition, DateTime? oldestTimeUtc, DateTime sinceUtc) =>
        oldestPosition > FirstPosition && oldestTimeUtc > sinceUtc;

    /// <summary>Whether events directly after a position are gone.</summary>
    /// <param name="position">Last position that was read, or null when the log was empty then.</param>
    /// <param name="oldestPosition">Position of the oldest event now, or null when the log is empty.</param>
    internal static bool LacksEventsAfter(long? position, long? oldestPosition) => oldestPosition > (position ?? FirstPosition - 1) + 1;

    /// <summary>Says that events since a time may be gone.</summary>
    internal static string Describe(string logName, string computer, DateTime oldestTimeUtc, DateTime sinceUtc) =>
        $"The log {logName} on {computer} goes back only to {oldestTimeUtc.ToLocalTime():g}, so events since {sinceUtc.ToLocalTime():g} may be missing.";
}

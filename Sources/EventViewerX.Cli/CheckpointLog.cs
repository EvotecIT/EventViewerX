using System.Globalization;
using EventViewerX.Native;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

/// <summary>Checks that a log still has the event at which a saved checkpoint stopped.</summary>
internal static class CheckpointLog {
    // Clocks differ between the computers that forward events and the one that saves the checkpoint.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromMinutes(10);

    // Each read takes one event. Without a limit, a computer that stops answering would hold a scheduled run forever.
    private const int ReadTimeoutMilliseconds = 30_000;

    /// <summary>Returns the oldest or newest event of a log with its bookmark, or null when the log is empty.</summary>
    internal static EventObject? ReadEdge(string? machineName, string logName, bool oldest, CancellationToken cancellationToken) =>
        EventLogEngine.ReadChannel(new EventLogChannelQuery(logName) {
            MachineName = machineName,
            RemoteReadTimeoutMilliseconds = ReadTimeoutMilliseconds,
            Oldest = oldest,
            MaxEvents = 1,
            ReadMode = EventReadMode.Metadata,
            IncludeBookmark = true
        }, cancellationToken).FirstOrDefault();

    /// <summary>
    /// Describes the event at which a checkpoint stops. The position belongs to it, because earlier versions move a checkpoint
    /// without changing this value, and it then says nothing about the new position.
    /// </summary>
    internal static string? CreateIdentity(EventObject eventObject, string logName) =>
        EventCheckpointBoundary.GetPosition(eventObject) is long position
            ? position.ToString(CultureInfo.InvariantCulture) + ":" + EventCheckpointBoundaryIdentity.Create(eventObject, logName)
            : null;

    /// <summary>Returns the position of a checkpoint in the log, or null when the log was empty.</summary>
    internal static long? GetPosition(EventStoreCheckpoint saved) =>
        string.IsNullOrWhiteSpace(saved.BookmarkXml) ? saved.RecordId : EventBookmarkXml.GetRecordId(saved.BookmarkXml!);

    /// <summary>Fails when events after the checkpoint are missing, or when the log is another one than before.</summary>
    /// <exception cref="InvalidDataException">The checkpoint can't be continued without skipping events.</exception>
    internal static void Validate(
        string? machineName, string logName, EventStoreCheckpoint saved, EventObject? newest, CancellationToken cancellationToken) {

        if (GetPosition(saved) is not long position) {
            return;
        }
        long? newestPosition = newest == null ? null : EventCheckpointBoundary.GetPosition(newest);
        EventObject? boundary = newest;
        if (newestPosition != position) {
            boundary = null;
            // An event can be overwritten between the two reads. The log then starts later the second time.
            for (int attempt = 0; attempt < 2 && boundary == null; attempt++) {
                EventObject? oldest = ReadEdge(machineName, logName, oldest: true, cancellationToken);
                long? oldestPosition = oldest == null ? null : EventCheckpointBoundary.GetPosition(oldest);
                new EventStoreCheckpoint { RecordId = position }.ValidateAvailableRange(oldestPosition, newestPosition);
                if (oldestPosition > position) {
                    return;
                }
                boundary = EventCheckpointBoundary.Find(
                    new EventLogChannelQuery(logName) { MachineName = machineName, RemoteReadTimeoutMilliseconds = ReadTimeoutMilliseconds },
                    position, cancellationToken);
            }
        }
        if (boundary == null) {
            throw new InvalidDataException($"The event of checkpoint {position} is no longer in the log; the channel was cleared or replaced.");
        }
        if (string.IsNullOrWhiteSpace(saved.BookmarkXml) &&
            (ForwardedEventsQuerySafety.IsForwardedLog(logName) || boundary.RecordId != position)) {
            throw new InvalidDataException(
                $"Checkpoint {position} has no bookmark. It is a record ID of a source computer, and '{logName}' has the events of several computers, so the place to continue is unknown.");
        }
        bool isSame = saved.BoundaryIdentity?.StartsWith(position.ToString(CultureInfo.InvariantCulture) + ":", StringComparison.Ordinal) == true
            ? string.Equals(saved.BoundaryIdentity, CreateIdentity(boundary, logName), StringComparison.Ordinal)
            // Checkpoints of earlier versions have only the time they were saved.
            : saved.UpdatedAtUtc == default || boundary.TimeCreated.ToUniversalTime() <= saved.UpdatedAtUtc.ToUniversalTime() + ClockTolerance;
        if (!isSame) {
            throw new InvalidDataException($"The log has another event at checkpoint {position} than before; the channel was cleared or replaced.");
        }
    }

    /// <summary>Checks a checkpoint. False means that the user accepts a gap and reading starts with the oldest event that is left.</summary>
    /// <param name="machineName">Computer with the log, or null for this one.</param>
    /// <param name="logName">Log of the checkpoint.</param>
    /// <param name="saved">Checkpoint to continue.</param>
    /// <param name="newest">Newest event of the log when the caller already read it.</param>
    /// <param name="acceptGap">Whether --ignore-stale-bookmark was used.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    internal static async Task<bool> CanContinueAsync(
        string? machineName, string logName, EventStoreCheckpoint saved, EventObject? newest, bool acceptGap, CancellationToken cancellationToken) {

        try {
            Validate(machineName, logName, saved, newest ?? ReadEdge(machineName, logName, oldest: false, cancellationToken), cancellationToken);
            return true;
        } catch (InvalidDataException exception) {
            string computer = string.IsNullOrWhiteSpace(machineName) ? Environment.MachineName : machineName!;
            if (!acceptGap) {
                throw new InvalidDataException(
                    $"'{logName}' on {computer}: {exception.Message} Use --ignore-stale-bookmark to continue with the oldest event that is left.",
                    exception);
            }
            await Console.Error.WriteLineAsync(
                $"'{logName}' on {computer}: {exception.Message} Continuing with the oldest event that is left.").ConfigureAwait(false);
            return false;
        }
    }
}

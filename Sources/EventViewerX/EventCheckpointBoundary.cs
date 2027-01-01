using EventViewerX.Native;

namespace EventViewerX;

/// <summary>
/// Finds the event at a saved position of a live log. Every checkpoint is checked with it, because a log that was deleted
/// and created again can soon have as many events as before. Its numbers then look right, but belong to other events.
/// </summary>
internal static class EventCheckpointBoundary {
    /// <summary>Returns the event at a position, or null when the log no longer has one there.</summary>
    /// <param name="source">Names the log and how to connect to it. The rest of the query is set here.</param>
    /// <param name="position">Number of the event in this log. The bookmark has it, and a forwarded event has another record ID.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    internal static EventObject? Find(EventLogChannelQuery source, long position, CancellationToken cancellationToken) {
        source.XPath = "*";
        source.Oldest = true;
        source.MaxEvents = 1;
        source.ReadMode = EventReadMode.Metadata;
        source.IncludeBookmark = true;
        source.BookmarkXml = EventBookmarkXml.Create(source.LogName, position);
        source.BookmarkOffset = 0;
        // Windows then goes to the next event when there is none at the position.
        source.StrictBookmark = false;
        EventObject? found = EventLogEngine.ReadChannel(source, cancellationToken).FirstOrDefault();
        return found != null && GetPosition(found) == position ? found : null;
    }

    /// <summary>Returns the event at a position of a saved file, or null when the file has none there.</summary>
    internal static EventObject? Find(EventLogFileQuery source, long position, CancellationToken cancellationToken) {
        source.XPath = "*";
        source.Oldest = true;
        source.MaxEvents = 1;
        source.ReadMode = EventReadMode.Metadata;
        source.IncludeBookmark = true;
        source.BookmarkXml = EventBookmarkXml.Create(source.Path, position);
        source.BookmarkOffset = 0;
        source.StrictBookmark = false;
        EventObject? found = EventLogEngine.ReadFile(source, cancellationToken).FirstOrDefault();
        return found != null && GetPosition(found) == position ? found : null;
    }

    /// <summary>Position in the log of an event that was read with its bookmark.</summary>
    internal static long? GetPosition(EventObject eventObject) =>
        eventObject.BookmarkXml is string bookmark ? EventBookmarkXml.GetRecordId(bookmark) : null;
}

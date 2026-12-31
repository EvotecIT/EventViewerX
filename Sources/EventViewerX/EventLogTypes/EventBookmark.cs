namespace EventViewerX;

/// <summary>Position of an event in its log. A query can continue after it.</summary>
public sealed class EventBookmark {
    /// <summary>Creates a bookmark from the XML Windows writes for it.</summary>
    /// <param name="bookmarkXml">Bookmark XML, for example <see cref="EventObject.BookmarkXml"/> of an earlier event.</param>
    public EventBookmark(string bookmarkXml) {
        BookmarkXml = bookmarkXml ?? throw new ArgumentNullException(nameof(bookmarkXml));
    }

    /// <summary>Bookmark XML that Windows and other programs understand.</summary>
    public string BookmarkXml { get; }
}

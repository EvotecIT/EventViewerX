using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
#if NET472
using System.Runtime.Serialization;
#endif
using System.Xml.Linq;

namespace EventViewerX.Native;

/// <summary>
/// Provides a target-independent bookmark XML representation without repeating native rendering.
/// </summary>
internal static class EventBookmarkXml {
    private static readonly ConditionalWeakTable<EventBookmark, BookmarkText> Cache = new();

    internal static string Get(EventBookmark bookmark) {
        if (bookmark == null) {
            throw new ArgumentNullException(nameof(bookmark));
        }

        return Cache.GetValue(bookmark, static value => new BookmarkText(Read(value))).Value;
    }

    internal static void Register(EventBookmark bookmark, string bookmarkXml) {
        if (bookmark == null) {
            throw new ArgumentNullException(nameof(bookmark));
        }
        if (string.IsNullOrWhiteSpace(bookmarkXml)) {
            throw new ArgumentException("Bookmark XML cannot be empty.", nameof(bookmarkXml));
        }

        Cache.Remove(bookmark);
        Cache.Add(bookmark, new BookmarkText(bookmarkXml));
    }

    /// <summary>
    /// Position of an event in the log it was read from. A forwarded event keeps the record number it had on its own
    /// computer, so in that log only the bookmark tells the position.
    /// </summary>
    internal static long GetRecordId(string bookmarkXml) {
        string? value = XElement.Parse(bookmarkXml).Elements()
            .FirstOrDefault(static element => element.Name.LocalName == "Bookmark")?.Attribute("RecordId")?.Value;
        return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long recordId)
            ? recordId
            : throw new InvalidDataException("The event bookmark has no record number.");
    }

    /// <summary>Builds the bookmark of a position.</summary>
    internal static string Create(string logName, long recordId) => new XElement("BookmarkList",
        new XElement("Bookmark",
            new XAttribute("Channel", logName),
            new XAttribute("RecordId", recordId),
            new XAttribute("IsCurrent", "true"))).ToString(SaveOptions.DisableFormatting);

    private static string Read(EventBookmark bookmark) {
#if NET472
        var information = new SerializationInfo(
            typeof(EventBookmark),
            new FormatterConverter());
        ((ISerializable)bookmark).GetObjectData(
            information,
            new StreamingContext(StreamingContextStates.All));
        return information.GetString("BookmarkText") ?? string.Empty;
#else
        return bookmark.BookmarkXml;
#endif
    }

    private sealed class BookmarkText {
        internal BookmarkText(string value) {
            Value = value;
        }

        internal string Value { get; }
    }
}

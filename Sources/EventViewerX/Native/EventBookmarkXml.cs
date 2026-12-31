using System.Globalization;
using System.IO;
using System.Xml.Linq;

namespace EventViewerX.Native;

/// <summary>
/// Reads and builds the XML of bookmarks.
/// </summary>
internal static class EventBookmarkXml {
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
}

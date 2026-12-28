using System.IO;

namespace EventViewerX;

/// <summary>A saved-event reader that can write the XML of events without creating an object for each one.</summary>
internal interface ISavedEventXmlReader {
    /// <summary>
    /// Writes the raw XML of the events that the query selects as UTF-8, in the order of the query and without a separator.
    /// The events and diagnostics are those of <see cref="ISavedEventReader.Read"/>.
    /// </summary>
    long CopyXml(
        EventLogFileQuery query,
        Stream destination,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken);
}

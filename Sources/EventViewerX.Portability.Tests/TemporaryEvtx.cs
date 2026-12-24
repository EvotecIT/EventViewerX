using EventViewerX.Evtx;

namespace EventViewerX.Portability.Tests;

/// <summary>Reads EVTX bytes through the public reader, which accepts file paths only.</summary>
internal static class TemporaryEvtx {
    internal static SavedEventRecord[] Read(
        byte[] bytes,
        Action<SavedEventReadDiagnostic>? diagnosticHandler = null,
        CancellationToken cancellationToken = default,
        string xpath = "*") {

        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, bytes);
        try {
            return new EvtxSavedEventReader()
                .Read(new EventLogFileQuery(path) { Oldest = true, XPath = xpath }, diagnosticHandler, cancellationToken).ToArray();
        } finally {
            File.Delete(path);
        }
    }
}

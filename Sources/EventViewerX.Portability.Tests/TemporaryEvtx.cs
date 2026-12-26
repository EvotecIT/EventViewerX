using System.Text;
using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

/// <summary>Reads EVTX bytes through the public reader, which accepts file paths only.</summary>
internal static class TemporaryEvtx {
    /// <summary>
    /// Returns the records and checks that writing their XML directly gives the same text, diagnostics and error,
    /// and that rules see the same fields before an event is created.
    /// </summary>
    internal static SavedEventRecord[] Read(
        byte[] bytes,
        Action<SavedEventReadDiagnostic>? diagnosticHandler = null,
        CancellationToken cancellationToken = default,
        string xpath = "*") {

        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, bytes);
        try {
            var query = new EventLogFileQuery(path) { Oldest = true, XPath = xpath };
            var records = new List<SavedEventRecord>();
            var diagnostics = new List<string>();
            Exception? error = Record.Exception(() => {
                foreach (SavedEventRecord record in new EvtxSavedEventReader().Read(query, item => {
                    diagnostics.Add(Describe(item));
                    diagnosticHandler?.Invoke(item);
                }, cancellationToken)) {
                    records.Add(record);
                }
            });
            if (!cancellationToken.IsCancellationRequested) {
                AssertSameXml(query, records, diagnostics, error, cancellationToken);
                RuleFilterCheck.AssertSameEvents(path, xpath);
            }
            if (error != null) {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(error).Throw();
            }
            return records.ToArray();
        } finally {
            File.Delete(path);
        }
    }

    private static void AssertSameXml(
        EventLogFileQuery query,
        List<SavedEventRecord> records,
        List<string> diagnostics,
        Exception? error,
        CancellationToken cancellationToken) {

        using var output = new MemoryStream();
        var actualDiagnostics = new List<string>();
        long count = 0;
        Exception? actualError = Record.Exception(() => count = ((ISavedEventXmlReader)new EvtxSavedEventReader()).CopyXml(
            query, output, item => actualDiagnostics.Add(Describe(item)), cancellationToken));

        Assert.Equal(string.Concat(records.Select(static record => record.RawXml)), Encoding.UTF8.GetString(output.ToArray()));
        Assert.Equal(diagnostics, actualDiagnostics);
        Assert.Equal((error?.GetType(), error?.Message), (actualError?.GetType(), actualError?.Message));
        if (error == null) {
            Assert.Equal(records.Count, count);
        }
    }

    private static string Describe(SavedEventReadDiagnostic item) =>
        $"{item.Code} {item.Severity} {item.FileOffset} {item.AffectsCompleteness} {item.Message}";
}

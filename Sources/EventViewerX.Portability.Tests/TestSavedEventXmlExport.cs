using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestSavedEventXmlExport {
    [Theory]
    [InlineData(true, 0, false)]
    [InlineData(true, 3, false)]
    [InlineData(false, 0, false)]
    [InlineData(false, 3, false)]
    [InlineData(true, 3, true)]
    public void ExportUsesTheConfiguredReader(bool oldest, int maxEvents, bool batch) {
        var file = new SyntheticEvtx();
        for (int index = 1; index <= 8; index++) {
            string value = $"{index} \U0001F600 <";
            file.AddTemplateEvent(data => data.Element("Data", text => text.Text(value)));
            file.EndChunk();
        }
        string source = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        string output = source + ".xml";
        File.WriteAllBytes(source, file.ToArray());
        try {
            EventLogFileQuery query = new($"\"{source}\"") {
                Oldest = oldest, MaxEvents = maxEvents, ReadMode = EventReadMode.RawXml, SavedEventReader = new EvtxSavedEventReader()
            };
            string[] events = EventLogEngine.ReadFile(query).Select(static item => item.XMLData).ToArray();

            EventExportResult result = batch
                ? EventLogExporter.ExportBatch(EventLogBatchQuery.ForFiles([query]), output, EventExportFormat.Xml)
                : EventLogExporter.ExportFile(query, output, EventExportFormat.Xml);

            Assert.Equal(maxEvents == 0 ? 8 : maxEvents, events.Length);
            Assert.Equal(events.Length, result.EventCount);
            Assert.Equal(
                "<?xml version=\"1.0\" encoding=\"utf-8\"?><Events>" + string.Concat(events) + "</Events>",
                File.ReadAllText(output));
        } finally {
            File.Delete(source);
            File.Delete(output);
        }
    }
}

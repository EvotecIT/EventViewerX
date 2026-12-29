using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestEvtxEvidenceBoundaries {
    [Theory]
    [InlineData("Record 42")]
    [InlineData("Record created successfully")]
    public void ContainerBannersDoNotConsumeMultilinePayloadText(string payload) {
        var framer = new EvtxDumpXmlRecordFramer();
        Assert.False(framer.TryAdd("Record 1", out _));
        Assert.False(framer.TryAdd("<?xml version=\"1.0\"?>", out _));
        Assert.False(framer.TryAdd("<Event><EventData><Data>first line", out _));
        Assert.False(framer.TryAdd(payload, out _, out string? error));
        Assert.Null(error);
        Assert.True(framer.TryAdd("last line</Data></EventData></Event>", out string? xml));
        Assert.Contains(payload, xml);
        Assert.Equal(1, framer.ContainerRecordNumber);
    }

    [Fact]
    public void TruncatedRecordRecoveryRetainsTheNextContainerNumber() {
        var framer = new EvtxDumpXmlRecordFramer();
        Assert.False(framer.TryAdd("Record 1", out _));
        Assert.False(framer.TryAdd("<Event><EventData><Data>truncated", out _));
        Assert.False(framer.TryAdd("Record 2", out _));
        Assert.False(framer.TryAdd("<?xml version=\"1.0\"?>", out _, out string? error));
        Assert.NotNull(error);
        Assert.True(framer.TryAdd("<Event />", out _));
        Assert.Equal(2, framer.ContainerRecordNumber);
    }

    [Theory]
    [InlineData(false, 1)]
    [InlineData(true, 2)]
    public void ABannerWithoutAnEventCountsAsALostRecord(bool interrupted, int expected) {
        var framer = new EvtxDumpXmlRecordFramer();
        int lost = 0;
        string[] lines = interrupted
            ? ["Record 1", "<Event><EventData><Data>truncated", "Record 2", "Record 3", "<?xml version=\"1.0\"?>"]
            : ["Record 2", "Record 3", "<?xml version=\"1.0\"?>"];
        foreach (string line in lines) {
            Assert.False(framer.TryAdd(line, out _, out string? error));
            lost += error == null ? 0 : framer.LostRecords;
        }

        Assert.True(framer.TryAdd("<Event />", out _));
        Assert.Equal(3, framer.ContainerRecordNumber);
        Assert.Equal(expected, lost);
    }

    [Fact]
    public void ForwardedSourceIdentityDoesNotReplaceContainerIdentity() {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ForwardedEvents-Literal-Sanitized.evtx");
        SavedEventRecord record = Assert.Single(new EvtxSavedEventReader().Read(new EventLogFileQuery(path) { Oldest = true }));
        record.FileOffset = null;
        using var cursor = new EvtxRecordHeaderCursor(path, CancellationToken.None);
        var framer = new EvtxDumpXmlRecordFramer();
        Assert.False(framer.TryAdd("Record 1", out _));
        Assert.True(framer.TryAdd(record.RawXml, out _));
        Assert.Equal(1, framer.ContainerRecordNumber);
        Assert.True(cursor.TryApply(record, framer.ContainerRecordNumber!.Value));
        Assert.Equal(1_000_000_001, record.RecordId);
        Assert.Equal(4608, record.FileOffset);
    }

    [Fact]
    public void BoundedNewestFirstReadReportsSkippedParserRecords() {
        string source = Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx");
        string path = Path.Combine(Path.GetTempPath(), "evx-evidence-" + Guid.NewGuid().ToString("N") + ".evtx");
        File.Copy(source, path);
        try {
            using (FileStream file = File.OpenWrite(path)) {
                file.Position = 4096 + 512 + 24;
                file.WriteByte(0xff);
            }
            var diagnostics = new List<SavedEventReadDiagnostic>();
            EventObject[] records = EventLogEngine.ReadFile(new EventLogFileQuery(path) {
                Oldest = false, MaxEvents = 17, ReadMode = EventReadMode.Metadata,
                SavedEventReader = new EvtxSavedEventReader(),
                SavedEventDiagnosticHandler = diagnostics.Add
            }).ToArray();
            // The last chunk holds 16 events, so the read also needs the damaged one.
            Assert.Equal(17, records.Length);
            Assert.Contains(diagnostics, diagnostic => diagnostic.Code == "EVXEVTX202" && diagnostic.AffectsCompleteness);
        } finally {
            File.Delete(path);
        }
    }
}

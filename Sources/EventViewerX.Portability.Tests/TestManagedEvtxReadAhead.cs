using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestManagedEvtxReadAhead {
    private const int FirstChunk = 4096;
    private const int ChunkSize = 65536;

    [Fact]
    public void ReadingAheadKeepsRecordsAndDamageInOrder() {
        byte[] bytes = CreateChunks(20);
        // One damaged record in every third chunk.
        for (int chunk = 0; chunk < 20; chunk += 3) {
            BitConverter.GetBytes(0u).CopyTo(bytes, FirstChunk + chunk * ChunkSize + 512 + 34);
        }

        (string[] records, string[] diagnostics) expected = Describe(bytes, parallelism: 1);
        (string[] records, string[] diagnostics) actual = Describe(bytes, parallelism: 8);

        Assert.Equal(20 * 3 - 7, expected.records.Length);
        Assert.Equal(expected.records, actual.records);
        Assert.Equal(expected.diagnostics, actual.diagnostics);
    }

    [Fact]
    public void DamageBeyondTheLastTakenRecordIsNotReported() {
        byte[] bytes = CreateChunks(20);
        // The last record of a chunk that is read ahead, and one record that the caller does pass.
        BitConverter.GetBytes(0u).CopyTo(bytes, FirstChunk + 512 + 34);
        int lastRecord = BitConverter.ToInt32(bytes, FirstChunk + 6 * ChunkSize + 0x2C);
        BitConverter.GetBytes(0u).CopyTo(bytes, FirstChunk + 6 * ChunkSize + lastRecord + 34);

        string[] diagnostics = Describe(bytes, parallelism: 8, take: 18).diagnostics;

        Assert.Contains("skipped 1 record(s); first record number 1:",
            Assert.Single(diagnostics, static item => item.Contains("EVXEVTX202", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    [Fact]
    public void AnErrorFollowsTheRecordsBeforeIt() {
        var file = new SyntheticEvtx();
        for (int chunk = 0; chunk < 12; chunk++) {
            AddEvent(file, "v");
            AddEvent(file, chunk == 9 ? "\u0001" : "v");
            file.EndChunk();
        }
        string path = Write(file.ToArray());
        try {
            var records = new List<long?>();
            var diagnostics = new List<SavedEventReadDiagnostic>();
            Assert.Throws<InvalidDataException>(() => {
                foreach (SavedEventRecord record in new EvtxSavedEventReader { MaximumParallelism = 8 }
                             .Read(new EventLogFileQuery(path) { Oldest = true }, diagnostics.Add)) {
                    Assert.Empty(diagnostics);
                    records.Add(record.RecordId);
                }
            });

            Assert.Equal(Enumerable.Range(1, 19).Select(static number => (long?)number), records);
            Assert.Equal("EVXEVTX201", Assert.Single(diagnostics).Code);
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void AChunkThatCannotBeLoadedFollowsTheRecordsBeforeIt(int parallelism) {
        if (!OperatingSystem.IsWindows()) {
            return; // Other systems do not enforce the lock that makes the chunk unreadable.
        }
        string path = Write(CreateChunks(8));
        try {
            using var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            other.Lock(FirstChunk + 5 * ChunkSize + ChunkSize / 2, 1024);
            int count = 0;
            Assert.Throws<IOException>(() => {
                foreach (SavedEventRecord _ in new EvtxSavedEventReader { MaximumParallelism = parallelism }
                             .Read(new EventLogFileQuery(path) { Oldest = true })) {
                    count++;
                }
            });

            Assert.Equal(5 * 3, count);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void StoppingEarlyReleasesTheFile() {
        string path = Write(CreateChunks(40));
        try {
            foreach (int count in new[] { 1, 4, 20, 100 }) {
                Assert.Equal(count, new EvtxSavedEventReader { MaximumParallelism = 8 }
                    .Read(new EventLogFileQuery(path) { Oldest = true }).Take(count).Count());
                using FileStream exclusive = File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            }
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void CancellationStopsWhileChunksAreReadAhead() {
        string path = Write(CreateChunks(40));
        using var cancellation = new CancellationTokenSource();
        try {
            int count = 0;
            OperationCanceledException exception = Assert.ThrowsAny<OperationCanceledException>(() => {
                foreach (SavedEventRecord _ in new EvtxSavedEventReader { MaximumParallelism = 8 }
                             .Read(new EventLogFileQuery(path) { Oldest = true }, null, cancellation.Token)) {
                    if (++count == 30) {
                        cancellation.Cancel();
                    }
                }
            });

            Assert.Equal(30, count);
            Assert.Equal(cancellation.Token, exception.CancellationToken);
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("*[EventData[Data[@Name='n']='']]")]
    [InlineData("*[EventData[Data[@Name='n']!='']]")]
    [InlineData("*[System[EventID=7]]")]
    [InlineData("*[System[(EventID=1) or (EventID=7)]]")]
    [InlineData("*[System[(EventID!=7) and (EventID!=8)]]")]
    [InlineData("*[System[EventID!=8]]")]
    [InlineData("(*[System[(EventID=7)]]) and (*[EventData[Data[@Name='n'] = 'v5']])")]
    [InlineData("*[EventData[Data[@Name='n'] = 'v5' or Data[@Name=\"n\"] = 'v7']]")]
    [InlineData("*[EventData[Data='v5']]")]
    [InlineData("*[EventData[Data!='v5']]")]
    [InlineData("*[EventData[Data[@Other]]]")]
    [InlineData("*[EventData[Data[@Name!='n']]]")]
    [InlineData("*[UserData]")]
    [InlineData("*[System[EventID=8] or EventData[Data='v5']]")]
    [InlineData("*[System[EventRecordID>=5] and EventData[Data='v5']]")]
    [InlineData("*[System[EventRecordID>=5 and EventRecordID<8]]")]
    [InlineData("*[System[EventRecordID<=2 or (EventRecordID>9)]]")]
    [InlineData("*[System[Provider[@Name='Synthetic']]]")]
    [InlineData("*[System[Provider[@Name='synthetic']]]")]
    [InlineData("*[System[Channel>1]]")]
    [InlineData("*[System[TimeCreated[@SystemTime>='2026-01-02T03:04:05Z']]]")]
    [InlineData("*[System[TimeCreated[@SystemTime>'2026-01-02T03:04:05.000Z']]]")]
    [InlineData("*[System[TimeCreated[@SystemTime<='2026-01-02T04:04:05+01:00']]]")]
    [InlineData("*[System[TimeCreated[@SystemTime!='2026-01-02T03:04:05Z']]]")]
    [InlineData("*[System[TimeCreated[@SystemTime='never']]]")]
    [InlineData("*[System[not(EventID=8)]]")]
    [InlineData("*[System/EventRecordID=3]")]
    [InlineData("*[EventData[Data[1]='v5']]")]
    [InlineData("*[System[EventRecordID=1.5 or EventRecordID=-1 or EventRecordID=3]]")]
    [InlineData("*[@xmlns]")]
    public void FiltersSelectTheSameRecordsAsTheXPathEngine(string xpath) {
        var file = new SyntheticEvtx();
        for (int index = 1; index <= 10; index++) {
            string value = $"v{index}";
            file.AddTemplateEvent(data => data
                .Element("Data", text => text.Text(value), [("Name", name => name.Text("n"))])
                .Element("Data", text => text.Text("same")));
        }
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text(" "), [("Name", name => name.Text("n"))]));
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("\r"), [("Name", name => name.Text("n"))]));
        SavedEventRecord[] all = TemporaryEvtx.Read(file.ToArray());
        Assert.Equal(12, all.Length);
        var matcher = new EvtxXPathMatcher(xpath);

        Assert.Equal(
            all.Where(record => matcher.IsMatch(record.RawXml)).Select(static record => record.RecordId),
            TemporaryEvtx.Read(file.ToArray(), xpath: xpath).Select(static record => record.RecordId));
    }

    [Fact]
    public void TextThatLooksLikeATimeComparisonStaysText() {
        const string text = "@SystemTime>='2026-01-02T03:04:05Z'";
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element("Data", value => value.Text(text)));
        file.AddTemplateEvent(data => data.Element("Data", value => value.Text("other")));

        Assert.Single(TemporaryEvtx.Read(file.ToArray(), xpath: $"*[EventData[Data=\"{text}\"]]"));
        Assert.Equal(2, TemporaryEvtx.Read(file.ToArray(), xpath: $"*[System[TimeCreated[{text}]]]").Length);
    }

    [Theory]
    [InlineData(EventReadMode.Metadata)]
    [InlineData(EventReadMode.StructuredData)]
    [InlineData(EventReadMode.Full)]
    public void EngineReadsMatchCompleteRecords(EventReadMode mode) {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data
            .Element("Data", text => text.Text("HostName: a\nUser: b"), [("Name", name => name.Text("Context"))])
            .Element("Data", text => text.Text("real"), [("Name", name => name.Text("user"))])
            .Element("Data", text => text.Text("unnamed"))
            .Element("Data")
            .Element("Data", text => text.Text("later")));
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("x")).Element("Binary", text => text.Text("AB01")));
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("x"), [("Name", name => name.Text(" "))]));
        file.AddTemplateEvent(data => data.Element("UserData", user => user
            .Element("Outer", outer => outer.Element("Leaf", leaf => leaf.Text("1").Element("Deep", deep => deep.Text("2"))))));
        string path = Write(file.ToArray());
        try {
            // The wrapper receives public records, which always carry their XML and data.
            var wrapper = new WrappingReader();
            string[] expected = Read(wrapper);

            Assert.Equal(expected, Read(new EvtxSavedEventReader()));
            Assert.Equal(4, wrapper.Records.Count);
            Assert.All(wrapper.Records, static record => Assert.NotEmpty(record.Data));
            Assert.All(wrapper.Records, static record => Assert.StartsWith("<Event ", record.RawXml, StringComparison.Ordinal));
        } finally {
            File.Delete(path);
        }

        string[] Read(ISavedEventReader reader) => EventLogEngine.ReadFile(new EventLogFileQuery(path) {
            Oldest = true, ReadMode = mode, SavedEventReader = reader
        }).Select(static item => $"{item.RecordId} {item.XMLData} {item.Attachments.Count} " +
                                 string.Join("|", item.Data.Select(static value => $"{value.Key}={value.Value}"))).ToArray();
    }

    private sealed class WrappingReader : ISavedEventReader {
        internal List<SavedEventRecord> Records { get; } = [];

        public IEnumerable<SavedEventRecord> Read(
            EventLogFileQuery query, Action<SavedEventReadDiagnostic>? diagnosticHandler, CancellationToken cancellationToken) {

            foreach (SavedEventRecord record in new EvtxSavedEventReader().Read(query, diagnosticHandler, cancellationToken)) {
                Records.Add(record);
                yield return record;
            }
        }
    }

    private static (string[] records, string[] diagnostics) Describe(byte[] bytes, int parallelism, int take = int.MaxValue) {
        string path = Write(bytes);
        try {
            var diagnostics = new List<string>();
            string[] records = new EvtxSavedEventReader { MaximumParallelism = parallelism }
                .Read(new EventLogFileQuery(path) { Oldest = true },
                    item => diagnostics.Add($"{item.Code} {item.FileOffset} {item.Message}"))
                .Take(take).Select(static record => $"{record.FileOffset} {record.RawXml}").ToArray();
            return (records, diagnostics.ToArray());
        } finally {
            File.Delete(path);
        }
    }

    private static byte[] CreateChunks(int chunks) {
        var file = new SyntheticEvtx();
        for (int chunk = 0; chunk < chunks; chunk++) {
            for (int index = 0; index < 3; index++) {
                AddEvent(file, $"{chunk}-{index}");
            }
            file.EndChunk();
        }
        return file.ToArray();
    }

    // Each record owns its template and names, so damage in one cannot affect another.
    private static void AddEvent(SyntheticEvtx file, string value) {
        file.ForgetNames();
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text(value)));
    }

    private static string Write(byte[] bytes) {
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, bytes);
        return path;
    }
}

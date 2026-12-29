using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

/// <summary>Newest-first reads start with the newest chunk but return what a complete read returns, reversed.</summary>
public sealed class TestManagedEvtxNewestFirst {
    private const int FirstChunk = 4096;
    private const int ChunkSize = 65536;

    public static TheoryData<string> Files => new() {
        "healthy", "wrapped", "damaged records", "damaged chunks", "empty regions", "undeclared chunks", "cut", "stale records"
    };

    [Theory]
    [MemberData(nameof(Files))]
    public void EventsAndDiagnosticsAreThoseOfACompleteReadInReverse(string shape) {
        string path = Write(Create(shape));
        try {
            foreach (string xpath in new[] {
                         "*", "*[System[(EventRecordID>=4 and EventRecordID<=26)]]", "*[EventData[Data='5-1' or Data='0-2']]",
                         "*[System[TimeCreated[@SystemTime>='2026-01-02T03:04:05Z']]]", "*[System[not(EventRecordID=8)]]", "*[System[EventID=1]]"
                     }) {
                (string[] oldest, string[] expectedDiagnostics) = Read(path, xpath, oldest: true, parallelism: 1);
                string[] expected = oldest.Reverse().ToArray();
                foreach (int parallelism in new[] { 1, 8 }) {
                    (string[] actual, string[] diagnostics) = Read(path, xpath, oldest: false, parallelism);
                    Assert.Equal(expected, actual);
                    Assert.Equal(expectedDiagnostics, diagnostics);

                    foreach (int limit in new[] { 1, 4, 1000 }) {
                        Assert.Equal(expected.Take(limit), Read(path, xpath, oldest: false, parallelism, limit).Records);
                    }
                }
            }
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void AWrappedLogIsReadInTheOrderItWasWritten() {
        byte[] bytes = Create("wrapped");
        string path = Write(bytes);
        try {
            Assert.Equal(Enumerable.Range(1, 30), RecordIds(oldest: true));
            Assert.Equal(Enumerable.Range(1, 30).Reverse(), RecordIds(oldest: false));
            Assert.Equal(new[] { 30 }, RecordIds(oldest: false, limit: 1));

            // The numbers in these chunk headers are gone, but the records still tell their own.
            foreach (int chunk in new[] { 0, 5, 9 }) {
                Array.Clear(bytes, FirstChunk + chunk * ChunkSize + 8, 32);
            }
            File.WriteAllBytes(path, bytes);
            Assert.Equal(Enumerable.Range(1, 30), RecordIds(oldest: true));

            // A damaged first record tells nothing, so the number in the header of the chunk counts.
            bytes = Create("wrapped");
            BitConverter.GetBytes(3).CopyTo(bytes, FirstChunk + 5 * ChunkSize + 512 + 4);
            BitConverter.GetBytes(long.MaxValue).CopyTo(bytes, FirstChunk + 5 * ChunkSize + 512 + 8);
            File.WriteAllBytes(path, bytes);
            int[] damaged = RecordIds(oldest: true).ToArray();
            Assert.Equal(damaged.Order(), damaged);
            Assert.InRange(damaged.Length, 27, 29);

            // The size is plausible, but the record does not end with it.
            bytes = Create("wrapped");
            int record = FirstChunk + 5 * ChunkSize + 512;
            BitConverter.GetBytes(BitConverter.ToInt32(bytes, record + 4) + 8).CopyTo(bytes, record + 4);
            BitConverter.GetBytes(long.MaxValue).CopyTo(bytes, record + 8);
            File.WriteAllBytes(path, bytes);
            damaged = RecordIds(oldest: true).ToArray();
            Assert.Equal(damaged.Order(), damaged);
            Assert.Equal(29, damaged.Length);
        } finally {
            File.Delete(path);
        }

        IEnumerable<int> RecordIds(bool oldest, int limit = 0) =>
            new EvtxSavedEventReader().Read(new EventLogFileQuery(path) { Oldest = oldest, MaxEvents = limit })
                .Select(static record => (int)record.RecordId!.Value).ToArray();
    }

    [Fact]
    public void ALimitedReadReportsDamageOnlyInTheChunksItRead() {
        byte[] bytes = CreateChunks(12);
        DamageFirstRecord(bytes, 2);
        DamageFirstRecord(bytes, 11);
        string path = Write(bytes);
        try {
            // The last chunk holds the event and, before it, a damaged record.
            string[] diagnostics = Read(path, "*", oldest: false, parallelism: 8, limit: 1).Diagnostics;

            Assert.Contains("EVXEVTX101", diagnostics[0], StringComparison.Ordinal);
            Assert.Contains("skipped 1 record(s); first record number 34:",
                Assert.Single(diagnostics, static item => item.StartsWith("EVXEVTX202", StringComparison.Ordinal)), StringComparison.Ordinal);
            Assert.DoesNotContain(Read(path, "*", oldest: false, parallelism: 8).Diagnostics,
                static item => item.StartsWith("EVXEVTX101", StringComparison.Ordinal));
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    public void AnErrorFollowsTheNewerChunks(int parallelism) {
        var file = new SyntheticEvtx();
        for (int chunk = 0; chunk < 12; chunk++) {
            AddEvent(file, "v");
            AddEvent(file, chunk == 3 ? "\u0001" : "v");
            AddEvent(file, "v");
            file.EndChunk();
        }
        string path = Write(file.ToArray());
        try {
            var records = new List<long?>();
            var diagnostics = new List<SavedEventReadDiagnostic>();
            Assert.Throws<InvalidDataException>(() => {
                foreach (SavedEventRecord record in new EvtxSavedEventReader { MaximumParallelism = parallelism }
                             .Read(new EventLogFileQuery(path), diagnostics.Add)) {
                    records.Add(record.RecordId);
                }
            });

            Assert.Equal(Enumerable.Range(13, 24).Reverse().Select(static number => (long?)number), records);
            Assert.Equal("EVXEVTX201", Assert.Single(diagnostics).Code);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ForwardedEventsStopAtDamageAfterTheNewerChunks() {
        var file = new SyntheticEvtx();
        for (int chunk = 0; chunk < 6; chunk++) {
            for (int index = 0; index < 2; index++) {
                file.AddRecord(record => record.Fragment().Event(data => data.Element("Data", text => text.Text("v"), dependency: null), dependency: null));
            }
            file.EndChunk();
        }
        byte[] bytes = file.ToArray();
        string path = Write(bytes);
        try {
            (string[] oldest, string[] expectedDiagnostics) = Read(path, "*", oldest: true, parallelism: 8);
            (string[] newest, string[] diagnostics) = Read(path, "*", oldest: false, parallelism: 8);
            Assert.Equal(12, oldest.Length);
            Assert.Equal(oldest.Reverse(), newest);
            Assert.Equal(expectedDiagnostics, diagnostics);
            Assert.Contains(diagnostics, static item => item.StartsWith("EVXEVTX005", StringComparison.Ordinal));

            bytes[FirstChunk + 2 * ChunkSize + BitConverter.ToInt32(bytes, FirstChunk + 2 * ChunkSize + 0x2C)] ^= 0xFF;
            File.WriteAllBytes(path, bytes);
            Assert.Equal(6, Read(path, "*", oldest: false, parallelism: 8, limit: 6).Records.Length);
            var records = new List<SavedEventRecord>();
            Assert.Throws<InvalidDataException>(() => records.AddRange(
                new EvtxSavedEventReader { MaximumParallelism = 1 }.Read(new EventLogFileQuery(path)).Select(record => {
                    Assert.True(record.FileOffset > FirstChunk + 3 * ChunkSize);
                    return record;
                })));
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ALimitedReadDoesNotOpenOlderChunks() {
        if (!OperatingSystem.IsWindows()) {
            return; // Other systems do not enforce the lock that makes the chunk unreadable.
        }
        string path = Write(CreateChunks(8));
        try {
            using var other = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);
            other.Lock(FirstChunk + 6 * ChunkSize + ChunkSize / 2, 1024);

            Assert.Equal(3, Read(path, "*", oldest: false, parallelism: 8, limit: 3).Records.Length);
            Assert.Throws<IOException>(() => Read(path, "*", oldest: false, parallelism: 8, limit: 4));
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void StoppingAndCancellingReleaseTheFile() {
        string path = Write(CreateChunks(40));
        try {
            Assert.Equal(20, new EvtxSavedEventReader { MaximumParallelism = 8 }.Read(new EventLogFileQuery(path)).Take(20).Count());
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }

            using var cancellation = new CancellationTokenSource();
            int count = 0;
            OperationCanceledException exception = Assert.ThrowsAny<OperationCanceledException>(() => {
                foreach (SavedEventRecord _ in new EvtxSavedEventReader { MaximumParallelism = 8 }
                             .Read(new EventLogFileQuery(path), null, cancellation.Token)) {
                    if (++count == 30) {
                        cancellation.Cancel();
                    }
                }
            });
            Assert.Equal(30, count);
            Assert.Equal(cancellation.Token, exception.CancellationToken);
            using (File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) { }
        } finally {
            File.Delete(path);
        }
    }

    private static byte[] Create(string shape) {
        byte[] bytes = CreateChunks(10);
        switch (shape) {
            case "wrapped":
                // The newest chunks replaced the first ones of the file.
                byte[] wrapped = bytes.ToArray();
                for (int chunk = 0; chunk < 10; chunk++) {
                    Array.Copy(bytes, FirstChunk + (chunk + 7) % 10 * ChunkSize, wrapped, FirstChunk + chunk * ChunkSize, ChunkSize);
                }
                return wrapped;
            case "damaged records":
                foreach (int chunk in new[] { 0, 3, 4, 9 }) {
                    DamageFirstRecord(bytes, chunk);
                }
                // An invalid signature is found while the records are located, not when one is read.
                bytes[FirstChunk + 6 * ChunkSize + 512] ^= 0xFF;
                return bytes;
            case "damaged chunks":
                bytes[FirstChunk + 2 * ChunkSize] ^= 0xFF;
                BitConverter.GetBytes(1u).CopyTo(bytes, FirstChunk + 4 * ChunkSize + 0x30);
                BitConverter.GetBytes(1u).CopyTo(bytes, FirstChunk + 7 * ChunkSize + 0x30);
                bytes[FirstChunk + 5 * ChunkSize + 0x34] ^= 0xFF;
                bytes[FirstChunk + 8 * ChunkSize + 0x34] ^= 0xFF;
                return bytes;
            case "empty regions":
                Array.Clear(bytes, FirstChunk + 3 * ChunkSize, ChunkSize);
                Array.Clear(bytes, FirstChunk + 8 * ChunkSize, 2 * ChunkSize);
                return bytes;
            case "undeclared chunks":
                BitConverter.GetBytes((ushort)6).CopyTo(bytes, 42);
                return bytes;
            case "cut":
                return bytes[..(FirstChunk + 9 * ChunkSize + 1200)];
            case "stale records":
                // An older chunk that the log did not overwrite.
                Array.Copy(bytes, FirstChunk + ChunkSize, bytes, FirstChunk + 9 * ChunkSize, ChunkSize);
                return bytes;
            default:
                return bytes;
        }
    }

    private static (string[] Records, string[] Diagnostics) Read(string path, string xpath, bool oldest, int parallelism, int limit = 0) {
        var diagnostics = new List<string>();
        string[] records = new EvtxSavedEventReader { MaximumParallelism = parallelism }
            .Read(new EventLogFileQuery(path) { Oldest = oldest, XPath = xpath, MaxEvents = limit },
                item => diagnostics.Add($"{item.Code} {item.FileOffset} {item.AffectsCompleteness} {item.Message}"))
            .Select(static record => $"{record.FileOffset} {record.RawXml}").ToArray();
        return (records, diagnostics.ToArray());
    }

    private static void DamageFirstRecord(byte[] bytes, int chunk) =>
        BitConverter.GetBytes(0u).CopyTo(bytes, FirstChunk + chunk * ChunkSize + 512 + 34);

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

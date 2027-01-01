using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestManagedEvtxDamage {
    private const int FirstChunk = 4096;
    private const int SecondChunk = FirstChunk + 65536;

    [Theory]
    [InlineData(0)]
    [InlineData(600)]
    [InlineData(int.MaxValue)]
    [InlineData(-1)]
    public void UnusableChunkOffsetsKeepRecordsClaimedByTheChunkHeader(int freeSpace) {
        byte[] bytes = CreateTwoChunks();
        BitConverter.GetBytes(freeSpace).CopyTo(bytes, FirstChunk + 0x30);
        // Record numbers can differ from the identifiers that the records store.
        BitConverter.GetBytes(501L).CopyTo(bytes, FirstChunk + 0x08);
        BitConverter.GetBytes(502L).CopyTo(bytes, FirstChunk + 0x10);
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal([1L, 2L, 3L, 4L], records.Select(static record => record.RecordId!.Value));
        SavedEventReadDiagnostic diagnostic = Assert.Single(diagnostics);
        Assert.Equal("EVXEVTX003", diagnostic.Code);
        Assert.Equal(FirstChunk, diagnostic.FileOffset);
        Assert.True(diagnostic.AffectsCompleteness);
    }

    [Theory]
    [InlineData(0, 0u)]            // signature
    [InlineData(4, 0u)]            // size that would never advance
    [InlineData(4, 0xFFFFFFF8u)]   // size beyond the chunk
    [InlineData(34, 0xFFFFFFF0u)]  // template definition offset
    [InlineData(34, 0u)]
    public void DamagedRecordIsSkippedAndReported(int offset, uint value) {
        byte[] bytes = CreateTwoChunks();
        BitConverter.GetBytes(value).CopyTo(bytes, FirstChunk + 512 + offset);
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal([2L, 3L, 4L], records.Select(static record => record.RecordId!.Value));
        Assert.Contains(diagnostics, static item => item.Code == "EVXEVTX006" && !item.AffectsCompleteness);
        SavedEventReadDiagnostic skipped = Assert.Single(diagnostics, static item => item.Code == "EVXEVTX202");
        Assert.Contains("skipped 1 record(s); first record number 1:", skipped.Message, StringComparison.Ordinal);
        Assert.True(skipped.AffectsCompleteness);
        Assert.Equal(FirstChunk + 512, skipped.FileOffset);
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public void OnlyZeroPaddingAfterTheLastRecordIsAccepted(byte padding, bool reported) {
        byte[] bytes = CreateTwoChunks();
        BitConverter.GetBytes(65536).CopyTo(bytes, FirstChunk + 0x30);
        bytes[SecondChunk - 1] = padding;
        BitConverter.GetBytes(EvtxChecksum.Compute(bytes, FirstChunk + 512, 65536 - 512)).CopyTo(bytes, FirstChunk + 0x34);
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal([1L, 2L, 3L, 4L], records.Select(static record => record.RecordId!.Value));
        Assert.Equal(reported ? ["EVXEVTX202"] : [], diagnostics.Select(static item => item.Code));
    }

    [Theory]
    [InlineData(false, new[] { "EVXEVTX003" })]
    [InlineData(true, new string[0])]
    public void RegionBeyondTheDeclaredCountIsReportedUnlessUnused(bool unused, string[] expected) {
        byte[] bytes = CreateTwoChunks();
        bytes[42] = 1; // declared chunk count
        BitConverter.GetBytes(EvtxChecksum.Compute(bytes, 0, 120)).CopyTo(bytes, 124);
        if (unused) {
            Array.Clear(bytes, SecondChunk, 65536);
        } else {
            bytes[SecondChunk] = 0;
        }
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal([1L, 2L], records.Select(static record => record.RecordId!.Value));
        Assert.Equal(expected, diagnostics.Select(static item => item.Code));
    }

    [Fact]
    public void ANameInTheUnusedEndOfAChunkIsDamage() {
        const int unused = 60000;
        var file = new SyntheticEvtx();
        AddPlainEvent(file);
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("second")));
        byte[] bytes = file.ToArray();
        Span<byte> chunk = bytes.AsSpan(FirstChunk);
        // The length in front of it tells the name from the end of EventData.
        int name = chunk.IndexOf("\u0004\0D\0a\0t\0a\0\0\0"u8) - 6;
        chunk.Slice(name, 18).CopyTo(chunk[unused..]);
        // The second event only refers to the name that the first one stores.
        BitConverter.GetBytes(unused).CopyTo(chunk[chunk.LastIndexOf(BitConverter.GetBytes(name))..]);
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord record = Assert.Single(TemporaryEvtx.Read(bytes, diagnostics.Add));

        Assert.Equal(1, record.RecordId);
        Assert.NotEmpty(diagnostics);
    }

    [Fact]
    public void CancellationStopsTheScanBeforeTheFirstRecord() {
        byte[] bytes = CreateTwoChunks();
        bytes[FirstChunk] = 0;
        bytes[SecondChunk] = 0;
        using var cancellation = new CancellationTokenSource();
        var diagnostics = new List<SavedEventReadDiagnostic>();

        Assert.Throws<OperationCanceledException>(() => TemporaryEvtx.Read(bytes, item => {
            diagnostics.Add(item);
            cancellation.Cancel();
        }, cancellation.Token));

        Assert.Single(diagnostics);
    }

    [Fact]
    public void InvalidChunkSignatureDoesNotHideTheOtherChunk() {
        byte[] bytes = CreateTwoChunks();
        bytes[FirstChunk] = 0;
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal([3L, 4L], records.Select(static record => record.RecordId!.Value));
        Assert.Equal("EVXEVTX003", Assert.Single(diagnostics).Code);
    }

    [Fact]
    public void SelfRepeatingValuesStopAtTheRecordBounds() {
        // One 40,000-byte value repeated 2,000 times would render as 80 million characters.
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element("Data", text => {
            for (int index = 0; index < 2_000; index++) {
                text.Substitution(0, 0x0E);
            }
        }), (0x0E, new byte[40_000]));

        AssertSkips(file, "bound");
    }

    [Fact]
    public void OmittedElementsCountTowardsTheTokenBound() {
        // Each nested element is scanned to its last slot and then left out, so no size bound sees it.
        SyntheticEvtx file = CreateSharedTemplate(element => {
            for (int index = 0; index < 5_000; index++) {
                element.Substitution(0);
            }
            element.Substitution(1, optional: true);
        }, references: 1_000, records: 1);

        AssertSkips(file, "tokens");
    }

    [Fact]
    public void SmallRecordsThatShareALargeTemplateStopAtTheChunkBound() {
        // Each record stays below its own bound. Together they would render 70 million characters.
        SyntheticEvtx file = CreateSharedTemplate(
            element => element.Text(new string('x', 5_000)), references: 700, records: 20);

        AssertSkips(file, "chunk");
    }

    [Fact]
    public void RepeatedNestedFragmentsStopAtTheSizeBound() {
        // The nested value has only fragment headers, so reading it again and again produces no text.
        var file = new SyntheticEvtx();
        byte[] headers = Enumerable.Repeat(new byte[] { 0x0F, 1, 1, 0 }, 10_000).SelectMany(static item => item).ToArray();
        file.AddTemplateEvent(data => {
            for (int index = 0; index < 1_000; index++) {
                data.Substitution(0, 0x21);
            }
        }, (0x21, headers));

        AssertSkips(file, "exceeds");
    }

    [Fact]
    public void ClosingTagsCountTowardsTheOutputBound() {
        // The chunk stores the long name once. Only the closing tags take the text past the bound.
        string name = new('n', 30_000);
        void Nest(SyntheticEvtx element, int depth) => element.Element(
            name, depth == 0 ? inner => inner.Text("v") : inner => Nest(inner, depth - 1));
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => Nest(data, 70));

        AssertSkips(file, "exceeds");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ForbiddenCharactersInLiteralContentAreReplaced(bool asReference) {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element("Data", text => {
            if (asReference) {
                text.U8(0x08).U16(1);
            } else {
                text.Text("A\0");
            }
        }));

        AssertReplaced(file);
    }

    [Fact]
    public void ExactRecordIdFilterDoesNotRoundNumbers() {
        // Both numbers are the same double, which is how XPath 1.0 would compare them.
        var file = new SyntheticEvtx();
        file.AddRecord(record => record.Fragment().TemplateInstance(definition => definition.Element("Event", root => root
            .Element("System", system => system
                .Element("EventID", id => id.Text("1"))
                .Element("EventRecordID", id => id.Text("9007199254740993"))
                .Element("TimeCreated", null, [("SystemTime", time => time.Text("2026-01-02T03:04:05Z"))])))));

        foreach ((string number, int expected) in new[] { ("9007199254740992", 0), ("9007199254740993", 1) }) {
            string xpath = $"*[System[EventRecordID={number}]]";
            Assert.Equal(expected, TemporaryEvtx.Read(file.ToArray(), xpath: xpath).Length);
            if (OperatingSystem.IsWindows()) { Assert.Equal(expected, WindowsRecords(file.ToArray(), xpath).Length); }
        }
    }

    [Theory]
    [InlineData("<repeated attribute>")]
    [InlineData("<no event ID>")]
    [InlineData("<no time>")]
    [InlineData("<negative event ID>")]
    public void RecordWithoutAUsableEventIsSkippedAndReported(string damage) {
        var file = new SyntheticEvtx();
        AddPlainEvent(file);
        uint record = 0;
        if (damage == "<repeated attribute>") {
            file.AddTemplateEvent(data => data.Element("Data", null, [("Name", name => name.Text("a")), ("Name", name => name.Text("b"))]));
        } else if (damage == "<no event ID>") {
            file.AddRecord(content => content.Fragment().TemplateInstance(definition => definition.Element("Event")));
        } else if (damage == "<negative event ID>") {
            file.AddRecord(content => content.Fragment().TemplateInstance(definition => definition
                .Element("Event", root => root.Element("System", system => system
                    .Element("EventID", id => id.Text("-7"))
                    .Element("TimeCreated", null, [("SystemTime", time => time.Text("2026-01-02T03:04:05Z"))])))));
        } else {
            record = file.AddRecord(content => content.Fragment().TemplateInstance(definition => definition
                .Element("Event", root => root.Element("System", system => system.Element("EventID", id => id.Text("7"))))));
        }
        AddPlainEvent(file);
        byte[] bytes = file.ToArray();
        if (damage == "<no time>") {
            BitConverter.GetBytes(-1L).CopyTo(bytes, FirstChunk + (int)record + 16);
        }
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal([1L, 3L], records.Select(static record => record.RecordId!.Value));
        Assert.Contains("first record number 2:", Assert.Single(diagnostics, static item => item.Code == "EVXEVTX202").Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(EventReadMode.Metadata)]
    [InlineData(EventReadMode.StructuredData)]
    public void AnImpossibleSidDoesNotEndTheRead(EventReadMode readMode) {
        var file = new SyntheticEvtx();
        AddPlainEvent(file);
        // Revision 9 does not exist.
        byte[] sid = [9, 1, 0, 0, 0, 0, 0, 5, 18, 0, 0, 0];
        file.AddRecord(record => record.Fragment().TemplateInstance(definition => definition.Element("Event", root => root
            .Element("System", system => system
                .Element("Provider", null, [("Name", name => name.Text("Synthetic"))])
                .Element("EventID", id => id.Text("7"))
                .Element("TimeCreated", null, [("SystemTime", time => time.Text("2026-01-02T03:04:05Z"))])
                .Element("Security", null, [("UserID", user => user.Substitution(0, 0x13))]))), (0x13, sid)));
        AddPlainEvent(file);
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, file.ToArray());
        try {
            EventObject[] events = EventLogEngine.ReadFile(new EventLogFileQuery(path) {
                Oldest = true, ReadMode = readMode, SavedEventReader = new EvtxSavedEventReader()
            }).ToArray();

            Assert.Equal(3, events.Length);
            Assert.Null(events[1].UserId);
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Ignored", 1)]
    [InlineData("Other", 2)]
    public void WindowsAndTheManagedFilterExcludeARepeatedField(string excluded, int expected) {
        if (!OperatingSystem.IsWindows()) return;
        var file = new SyntheticEvtx();
        foreach (string second in new[] { "Ready", "Ignored" }) {
            file.AddTemplateEvent(data => data
                .Element("Data", text => text.Text("Ready"), [("Name", name => name.Text("State"))])
                .Element("Data", text => text.Text(second), [("Name", name => name.Text("State"))]));
        }
        var filter = new EventFilter {
            NamedData = new Dictionary<string, IReadOnlyList<string>> { ["State"] = ["Ready"] },
            ExcludedNamedData = new Dictionary<string, IReadOnlyList<string>> { ["State"] = [excluded] }
        };
        Func<EventObject, bool> matches = ManagedEventFilter.CreatePredicate(filter)!;
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, file.ToArray());
        try {
            Assert.Equal(expected, EventLogEngine.ReadFile(new EventLogFileQuery(path) { ReadMode = EventReadMode.StructuredData }).Count(matches));
            Assert.Equal(expected, EventLogEngine.ReadStructured(
                new EventLogStructuredQuery(EventFilterCompiler.BuildFileUnionQueryXml([path], [filter])) { ReadMode = EventReadMode.Metadata }).Count());
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("a\r\nb")]
    [InlineData("a\nb")]
    public void WindowsFindsAValueWithItsLineEnds(string value) {
        if (!OperatingSystem.IsWindows()) return;
        var file = new SyntheticEvtx();
        foreach (string text in new[] { "a\r\nb", "a\nb" }) {
            file.AddTemplateEvent(data => data.Element("Data", item => item.Text(text), [("Name", name => name.Text("Note"))]));
        }
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, file.ToArray());
        try {
            var filter = new EventFilter { NamedData = new Dictionary<string, IReadOnlyList<string>> { ["Note"] = [value] } };
            var query = new EventLogStructuredQuery(EventFilterCompiler.BuildFileUnionQueryXml([path], [filter]));

            Assert.Equal(value == "a\r\nb" ? 1 : 2, Assert.Single(EventLogEngine.ReadStructured(query)).RecordId);
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("Data='0x10'", 3)]
    [InlineData("Data='16'", 3)]
    [InlineData("Data=16", 3)]
    [InlineData("Data>'15'", 3)]
    [InlineData("Data!='16'", 1)]
    [InlineData("Data='value'", 0)]
    public void FiltersCompareStoredNumbersAsWindowsDoes(string comparison, int expected) {
        var file = new SyntheticEvtx();
        foreach ((byte type, byte[] value) in new (byte, byte[])[] {
            (0x14, BitConverter.GetBytes(16)), (0x08, BitConverter.GetBytes(16)), (0x01, "16"u8.ToArray().SelectMany(static item => new byte[] { item, 0 }).ToArray()),
            (0x01, "0x10"u8.ToArray().SelectMany(static item => new byte[] { item, 0 }).ToArray())
        }) {
            file.AddTemplateEvent(data => data.Element("Data", text => text.Substitution(0, type)), (type, value));
        }
        string xpath = $"*[EventData[{comparison}]]";

        long[] records = TemporaryEvtx.Read(file.ToArray(), xpath: xpath).Select(static record => record.RecordId!.Value).ToArray();

        Assert.Equal(expected, records.Length);
        if (OperatingSystem.IsWindows()) Assert.Equal(WindowsRecords(file.ToArray(), xpath), records);
    }

    // Windows has no not(), so the same comparison without it is the reference.
    [Theory]
    [InlineData("not(Data='0x10')", 1)]
    [InlineData("not(Data='value')", 4)]
    [InlineData("not(Data='16' or Data='0x10')", 0)]
    [InlineData("not(not(Data='16'))", 3)]
    public void NegatedFiltersCompareStoredNumbersInTheSameWay(string comparison, int expected) {
        var file = new SyntheticEvtx();
        foreach ((byte type, byte[] value) in new (byte, byte[])[] {
            (0x14, BitConverter.GetBytes(16)), (0x08, BitConverter.GetBytes(16)), (0x01, "1\06\0"u8.ToArray()), (0x01, "0\0x\01\00\0"u8.ToArray())
        }) {
            file.AddTemplateEvent(data => data.Element("Data", text => text.Substitution(0, type)), (type, value));
        }

        Assert.Equal(expected, TemporaryEvtx.Read(file.ToArray(), xpath: $"*[EventData[{comparison}]]").Length);
    }

    [Fact]
    public void FiltersAcceptRepeatedNamesInUnusualRecords() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element(
            "Data", null, [("Name", name => name.Text("a")), ("xml:Name", name => name.Text("b"))]));
        file.AddRecord(record => record.Fragment().TemplateInstance(definition => definition.Element("Event", root => root
            .Element("System", system => system
                .Element("EventID", id => id.Text("1"))
                .Element("EventID", id => id.Text("7"))
                .Element("x:EventID", id => id.Text("8"), [("xmlns:x", name => name.Text("urn:example"))])
                .Element("TimeCreated", null, [("SystemTime", time => time.Text("2026-01-02T03:04:05Z"))])))));

        SavedEventRecord[] records = TemporaryEvtx.Read(file.ToArray(), xpath: "*[System[EventID=7]]");

        Assert.Equal([1L, 2L], records.Select(static record => record.RecordId!.Value));
        Assert.Equal(2, Assert.Single(TemporaryEvtx.Read(file.ToArray(), xpath: "*[System[EventID=8]]")).RecordId);

        // The matching EventID can also arrive through a nested value. It refers to the name in the first record.
        var first = new SyntheticEvtx();
        AddPlainEvent(first);
        file = new SyntheticEvtx();
        AddPlainEvent(file);
        int name = first.ToArray().AsSpan(FirstChunk).IndexOf("E\0v\0e\0n\0t\0I\0D\0"u8) - 8;
        byte[] nested = [0x01, 12, 0, 0, 0, .. BitConverter.GetBytes(name), 0x02, 0x05, 0x01, 1, 0, (byte)'9', 0, 0x04];
        file.AddRecord(record => record.Fragment().TemplateInstance(definition => definition.Element("Event", root => root
            .Element("System", system => system
                .Element("EventID", id => id.Text("1"))
                .Substitution(0, 0x21)
                .Element("TimeCreated", null, [("SystemTime", time => time.Text("2026-01-02T03:04:05Z"))]))), (0x21, nested)));

        Assert.Equal(2, Assert.Single(TemporaryEvtx.Read(file.ToArray(), xpath: "*[System[EventID=9]]")).RecordId);
    }

    [Fact]
    public void ADamagedRecordOfARenderedFileIsSkippedAndReported() {
        SavedEventRecord[] records = TemporaryEvtx.Read(File.ReadAllBytes(LiteralFixture));
        byte[] bytes = File.ReadAllBytes(LiteralFixture);
        // The first token of the payload of the first record.
        bytes[FirstChunk + 512 + 24] = 0xEE;
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] read = TemporaryEvtx.Read(bytes, diagnostics.Add);

        Assert.Equal(records.Skip(1).Select(static record => record.RecordId), read.Select(static record => record.RecordId));
        Assert.Contains(diagnostics, static item => item.Code == "EVXEVTX202" && item.AffectsCompleteness);
    }

    private static readonly string LiteralFixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "ForwardedEvents-Literal-Sanitized.evtx");

    [Fact]
    public void ATruncatedRenderedFileGivesItsCompleteRecords() {
        var file = new SyntheticEvtx();
        for (int index = 0; index < 2; index++) {
            file.AddRecord(record => record.Fragment().Event(data => data.Element("Data", text => text.Text("v"), null, null), null));
        }
        int used = (int)file.Position;
        byte[] bytes = file.ToArray();
        Array.Resize(ref bytes, FirstChunk + used - 20);

        var diagnostics = new List<SavedEventReadDiagnostic>();
        Assert.Single(TemporaryEvtx.Read(bytes, diagnostics.Add));
        Assert.Contains(diagnostics, static item => item.AffectsCompleteness);
    }

    [Fact]
    public void DeepNestingStopsAtTheDepthBound() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => Nest(data, 200));

        AssertSkips(file, "nests more than");

        static void Nest(SyntheticEvtx target, int depth) =>
            target.Element("N", depth == 0 ? null : child => Nest(child, depth - 1));
    }

    [Fact]
    public void RandomCorruptionNeverHangsOrEscapesTheDocumentedErrors() {
        byte[] original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx"));
        // Two chunks keep each case fast while covering shared templates and names.
        Array.Resize(ref original, FirstChunk + 2 * 65536);
        var random = new Random(20261223);
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        for (int iteration = 0; iteration < 150; iteration++) {
            byte[] bytes = (byte[])original.Clone();
            for (int change = random.Next(1, 40); change > 0; change--) {
                int offset = random.Next(FirstChunk, bytes.Length - 4);
                byte[] value = random.Next(3) switch {
                    0 => [0xFF, 0xFF, 0xFF, 0xFF],
                    1 => BitConverter.GetBytes(random.Next(65536)),
                    _ => [(byte)random.Next(256)]
                };
                value.CopyTo(bytes, offset);
            }
            Exception? exception = Record.Exception(() => TemporaryEvtx.Read(bytes, null, timeout.Token));
            Assert.True(exception is null or InvalidDataException, $"Iteration {iteration}: {exception}");
        }
    }

    /// <summary>Stores one element as a template and events that insert it many times.</summary>
    private static SyntheticEvtx CreateSharedTemplate(Action<SyntheticEvtx> content, int references, int records) {
        var file = new SyntheticEvtx();
        // The record that carries the shared definition is not an event itself, so the reader skips it.
        uint definition = file.AddRecord(record => record.Fragment()
            .TemplateInstance(shared => shared.Element("Data", content), (0x01, []), (0x00, []))) + 24 + 4 + 10;
        byte[] reference = [
            0x0F, 1, 1, 0, 0x0C, 1, 1, 0, 0, 0, .. BitConverter.GetBytes(definition),
            2, 0, 0, 0, 0, 0, 0x01, 0, 0, 0, 0x00, 0
        ];
        uint eventDefinition = file.AddTemplateEvent(data => {
            for (int index = 0; index < references; index++) {
                data.Substitution(0, 0x21);
            }
        }, (0x21, reference)) + 24 + 4 + 10;
        for (int index = 1; index < records; index++) {
            file.AddRecord(record => record.Fragment().TemplateReference(eventDefinition).Values((0x21, reference)));
        }
        return file;
    }

    /// <summary>Checks that the records above a bound are skipped and reported, and that the next chunk is still read.</summary>
    private static void AssertSkips(SyntheticEvtx file, string bound) {
        file.EndChunk();
        AddPlainEvent(file);
        var diagnostics = new List<SavedEventReadDiagnostic>();
        SavedEventRecord[] records = TemporaryEvtx.Read(file.ToArray(), diagnostics.Add);
        Assert.Equal("v", records[^1].Data.Values.Single());
        Assert.Contains(diagnostics, item => item.Code == "EVXEVTX202" && item.AffectsCompleteness &&
            item.Message.Contains(bound, StringComparison.Ordinal));
    }

    private static void AssertReplaced(SyntheticEvtx file) {
        AddPlainEvent(file);
        var diagnostics = new List<SavedEventReadDiagnostic>();
        SavedEventRecord[] records = TemporaryEvtx.Read(file.ToArray(), diagnostics.Add);
        Assert.Equal(2, records.Length);
        Assert.Contains("\uFFFD", records[0].RawXml, StringComparison.Ordinal);
        Assert.False(Assert.Single(diagnostics, static item => item.Code == "EVXEVTX203").AffectsCompleteness);
    }

    private static void AddPlainEvent(SyntheticEvtx file) =>
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("v")));

    private static byte[] CreateTwoChunks() {
        var file = new SyntheticEvtx();
        for (int index = 0; index < 4; index++) {
            // Each record owns its template and names, so damage in one cannot affect another.
            if (index == 2) {
                file.EndChunk();
            }
            file.AddRecord(record => {
                record.ForgetNames();
                record.Fragment().TemplateInstance(definition => definition.Event(
                    data => data.Element("Data", text => text.Substitution(0))), (0x01, "v\0"u8.ToArray()));
            });
        }
        return file.ToArray();
    }

    private static long[] WindowsRecords(byte[] file, string xpath) {
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, file);
        try {
            return EventLogEngine.ReadFile(new EventLogFileQuery(path) { XPath = xpath, Oldest = true }).Select(static item => item.RecordId!.Value).ToArray();
        } finally {
            File.Delete(path);
        }
    }
}

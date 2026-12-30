using System.Text;
using System.Xml.Linq;
using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestManagedEvtxProjection {
    [Theory]
    // The numbers are those of the Windows reader.
    [InlineData("*[System[Provider[@Name='SERVICE CONTROL MANAGER']]]", 184)]
    [InlineData("*[EventData[Data[@Name='PARAM1']='windows modules INSTALLER']]", 76)]
    [InlineData("*[EventData[Data[@Name='param1']!='windows modules INSTALLER']]", 108)]
    // Only the XPath engine can answer these.
    [InlineData("*[boolean(EventData[Data[@Name='PARAM1']='windows modules INSTALLER'])]", 76)]
    [InlineData("*[boolean(System[TimeCreated[@SystemTime!='2000-01-01T00:00:00Z']])]", 184)]
    [InlineData("*[boolean(System[TimeCreated['2000-01-01T00:00:00Z'<@SystemTime]])]", 184)]
    [InlineData("*[boolean(System[TimeCreated['2000-01-01T00:00:00Z'>=@SystemTime]])]", 0)]
    [InlineData("*[boolean(System[TimeCreated[contains(@SystemTime, 'T') and contains(@SystemTime, 'Z')]])]", 184)]
    // Windows has no functions for names, so these numbers are those of the file.
    [InlineData("*[name()='Event']", 184)]
    [InlineData("*[EventData/*[local-name()='Data' and @Name='PARAM1']='windows modules INSTALLER']", 76)]
    [InlineData("*[EventData[Data[@Name='param1']=\"name()\"]]", 0)]
    public void AFilterIgnoresTheCaseOfLettersAsWindowsDoes(string xpath, int expected) {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx");

        Assert.Equal(expected, EventLogEngine.ReadFile(new EventLogFileQuery(path) {
            SavedEventReader = new EvtxSavedEventReader(), XPath = xpath, ReadMode = EventReadMode.Metadata
        }).Count());
    }

    [Fact]
    public void TemplateTextAndAttributesAreEscapedExactlyOnce() {
        const string expected = "A&B<C>\"'\t\r\n";
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element(
            "Data", text => text.Text(expected), [("Name", value => value.Text(expected))]));

        XElement actual = ReadEventData(file).Elements().Single();

        Assert.Equal(expected, (string?)actual.Attribute("Name"));
        Assert.Equal(expected, actual.Value);
    }

    [Theory]
    [InlineData("A&B<Cxxxx")]
    [InlineData("A\tBxxxxxx")]
    [InlineData("A\r\nBxxxxx")]
    [InlineData("&lt;xxxxx")]
    [InlineData("A😀Bxxxxx")]
    [InlineData("A\u200CBxxxxxx")]
    public void TemplateStringPayloadPreservesOriginalSubstitutionText(string expected) {
        string path = CreateStringFixture(expected);
        try {
            SavedEventRecord first = new EvtxSavedEventReader().Read(new EventLogFileQuery(path) {
                Oldest = true, MaxEvents = 1
            }).First();
            Assert.Equal(37, first.RecordId);
            Assert.Equal(expected, first.Data["param1"]);
            Assert.Equal(expected, XDocument.Parse(first.RawXml).Descendants()
                .Single(element => element.Name.LocalName == "Data" && (string?)element.Attribute("Name") == "param1").Value);
            SavedEventRecord filtered = new EvtxSavedEventReader().Read(new EventLogFileQuery(path) {
                Oldest = true, XPath = $"*[EventData[Data[@Name='param1']='{expected}']]"
            }).Single();
            Assert.Equal(first.RecordId, filtered.RecordId);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public void ACharacterThatXmlCannotRepresentIsReplacedAndReported() {
        string path = CreateStringFixture("A\u0001Bxxxxxx");
        var diagnostics = new List<SavedEventReadDiagnostic>();
        try {
            SavedEventRecord[] records = new EvtxSavedEventReader()
                .Read(new EventLogFileQuery(path) { Oldest = true }, diagnostics.Add).ToArray();
            Assert.Equal([37L, 56L], records.Take(2).Select(static record => record.RecordId!.Value));
            Assert.Equal("A\uFFFDBxxxxxx", records[0].Data["param1"]);
            SavedEventReadDiagnostic diagnostic = Assert.Single(diagnostics, static item => item.Code == "EVXEVTX203");
            Assert.Equal(4608, diagnostic.FileOffset);
            Assert.False(diagnostic.AffectsCompleteness);

            // The text belongs to record 37. A filter that rules this record out does not read it.
            Assert.Equal(56, new EvtxSavedEventReader().Read(
                new EventLogFileQuery(path) { Oldest = true, XPath = "*[System[EventRecordID>37]]" }).First().RecordId);
        } finally {
            File.Delete(path);
        }
    }

    private static string CreateStringFixture(string expected) {
        byte[] bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx"));
        Assert.Equal("SmsRouter", Encoding.Unicode.GetString(bytes, 6500, 18));
        byte[] replacement = Encoding.Unicode.GetBytes(expected);
        Assert.Equal(18, replacement.Length);
        Buffer.BlockCopy(replacement, 0, bytes, 6500, replacement.Length);
        const int chunk = 4096;
        int freeSpace = checked((int)BitConverter.ToUInt32(bytes, chunk + 0x30));
        Buffer.BlockCopy(BitConverter.GetBytes(EvtxChecksum.Compute(bytes,
            chunk + 512, freeSpace - 512)), 0, bytes, chunk + 0x34, 4);
        var header = new byte[120 + 384];
        Buffer.BlockCopy(bytes, chunk, header, 0, 120);
        Buffer.BlockCopy(bytes, chunk + 128, header, 120, 384);
        Buffer.BlockCopy(BitConverter.GetBytes(EvtxChecksum.Compute(header, 0, header.Length)),
            0, bytes, chunk + 0x7C, 4);
        string path = Path.Combine(Path.GetTempPath(), $"EventViewerX-text-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void ValidWindowsFileIsReadCompletelyWithoutDiagnostics() {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx");
        var diagnostics = new List<SavedEventReadDiagnostic>();

        SavedEventRecord[] records = new EvtxSavedEventReader()
            .Read(new EventLogFileQuery(path) { Oldest = true }, diagnostics.Add).ToArray();

        // Windows wrote both checksums, so silence here also proves the checksum algorithm.
        Assert.Empty(diagnostics);
        Assert.Equal(184, records.Length);
        Assert.All(records, static record => {
            Assert.True(record.FileOffset > 0);
            Assert.Equal("http://schemas.microsoft.com/win/2004/08/events/event",
                XDocument.Parse(record.RawXml).Root!.Name.NamespaceName);
        });
    }

    // The expected text was produced by the Windows Eventing API from the same bytes.
    [Theory]
    [InlineData(0x02, "41E900", "Aé")]
    [InlineData(0x03, "FE", "-2")]
    [InlineData(0x04, "FE", "254")]
    [InlineData(0x05, "FEFF", "-2")]
    [InlineData(0x06, "FEFF", "65534")]
    [InlineData(0x07, "FBFFFFFF", "-5")]
    [InlineData(0x08, "00286BEE", "4000000000")]
    [InlineData(0x09, "FBFFFFFFFFFFFFFF", "-5")]
    [InlineData(0x0A, "FFFFFFFFFFFFFFFF", "18446744073709551615")]
    [InlineData(0x0B, "CDCCCC3D", "0.1")]
    [InlineData(0x0B, "0000804B", "1.677722e+007")]
    [InlineData(0x0C, "48AFBC9AF2D77A3E", "1e-007")]
    [InlineData(0x0C, "000000000000F0FF", "-1.#INF")]
    [InlineData(0x0D, "02000000", "true")]
    [InlineData(0x0D, "00000000", "false")]
    [InlineData(0x0E, "AB01", "AB01")]
    [InlineData(0x0F, "78563412BC9AF0DE123456789ABCDEF0", "{12345678-9abc-def0-1234-56789abcdef0}")]
    [InlineData(0x10, "FF000000", "0xff")]
    [InlineData(0x10, "FF00000000000000", "0xff")]
    [InlineData(0x11, "0000000000000000", "1601-01-01T00:00:00.0000000Z")]
    [InlineData(0x12, "EA07030005001B00040005000600 4E00", "2026-03-27T04:05:06.0780000Z")]
    [InlineData(0x13, "01020000000000052000000020020000", "S-1-5-32-544")]
    [InlineData(0x13, "010100010000000007000000", "S-1-0x100000000-7")]
    [InlineData(0x14, "CDAB0000", "0xabcd")]
    [InlineData(0x15, "CDABEFCDAB000000", "0xabcdefabcd")]
    public void TypedValuesUseWindowsText(byte type, string hex, string expected) {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(
            data => data.Element("Data", text => text.Substitution(0, type)),
            (type, Convert.FromHexString(hex.Replace(" ", string.Empty))));

        Assert.Equal(expected, ReadEventData(file).Value);
    }

    [Fact]
    public void ArraysRepeatTheirElement() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(
            data => data
                .Element("Data", text => text.Substitution(0, 0x81), [("Name", value => value.Text("text"))])
                .Element("Data", text => text.Substitution(1, 0x87)),
            (0x81, Encoding.Unicode.GetBytes("a\0\0b\0")),
            (0x87, [1, 0, 0, 0, 0xFE, 0xFF, 0xFF, 0xFF]));

        XElement data = ReadEventData(file);

        Assert.Equal(["a", "", "b", "1", "-2"], data.Elements().Select(static item => item.Value));
        Assert.Equal(3, data.Elements().Count(static item => (string?)item.Attribute("Name") == "text"));
    }

    [Fact]
    public void NullOptionalValuesRemoveOnlyTheirElementOrAttribute() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(
            data => data
                .Element("Dependent", text => text.Text("x"), null, dependency: 0)
                .Element("Optional", text => text.Substitution(0, optional: true))
                .Element("Normal", text => text.Substitution(0))
                .Element("Attributes", null, [
                    ("Gone", value => value.Substitution(0, optional: true)),
                    ("Kept", value => value.Substitution(1, optional: true))
                ]),
            (0x00, []),
            (0x01, []));

        XElement data = ReadEventData(file);

        Assert.Equal(["Normal", "Attributes"], data.Elements().Select(static item => item.Name.LocalName));
        Assert.Equal("Kept", Assert.Single(data.Elements().Last().Attributes()).Name.LocalName);
    }

    [Fact]
    public void NestedTemplatesAndSharedDefinitionsKeepTheirOwnValues() {
        var file = new SyntheticEvtx();
        uint outer = 0;
        file.AddRecord(record => {
            record.Fragment();
            outer = record.Position + 10;
            record.TemplateInstance(definition => definition.Event(
                data => data.Element("Data", text => text.Substitution(0, 0x21))), (0x01, Encoding.Unicode.GetBytes("plain")));
        });
        file.AddRecord(record => {
            record.Fragment().TemplateReference(outer).U32(1);
            uint specification = record.Position;
            record.U32(0);
            uint start = record.Position;
            record.Fragment().TemplateInstance(
                definition => definition.Element("Inner", text => text.Substitution(0, 0x04)), (0x04, [99])).U8(0);
            record.Patch(specification, (record.Position - start) | 0x21u << 16);
        });

        XElement[] events = ReadEvents(file).Select(static item => GetEventData(item)).ToArray();

        Assert.Equal("plain", events[0].Value);
        Assert.Equal("99", events[1].Descendants().Single(static item => item.Name.LocalName == "Inner").Value);
    }

    [Fact]
    public void LiteralAndTemplateRecordsCanShareAFile() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("template")));
        file.AddRecord(record => record.Fragment().Event(
            data => data.Element("Data", text => text.Text("literal"), null, dependency: null), dependency: null).U8(0));

        Assert.Equal(["template", "literal"], ReadEvents(file).Select(static item => GetEventData(item).Value));
    }

    [Fact]
    public void NestedValuesHaveTheNamesAboveThemAndComeFromTheFirstContainer() {
        SavedEventRecord record = Assert.Single(ReadEvents(CreateUnusualEvents()), static item => item.Data.ContainsKey("First/Name"));

        Assert.Equal(["1", "2", "3", ""], new[] { "First/Name", "First/Deep/Name", "Second/Name", "Second/Empty" }.Select(name => record.Data[name]));
        Assert.Equal("4", record.Data["Name"]);
    }

    [Theory]
    [InlineData("Active Directory Web Services.evtx")]
    [InlineData("NamedFilterExamples.evtx")]
    [InlineData("ForwardedEvents-Literal-Sanitized.evtx")]
    [InlineData(null)]
    public void FieldsMatchTheStrictXmlProjection(string? fileName) {
        // The reader takes fields from its own XML without a document. The public projector parses that XML strictly.
        SavedEventRecord[] records = fileName == null
            ? ReadEvents(CreateUnusualEvents())
            : TemporaryEvtx.Read(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName)));

        Assert.NotEmpty(records);
        foreach (SavedEventRecord record in records) {
            SavedEventRecord expected = SavedEventXmlProjector.Create(record.RawXml, record.RecordId, record.TimeCreatedUtc);
            Assert.Equal(expected.Data, record.Data);
            expected.Data = record.Data;
            expected.FileOffset = record.FileOffset;
            Assert.Equivalent(expected, record, strict: true);
        }
    }

    [Fact]
    public void ABinaryValueGoesByItsOwnName() {
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("first")).Element("Binary", text => text.Text("0A0B")).Element("Data", text => text.Text("second")));

        IReadOnlyDictionary<string, string> data = Assert.Single(ReadEvents(file)).Data;

        Assert.Equal("first", data["NoNameA0"]);
        Assert.Equal("0A0B", data["Binary"]);
        Assert.Equal("second", data["NoNameA1"]);
    }

    private static SyntheticEvtx CreateUnusualEvents() {
        var file = new SyntheticEvtx();
        string[] values = ["", " ", "\t\n", " x ", "\r\n", "<a b=\"c\">&amp;'</a>", "\U0001F600", "]]>", new string('x', 200)];
        foreach (string value in values) {
            file.AddTemplateEvent(data => data
                .Element("Data", text => text.Text(value), [("Name", name => name.Text(value))])
                .Element("Data", text => text.Text(value))
                .Element("Data", text => text.Text("a").Element("Inner", inner => inner.Text(value)).Text(value))
                .Element("Data", text => text.Text(value).Text(value), [("Other", name => name.Text("o")), ("Name", name => name.Text("n"))]));
        }
        file.AddTemplateEvent(data => data.Element("UserData", user => user
            .Element("Outer", outer => outer.Element("Leaf", leaf => leaf.Text("1")).Element("Empty"), [("xmlns", name => name.Text("urn:example"))])));
        file.AddTemplateEvent(data => data.Element("UserData", user => user.Element("Outer", outer => outer
            .Element("First", first => first.Element("Name", leaf => leaf.Text("1")).Element("Deep", deep => deep.Element("Name", leaf => leaf.Text("2"))))
            .Element("Second", second => second.Element("Name", leaf => leaf.Text("3")).Element("Empty")))
            .Element("Later", later => later.Element("First", first => first.Element("Name", leaf => leaf.Text("4"))))));
        file.AddTemplateEvent(data => data.Element("Data", text => text.Text("v"), [("xml:space", name => name.Text("preserve"))]));
        return file;
    }

    private static XElement ReadEventData(SyntheticEvtx file) => GetEventData(Assert.Single(ReadEvents(file)));

    private static XElement GetEventData(SavedEventRecord record) =>
        XDocument.Parse(record.RawXml, LoadOptions.PreserveWhitespace).Root!.Elements()
            .Single(static item => item.Name.LocalName == "EventData");

    private static SavedEventRecord[] ReadEvents(SyntheticEvtx file) {
        var diagnostics = new List<SavedEventReadDiagnostic>();
        SavedEventRecord[] records = TemporaryEvtx.Read(file.ToArray(), diagnostics.Add);
        Assert.Empty(diagnostics);
        return records;
    }
}

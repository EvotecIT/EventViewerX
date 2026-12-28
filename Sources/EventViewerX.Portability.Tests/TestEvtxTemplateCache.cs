using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

/// <summary>Every synthetic template has the same identifier, so only its bytes and names tell two of them apart.</summary>
public sealed class TestEvtxTemplateCache {
    [Fact]
    public void ALaterChunkUsesTheSameTemplateAgain() {
        var file = new SyntheticEvtx();
        AddEvent(file, "Data", "fixed");
        file.EndChunk();
        // Another record moves the template, so all its name offsets differ.
        file.AddRecord(chunk => chunk.Fragment().Element("Other", text => text.Text("x"), dependency: null));
        AddEvent(file, "Data", "fixed");
        file.EndChunk();
        file.AddRecord(chunk => chunk.Fragment().Element("Other", text => text.Text("longer"), dependency: null));
        AddEvent(file, "Data", "fixed");

        EvtxBinXmlElement[] roots = ReadRoots(file.ToArray(), "Event");

        Assert.Equal(3, roots.Length);
        Assert.Same(roots[0], roots[1]);
        Assert.Same(roots[0], roots[2]);
    }

    [Theory]
    [InlineData("Data", "other")]
    [InlineData("Dxta", "fixed")]
    public void ATemplateWithOtherTextOrNamesIsReadAgain(string name, string text) {
        var file = new SyntheticEvtx();
        AddEvent(file, "Data", "fixed");
        file.EndChunk();
        AddEvent(file, name, text);
        file.EndChunk();
        AddEvent(file, "Data", "fixed");

        Assert.Equal(
            [$"<Data>fixed</Data>", $"<{name}>{text}</{name}>", "<Data>fixed</Data>"],
            TemporaryEvtx.Read(file.ToArray()).Select(static record => EventData(record.RawXml)));
    }

    [Fact]
    public void ATemplateThatRefersToAnotherNameIsReadAgain() {
        var file = new SyntheticEvtx();
        foreach (string name in new[] { "Abcd", "Efgh", "Abcd" }) {
            // The record before it stores the name, so the templates differ only in an offset or not at all.
            file.AddTemplateEvent(data => data.Element(name));
            AddEvent(file, name, "fixed");
            file.EndChunk();
        }

        Assert.Equal(
            ["<Abcd>fixed</Abcd>", "<Efgh>fixed</Efgh>", "<Abcd>fixed</Abcd>"],
            TemporaryEvtx.Read(file.ToArray()).Where((_, index) => index % 2 == 1).Select(static record => EventData(record.RawXml)));
    }

    [Fact]
    public void ADamagedNameInALaterChunkIsStillReported() {
        var file = new SyntheticEvtx();
        for (int chunk = 0; chunk < 2; chunk++) {
            AddEvent(file, "Data", "fixed");
            file.EndChunk();
        }
        byte[] bytes = file.ToArray();
        int name = bytes.AsSpan(4096 + 65536).IndexOf("D\0a\0t\0a\0"u8);
        bytes[4096 + 65536 + name] = (byte)' ';
        var diagnostics = new List<SavedEventReadDiagnostic>();

        Assert.Single(TemporaryEvtx.Read(bytes, diagnostics.Add));

        Assert.Contains("A BinXML name is not a valid XML name.",
            Assert.Single(diagnostics, static item => item.Code == "EVXEVTX202").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCacheIsBounded() {
        var cache = new EvtxTemplateCache();
        var element = new EvtxBinXmlElement("Event", EvtxBinXmlElement.NoDependency);
        byte[] chunk = new byte[65536];
        var first = new EvtxTemplateDefinition(element, 1, chunk, 512, 60_000, []);
        cache.Keep(Id(0), first);
        Assert.Same(first, cache.Find(Id(0), chunk, chunk.Length, 512, 60_000));
        Assert.Null(cache.Find(Id(1), chunk, chunk.Length, 512, 60_000));

        for (int index = 1; index < 20; index++) {
            cache.Keep(Id(index), new EvtxTemplateDefinition(element, 1, chunk, 512, 60_000, []));
        }
        Assert.Null(cache.Find(Id(0), chunk, chunk.Length, 512, 60_000));

        var names = Enumerable.Repeat(new EvtxNameReference(0, new string('n', 30_000), false), 40).ToList();
        cache.Keep(Id(99), new EvtxTemplateDefinition(element, 1, chunk, 512, 60_000, names));
        Assert.Null(cache.Find(Id(99), chunk, chunk.Length, 512, 60_000));

        static Guid Id(int number) => new(number, 0, 0, new byte[8]);
    }

    private static void AddEvent(SyntheticEvtx file, string name, string text) =>
        file.AddRecord(chunk => chunk.Fragment().TemplateInstance(definition => definition.Element("Event", root => root
            .Element("System", system => system
                .Element("Provider", null, [("Name", value => value.Text("Synthetic"))])
                .Element("EventID", value => value.Text("7"))
                .Element("Channel", value => value.Text("Synthetic")))
            .Element("EventData", data => data.Element(name, value => value.Text(text))),
            [("xmlns", value => value.Text("http://schemas.microsoft.com/win/2004/08/events/event"))])));

    private static string EventData(string xml) {
        const string start = "<EventData>";
        int from = xml.IndexOf(start, StringComparison.Ordinal) + start.Length;
        return xml[from..xml.IndexOf("</EventData>", StringComparison.Ordinal)];
    }

    private static EvtxBinXmlElement[] ReadRoots(byte[] bytes, string name) {
        var parser = new EvtxBinXmlParser();
        var roots = new List<EvtxBinXmlElement>();
        foreach (EvtxRecord record in EvtxContainer.ReadRecords(new MemoryStream(bytes), null, CancellationToken.None)) {
            parser.BeginRecord(record);
            roots.AddRange(parser.ReadFragments(record.PayloadStart, record.PayloadEnd)
                .Select(static fragment => fragment.Root).Where(root => root.Name == name));
        }
        return roots.ToArray();
    }
}

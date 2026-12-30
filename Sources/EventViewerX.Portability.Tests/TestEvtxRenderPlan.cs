using System.Text;
using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

/// <summary>
/// The first records of a template are written in the general way and later ones from its plan.
/// <see cref="TemporaryEvtx.Read"/> compares the exported XML, diagnostics and error with the general way.
/// </summary>
public sealed class TestEvtxRenderPlan {
    private static readonly (byte Type, byte[] Data) Null = (0x00, []);
    private static readonly (byte Type, byte[] Data)[] Plain = [
        (0x06, BitConverter.GetBytes((ushort)4624)), (0x01, Encoding.Unicode.GetBytes("attribute")), (0x08, BitConverter.GetBytes(1u)),
        (0x01, Encoding.Unicode.GetBytes("a <b> & \"c\"")), (0x08, BitConverter.GetBytes(7u)), (0x04, [5])
    ];

    [Theory]
    [InlineData(0, 0x00, "")]                 // event ID without a value
    [InlineData(0, 0x01, "")]                 // empty event ID
    [InlineData(0, 0x01, "abc")]              // event ID that is not a number
    [InlineData(0, 0x01, "-1")]
    [InlineData(0, 0x86, "\u0001\u0002")]     // array of event IDs
    [InlineData(1, 0x00, "")]                 // optional attribute
    [InlineData(1, 0x81, "one\0two\0")]       // array in an attribute
    [InlineData(1, 0x01, "tab\tand \"quote\"")]
    [InlineData(2, 0x00, "")]                 // element that depends on the value
    [InlineData(3, 0x00, "")]                 // optional element
    [InlineData(3, 0x01, "")]
    [InlineData(3, 0x81, "one\0two\0")]       // array repeats its element
    [InlineData(3, 0x01, "control \u0001")]   // needs the strict parser
    [InlineData(3, 0x01, "\uD83D\uDE00 pair")]
    [InlineData(3, 0x30, "x")]                // unknown type
    [InlineData(4, 0x00, "")]                 // value that is not optional
    [InlineData(4, 0x08, "")]                 // too short for its type
    public void UnusualValuesGiveTheSameXmlAsBefore(int slot, byte type, string text) {
        (byte Type, byte[] Data)[] changed = [.. Plain];
        changed[slot] = (type, Encoding.Unicode.GetBytes(text));

        TryRead(CreateFile(Plain, Plain, Plain, Plain, changed, Plain, changed));
    }

    [Fact]
    public void ATemplateFirstUsedByARejectedPlanStillCountsTowardsTheLimit() {
        // The repeated value stays just below the limit unless its definition is counted.
        SyntheticEvtx file = CreateNested(
            definition => definition.Event(data => data.Element("Data", content => {
                for (int index = 0; index < 99; index++) {
                    content.Substitution(0, 0x21);
                }
                for (int index = 0; index < 100; index++) {
                    content.Element("P");
                }
            })),
            inner => inner.Element("Inner", content => {
                for (int index = 0; index < 500; index++) {
                    content.Element("V");
                }
            }),
            plainRecords: 2);

        var diagnostics = new List<SavedEventReadDiagnostic>();
        TemporaryEvtx.Read(file.ToArray(), diagnostics.Add);
        Assert.Contains("tokens", Assert.Single(diagnostics, static item => item.Code == "EVXEVTX202").Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEventIdInAnInsertedValueComesBeforeTheOneOfTheTemplate() {
        SyntheticEvtx file = CreateNested(
            definition => definition.Element("Event", root => root
                .Element("System", system => DefineSystem(system.Substitution(0, 0x21)))
                .Element("EventData")),
            inner => inner.Element("EventID", value => value.Text("abc")),
            plainRecords: 4);

        // The first ID counts, and it is not a number.
        Assert.Equal(4, TryRead(file)!.Length);
    }

    [Fact]
    public void AFilterCountsATemplateThatItFoundFirst() {
        SyntheticEvtx file = CreateNested(
            definition => definition.Element("Event", root => {
                root.Element("System", system => DefineSystem(system));
                for (int index = 0; index < 99; index++) {
                    root.Substitution(0, 0x21);
                }
                root.Element("EventData", data => {
                    for (int index = 0; index < 100; index++) {
                        data.Element("P");
                    }
                });
            }),
            inner => inner.Element("Inner", content => {
                for (int index = 0; index < 500; index++) {
                    content.Element("V");
                }
            }),
            plainRecords: 1);

        foreach (string xpath in new[] { "*", "*[System[(EventID=4624)]]" }) {
            var diagnostics = new List<SavedEventReadDiagnostic>();
            TemporaryEvtx.Read(file.ToArray(), diagnostics.Add, xpath: xpath);
            Assert.Contains("tokens", Assert.Single(diagnostics, static item => item.Code == "EVXEVTX202").Message, StringComparison.Ordinal);
        }
    }

    private static SyntheticEvtx DefineSystem(SyntheticEvtx system) => system
        .Element("Provider", null, [("Name", value => value.Text("Synthetic"))])
        .Element("EventID", value => value.Text("4624"))
        .Element("TimeCreated", null, [("SystemTime", value => value.Text("2026-01-02T03:04:05.0000000Z"))])
        .Element("EventRecordID", value => value.Text("1"))
        .Element("Channel", value => value.Text("Synthetic"))
        .Element("Computer", value => value.Text("host.example.test"));

    /// <summary>Creates records whose only value is a number, and a last one whose value is an event fragment.</summary>
    private static SyntheticEvtx CreateNested(Action<SyntheticEvtx> outer, Action<SyntheticEvtx> inner, int plainRecords) {
        var file = new SyntheticEvtx();
        uint template = 0;
        for (int number = 0; number <= plainRecords; number++) {
            file.AddRecord(record => {
                record.Fragment();
                if (template == 0) {
                    template = record.Position + 10;
                    record.TemplateInstance(outer, ((byte)0x04, new byte[] { 7 }));
                    return;
                }
                record.TemplateReference(template);
                if (number < plainRecords) {
                    record.Values(((byte)0x04, new byte[] { 7 }));
                    return;
                }
                record.U32(1);
                uint specification = record.Position;
                record.U32(0);
                uint start = record.Position;
                record.Fragment().TemplateInstance(inner).U8(0);
                record.Patch(specification, (record.Position - start) | 0x21u << 16);
            });
        }
        return file;
    }

    [Fact]
    public void AnArrayInAnOmittedAttributeStillRepeatsItsElement() {
        var file = new SyntheticEvtx();
        uint template = 0;
        for (int number = 0; number < 6; number++) {
            (byte, byte[])[] values = [Null, number > 3 ? ((byte)0x81, Encoding.Unicode.GetBytes("a\0b\0")) : ((byte)0x01, Encoding.Unicode.GetBytes("a"))];
            file.AddRecord(record => {
                record.Fragment();
                if (template == 0) {
                    template = record.Position + 10;
                    record.TemplateInstance(definition => definition.Event(data => data
                        .Element("Data", text => text.Text("x"), [("Name", name => name.Substitution(0, optional: true).Substitution(1))])), values);
                } else {
                    record.TemplateReference(template).Values(values);
                }
            });
        }

        SavedEventRecord[] records = TryRead(file)!;

        Assert.Contains("<Data>x</Data></EventData>", records[3].RawXml, StringComparison.Ordinal);
        Assert.Contains("<Data>x</Data><Data>x</Data></EventData>", records[5].RawXml, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    public void MissingValuesAreReportedAsBefore(int count) =>
        TryRead(CreateFile(Plain, Plain, Plain, Plain, Plain[..count], Plain));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NestedTemplatesUseTheirOwnValues(bool isEventIdNested) {
        var file = new SyntheticEvtx();
        uint outer = 0;
        uint inner = 0;
        for (int number = 0; number < 8; number++) {
            (byte Type, byte[] Data) value = number == 5 ? Null : number == 6 ? ((byte)0x81, Encoding.Unicode.GetBytes("a\0b\0")) : ((byte)0x04, new[] { (byte)number });
            file.AddRecord(record => {
                record.Fragment();
                if (outer == 0) {
                    outer = record.Position + 10;
                    record.TemplateInstance(definition => Define(definition), Plain);
                    return;
                }
                record.TemplateReference(outer).U32((uint)Plain.Length);
                uint specification = record.Position;
                int nestedSlot = isEventIdNested ? 0 : 4;
                foreach ((byte type, byte[] data) in Plain) {
                    record.U16((ushort)data.Length).U8(type).U8(0);
                }
                for (int slot = 0; slot < Plain.Length; slot++) {
                    if (slot != nestedSlot) {
                        record.Raw(Plain[slot].Data);
                        continue;
                    }
                    uint start = record.Position;
                    record.Fragment();
                    if (inner == 0) {
                        inner = record.Position + 10;
                        record.TemplateInstance(definition => definition.Element("Inner", root => root
                            .Element("Value", text => text.Substitution(0, 0x04, optional: true))), value);
                    } else {
                        record.TemplateReference(inner).Values(value);
                    }
                    record.U8(0);
                    record.Patch(specification + (uint)slot * 4, (record.Position - start) | 0x21u << 16);
                }
            });
        }

        SavedEventRecord[]? records = TryRead(file);

        if (!isEventIdNested) {
            Assert.Equal(8, records!.Length);
            Assert.Contains("<Inner><Value>7</Value></Inner>", records[7].RawXml, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void OnlyAnEventWithItsIdInSystemHasAPlan() {
        var builder = new EvtxRenderPlanBuilder();
        static EvtxBinXmlElement Create(string name, params EvtxBinXmlNode[] content) {
            var element = new EvtxBinXmlElement(name, EvtxBinXmlElement.NoDependency);
            element.Content.AddRange(content);
            element.Seal();
            return element;
        }
        EvtxBinXmlNode id = EvtxBinXmlNode.FromElement(Create("EventID", EvtxBinXmlNode.FromSubstitution(0, optional: false)));
        EvtxBinXmlNode system = EvtxBinXmlNode.FromElement(Create("System", id));
        EvtxBinXmlNode data = EvtxBinXmlNode.FromElement(Create("EventData"));

        EvtxRenderPlan plan = builder.TryCreate(Create("Event", system, data), isEvent: true)!;
        Assert.Equal(
            ["<Event><System><EventID>", null, null, null, "</EventID></System><EventData /></Event>"],
            plan.Steps.Select(static step => step.Text));
        Assert.Equal(2, plan.Depth);
        Assert.Null(builder.TryCreate(Create("Event", data, system), isEvent: true));
        Assert.Null(builder.TryCreate(Create("Event", id), isEvent: true));
        Assert.Null(builder.TryCreate(Create("Event", system, EvtxBinXmlNode.FromElement(Create("x:Data"))), isEvent: true));
        Assert.NotNull(builder.TryCreate(Create("Event", data, system), isEvent: false));
    }

    private static SyntheticEvtx CreateFile(params (byte, byte[])[][] records) {
        var file = new SyntheticEvtx();
        uint template = 0;
        foreach ((byte, byte[])[] values in records) {
            file.AddRecord(record => {
                record.Fragment();
                if (template == 0) {
                    template = record.Position + 10;
                    record.TemplateInstance(definition => Define(definition), values);
                } else {
                    record.TemplateReference(template).Values(values);
                }
            });
        }
        return file;
    }

    private static void Define(SyntheticEvtx definition) => definition.Element("Event", root => root
        .Element("System", system => system
            .Element("Provider", null, [("Name", value => value.Text("Synthetic"))])
            .Element("EventID", value => value.Substitution(0, 0x06, optional: true))
            .Element("TimeCreated", null, [("SystemTime", value => value.Text("2026-01-02T03:04:05.0000000Z"))])
            .Element("EventRecordID", value => value.Text("1"))
            .Element("Correlation", null, [("ActivityID", value => value.Substitution(1, optional: true))])
            .Element("Channel", value => value.Text("Synthetic"))
            .Element("Computer", value => value.Text("host.example.test")))
        .Element("EventData", data => data
            .Element("Data", value => value.Text("depends"), [("Name", value => value.Text("Dependent"))], dependency: 2)
            .Element("Data", value => value.Substitution(3, optional: true), [("Name", value => value.Text("Optional"))])
            .Element("Data", value => value.Text("before ").Substitution(4, 0x08).Text(" after"), [("Name", value => value.Text("Mixed"))])
            .Element("Data", value => value.Substitution(5, 0x04), [("Name", value => value.Substitution(5, 0x04))])));

    /// <summary>Damaged files may stop with an error, which was compared as well.</summary>
    private static SavedEventRecord[]? TryRead(SyntheticEvtx file) {
        try {
            return TemporaryEvtx.Read(file.ToArray());
        } catch (Exception exception) when (exception is InvalidDataException or System.Xml.XmlException) {
            return null;
        }
    }
}

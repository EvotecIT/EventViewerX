using System.Text;
using System.Xml.Linq;
using EventViewerX.Native;
using EventViewerX.Providers;
using Xunit;
using FieldType = EventViewerX.Providers.EventProviderFieldType;

namespace EventViewerX.Tests;

/// <summary>
/// Builds provider DLLs and lets Windows decode the encoded payloads.
/// </summary>
public sealed class TestTypedEventDecoding {
    public static TheoryData<FieldType, object?, string, string, string> Values => new() {
        { FieldType.Int8, (sbyte)-5, "", "", "-5" },
        { FieldType.UInt8, (byte)250, "", "", "250" },
        { FieldType.Int16, (short)-30000, "", "", "-30000" },
        { FieldType.UInt16, (ushort)60000, "", "", "60000" },
        { FieldType.Int32, -2000000000, "", "", "-2000000000" },
        { FieldType.UInt32, 4000000000U, "", "", "4000000000" },
        { FieldType.Int64, long.MinValue, "", "", "-9223372036854775808" },
        { FieldType.UInt64, ulong.MaxValue, "", "", "18446744073709551615" },
        { FieldType.Float, 1.5f, "", "", "1.500000" },
        { FieldType.Double, -2.25d, "", "", "-2.250000" },
        { FieldType.Boolean, true, "", "", "true" },
        { FieldType.Guid, "00112233-4455-6677-8899-aabbccddeeff", "", "", "{00112233-4455-6677-8899-aabbccddeeff}" },
        { FieldType.Sid, "S-1-5-32-544", "", "", "S-1-5-32-544" },
        { FieldType.FileTime, "2026-07-01T12:34:56.7891234Z", "win:DateTimeCultureInsensitive", "", "2026-07-01T12:34:56.789123400Z" },
        { FieldType.SystemTime, "2026-07-01T12:34:56.789Z", "win:DateTimeCultureInsensitive", "", "2026-07-01T12:34:56.789Z" },
        { FieldType.HexInt32, "0x80070005", "", "", "0x80070005" },
        { FieldType.HexInt32, 0x80070005U, "", "", "0x80070005" },
        { FieldType.HexInt32, 0xC0000022L, "", "", "0xC0000022" },
        { FieldType.HexInt32, unchecked((int)0x80070005), "", "", "0x80070005" },
        { FieldType.HexInt64, 0xFFFFFFFF00000001UL, "", "", "0xFFFFFFFF00000001" },
        { FieldType.UnicodeString, "Zażółć 日本 😀", "", "", "Zażółć 日本 😀" },
        { FieldType.UnicodeString, null, "", "", "" },
        { FieldType.UnicodeString, "abc", "", "3", "abc" },
        { FieldType.UnicodeString, "abc", "", "10", "abc" },
        { FieldType.AnsiString, "plain", "", "", "plain" },
        { FieldType.AnsiString, "abc", "", "3", "abc" },
        { FieldType.AnsiString, "żółć 日本", "win:Utf8", "", "żółć 日本" },
        { FieldType.AnsiString, "{\"a\":\"ż\"}", "win:Json", "", "{\"a\":\"ż\"}" },
        { FieldType.AnsiString, "<a>ż</a>", "win:Xml", "", "<a>ż</a>" },
        { FieldType.Binary, new byte[] { 1, 2, 254, 255 }, "", "4", "0x0102FEFF" },
        { FieldType.Binary, new object[] { (byte)1, 2, 254L }, "", "3", "0x0102FE" },
        // Windows prints a port as it is stored in a sockaddr: 443 is 0x01BB.
        { FieldType.UInt16, (ushort)0xBB01, "win:Port", "", "443" }
    };

    // The sentinel after the value shows when a value has the wrong size.
    [Theory]
    [MemberData(nameof(Values))]
    public void WindowsReadsBackEveryFieldType(
        FieldType type, object? value, string outputType, string length, string expected) {

        if (!OperatingSystem.IsWindows()) return;
        EventProviderDefinition provider = CreateProvider();
        provider.AddEvent(CreateEvent(
            "Value",
            1,
            new EventProviderFieldDefinition {
                Name = "Value", Type = type, CustomOutputType = outputType, Length = length
            },
            EventProviderFieldDefinition.Create("After", FieldType.UInt32)));

        TdhEventDecoder.DecodedEvent decoded = BuildAndDecode(provider, value, 777U);

        Assert.Equal(expected, decoded.Fields["Value"]);
        Assert.Equal("777", decoded.Fields["After"]);
        Assert.Equal(0, decoded.UnreadBytes);
    }

    [Fact]
    public void WindowsReadsBackValuesWithAReferencedLengthAndCount() {
        if (!OperatingSystem.IsWindows()) return;
        EventProviderDefinition provider = CreateProvider();
        provider.AddEvent(CreateEvent(
            "Dimensions",
            1,
            EventProviderFieldDefinition.Create("TextLength", FieldType.UInt16),
            new EventProviderFieldDefinition { Name = "Text", Type = FieldType.UnicodeString, Length = "TextLength" },
            EventProviderFieldDefinition.Create("Count", FieldType.UInt16),
            new EventProviderFieldDefinition { Name = "Names", Type = FieldType.UnicodeString, Count = "Count" },
            EventProviderFieldDefinition.Create("After", FieldType.UInt32)));

        TdhEventDecoder.DecodedEvent decoded =
            BuildAndDecode(provider, 3, "abc", 3, new[] { "a", "", "ż" }, 777U);

        Assert.Equal("abc", decoded.Fields["Text"]);
        Assert.Equal("a||ż", decoded.Fields["Names"]);
        Assert.Equal("777", decoded.Fields["After"]);
        Assert.Equal(0, decoded.UnreadBytes);
    }

    [Fact]
    public void WindowsResolvesChannelsMapsKeywordsAndStandardNames() {
        if (!OperatingSystem.IsWindows()) return;
        EventProviderDefinition provider = CreateProvider();
        provider.AddChannel(EventProviderChannelDefinition.Operational("Second", provider.Name + "/Second"));
        provider.Keywords.Add(new EventProviderKeywordDefinition { Name = "Compliance", Mask = 2 });
        // Declared in reverse name order on purpose.
        provider.Maps.Add(CreateMap("Status", EventProviderMapKind.Value, (1, "Good"), (2, "Bad")));
        provider.Maps.Add(CreateMap("Options", EventProviderMapKind.Bit, (1, "One"), (4, "Four")));
        EventProviderEventDefinition item = CreateEvent(
            "Mapped",
            1,
            new EventProviderFieldDefinition { Name = "State", Type = FieldType.UInt32, Map = "Status" },
            new EventProviderFieldDefinition { Name = "Flags", Type = FieldType.UInt32, Map = "Options" });
        item.Channel = "Second";
        item.Level = "win:Warning";
        item.Opcode = "win:Start";
        item.Keywords.AddRange(new[] { "win:AuditSuccess", "Compliance" });
        item.Messages["en-US"] = "State {State}";
        provider.AddEvent(item);

        TdhEventDecoder.DecodedEvent decoded = BuildAndDecode(provider, 2U, 5U);

        Assert.Equal("Second", decoded.Channel);
        Assert.Equal("Warning", decoded.Level);
        Assert.Equal("Start", decoded.Opcode);
        Assert.Equal("Compliance|Audit Success", decoded.Keywords);
        Assert.Equal("State %1", decoded.Message);
        Assert.Equal("Bad", decoded.Fields["State"]);
        Assert.Equal(
            new[] { "One", "Four" },
            decoded.Fields["Flags"].Split('|').Select(static name => name.Trim()));
    }

    private static EventProviderDefinition CreateProvider() {
        string name = "EVX" + Guid.NewGuid().ToString("N");
        return EventProviderDefinition
            .Create(name, Guid.NewGuid(), "1.0.0")
            .AddChannel(EventProviderChannelDefinition.Operational("Operational", name + "/Operational"));
    }

    private static EventProviderEventDefinition CreateEvent(
        string name, int id, params EventProviderFieldDefinition[] fields) {

        EventProviderEventDefinition item = EventProviderEventDefinition.Create(name, id, "Operational");
        item.Fields.AddRange(fields);
        return item;
    }

    private static EventProviderMapDefinition CreateMap(
        string name, EventProviderMapKind kind, params (long Value, string Text)[] entries) {

        var map = new EventProviderMapDefinition { Name = name, Kind = kind };
        map.Entries.AddRange(entries.Select(static entry => new EventProviderMapEntryDefinition {
            Value = entry.Value,
            Messages = { ["en-US"] = entry.Text }
        }));
        return map;
    }

    private static TdhEventDecoder.DecodedEvent BuildAndDecode(
        EventProviderDefinition provider, params object?[] payload) {

        string dll = Path.Combine(Path.GetTempPath(), provider.Name + ".dll");
        try {
            EventProviderManagedCompiler.Compile(provider, dll);
            TdhEventDecoder.Load(dll);
            return TdhEventDecoder.Decode(ReadDefinition(provider), payload);
        } finally {
            File.Delete(dll);
        }
    }

    // An installed provider returns the same template through its metadata.
    private static ManifestEventDefinition ReadDefinition(EventProviderDefinition provider) {
        EventProviderEventDefinition item = Assert.Single(provider.Events);
        XElement template = XDocument
            .Parse(EventProviderManifestGenerator.Generate(provider, "provider.dll"))
            .Descendants()
            .Single(static element => element.Name.LocalName == "template");
        int channel = provider.Channels.FindIndex(candidate => candidate.Id == item.Channel);
        ulong keywords = 1UL << (63 - channel);
        foreach (string name in item.Keywords) {
            keywords |= provider.Keywords.Find(keyword => keyword.Name == name)?.Mask ??
                        EventProviderStandardMetadata.Keyword(name);
        }
        return new ManifestEventDefinition {
            ProviderName = provider.Name,
            ProviderId = provider.Id,
            Id = item.Id,
            Version = item.Version,
            Channel = (byte)(16 + channel),
            Level = EventProviderStandardMetadata.Level(item.Level),
            Opcode = item.Opcode.Length == 0 ? (byte)0 : EventProviderStandardMetadata.Opcode(item.Opcode),
            Keywords = unchecked((long)keywords),
            PayloadFields = ManifestEventWriter.ParsePayloadFields(template.ToString())
        };
    }
}

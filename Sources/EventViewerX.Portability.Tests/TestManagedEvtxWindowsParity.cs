using System.Diagnostics.Eventing.Reader;
using System.Runtime.Versioning;
using System.Xml.Linq;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestManagedEvtxWindowsParity {
    [WindowsTheory]
    [InlineData("Active Directory Web Services.evtx")]
    [InlineData("NamedFilterExamples.evtx")]
    [InlineData("ForwardedEvents-Literal-Sanitized.evtx")]
    public void RetainedFilesMatchTheWindowsEventingApi(string fileName) {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);

        XElement[] expected = ReadWindows(path);
        XElement[] actual = TemporaryEvtx.Read(File.ReadAllBytes(path))
            .Select(static record => XElement.Parse(record.RawXml)).ToArray();

        Assert.NotEmpty(expected);
        Assert.Equal(expected.Length, actual.Length);
        for (int index = 0; index < expected.Length; index++) {
            Assert.Equal(Describe(expected[index]), Describe(actual[index]));
        }
    }

    public static TheoryData<string, string> Conditions() {
        var conditions = new TheoryData<string, string>();
        void Add(string fileName, string element, string[] operators, string[] values) {
            foreach (string comparison in operators) {
                foreach (string value in values) {
                    conditions.Add(fileName, element.Replace("?", comparison + value));
                }
            }
        }
        string[] all = ["=", "!=", "<", "<=", ">", ">="];
        // Record 37 is from 06:48:20.7372386.
        Add("NamedFilterExamples.evtx", "System[TimeCreated[@SystemTime?]]", all, [
            "'2019-08-30T06:48:20.737Z'", "'2019-08-30T06:48:20.7372386Z'", "'2019-08-30T06:48:20.7379999Z'", "'2019-08-30T06:48:20.736Z'",
            "'2019-08-30T06:48:20.738Z'", "'2019-08-30T06:48:20Z'", "'2019-8-30T6:48:20.737Z'", "' 2019-08-30T06:48:20.737Z'",
            "'2019-08-30T06:48:20.737'", "'2019-08-30T08:48:20.737+02:00'", "'2019-08-30'", "'2019-13-30T06:48:20Z'", "'never'", "''"
        ]);
        Add("NamedFilterExamples.evtx", "System[Execution[@ProcessID?]]", all, ["'0x264'", "'612'", "612", "'0X264'", "'text'"]);
        Add("NamedFilterExamples.evtx", "System[EventID[@Qualifiers?]]", all, ["'0x4000'", "'16384'", "16384", "'16383'"]);
        Add("NamedFilterExamples.evtx", "System[EventID?]", all, ["'0x1b80'", "'7040'", "7040", "' 7040'", "'7040.5'", "'7040x'"]);
        Add("NamedFilterExamples.evtx", "System[EventRecordID?]", all, ["'0x25'", "37", "'37'", "037"]);
        Add("NamedFilterExamples.evtx", "System[Level?]", ["=", "!="], ["'0x4'", "4", "'text'"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System[TimeCreated[@SystemTime?]]", all, [
            "'2026-01-01T00:00:00Z'", "'2019-01-01T00:00:00.000Z'"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System[EventID?]", ["=", "!="], ["'0x1211'", "'4625'", "4625"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "EventData[Data[@Name='SubjectLogonId']?]", all, ["'0'", "'0x0'", "0", "'0X0'", "'0x1'"]);
        // These events keep their numbers as text. Windows compares only some of them as numbers.
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System[Task?]", all, ["'0x3100'", "'12544'", "12544", "'012544'", "9000"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System[Opcode?]", ["=", "!="], ["'0x0'", "'0'", "0", "'00'"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System[Version?]", ["=", "!="], ["'0x0'", "'0'", "0", "'00'"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System[Level?]", ["=", "!="], ["'0x0'", "'0'", "0"]);
        Add("ForwardedEvents-Literal-Sanitized.evtx", "System/Task?", ["=", ">"], ["'0x3100'", "12544", "9000"]);
        return conditions;
    }

    /// <summary>A query has to find the same events with both readers, also just before, at and after an event.</summary>
    [WindowsTheory]
    [MemberData(nameof(Conditions))]
    public void QueriesFindTheSameEventsAsTheWindowsEventingApi(string fileName, string condition) {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
        string xpath = $"*[{condition}]";

        Assert.Equal(
            ReadWindows(path, xpath).Select(RecordId),
            TemporaryEvtx.Read(File.ReadAllBytes(path), xpath: xpath).Select(static record => record.RecordId));
    }

    private static long? RecordId(XElement record) =>
        (long)record.Descendants().Single(static item => item.Name.LocalName == "EventRecordID");

    /// <summary>The type of a stored value decides how Windows compares it, so each type gets values around its own.</summary>
    [WindowsTheory]
    [InlineData(0x08, "10000000", "'16'|'0x10'|16|' 16'|'16 '|'+16'|'15.5'|'text'|''|'-1'|'17'")]
    [InlineData(0x07, "F0FFFFFF", "'-16'|'-15'|'-17'|'0'|'16'")]
    [InlineData(0x0A, "FFFFFFFFFFFFFFFF", "'18446744073709551615'|'0xffffffffffffffff'|'18446744073709551614'|'1'")]
    [InlineData(0x0A, "0100000000002000", "'9007199254740992'|9007199254740992|'9007199254740993'")]
    [InlineData(0x14, "10000000", "'16'|'0x10'|'0x010'|16|'0x11'|'0x'")]
    [InlineData(0x0D, "01000000", "'true'|'false'|'True'|'1'|'0'|1|0|'2'|''|'text'")]
    [InlineData(0x0D, "00000000", "'true'|'false'|'1'|'0'|''")]
    [InlineData(0x0F, "00112233445566778899AABBCCDDEEFF", "'{33221100-5544-7766-8899-AABBCCDDEEFF}'|'33221100-5544-7766-8899-aabbccddeeff'|'{00000000-0000-0000-0000-000000000000}'|'{32221101-5544-7766-8899-AABBCCDDEEFF}'|'{33221100-5544-7766-8899-AABBCCDDEEFE}'|'text'")]
    [InlineData(0x13, "010100000000000512000000", "'S-1-5-18'|'S-1-5-17'|'S-1-5-21-1-2-3-500'|'S-1-1-0'|'S-1-5-19'|'s-1-5-18'|'SYSTEM'|''")]
    [InlineData(0x01, "300078003100300041006200", "'0x10Ab'|'0x10aB'|'0x10A'|'0x10Abc'|'0x20Ab'|'4267'|''|16")]
    [InlineData(0x01, "31003600", "'16'|'0x10'|16|016|15|'017'|'2'")]
    [InlineData(0x01, "C400", "'\u00C4'|'\u00E4'")]
    public void EveryTypeOfValueIsComparedAsTheWindowsEventingApiDoes(byte type, string value, string expected) {
        byte[] data = Convert.FromHexString(value);
        var file = new SyntheticEvtx();
        file.AddTemplateEvent(item => item.Element("Data", text => text.Substitution(0, type)), (type, data));
        byte[] bytes = file.ToArray();
        string path = Path.Combine(Path.GetTempPath(), $"eventviewerx-{Guid.NewGuid():N}.evtx");
        File.WriteAllBytes(path, bytes);
        try {
            string[] comparisons = expected.Split('|').SelectMany(static item =>
                new[] { "=", "!=", "<", "<=", ">", ">=" }.Select(comparison => $"*[EventData[Data{comparison}{item}]]")).ToArray();
            Assert.Equal(
                comparisons.Select(xpath => $"{xpath} {ReadWindows(path, xpath).Length}"),
                comparisons.Select(xpath => $"{xpath} {TemporaryEvtx.Read(bytes, xpath: xpath).Length}"));
        } finally {
            File.Delete(path);
        }
    }

    [SupportedOSPlatform("windows")]
    private static XElement[] ReadWindows(string path, string xpath = "*") {
        var records = new List<XElement>();
        using var reader = new EventLogReader(new EventLogQuery(path, PathType.FilePath, xpath));
        while (reader.ReadEvent() is { } record) {
            using (record) {
                records.Add(XElement.Parse(record.ToXml()));
            }
        }
        return records.ToArray();
    }

    // Windows writes carriage returns unescaped, so XML parsing turns its CRLF into LF.
    private static IEnumerable<string> Describe(XElement root) =>
        root.DescendantsAndSelf().Select(static element =>
            $"{element.Name} [{string.Join("|", element.Attributes().Select(static item => $"{item.Name}={item.Value}").Order(StringComparer.Ordinal))}] " +
            string.Concat(element.Nodes().OfType<XText>().Select(static text => text.Value)).Replace("\r\n", "\n"));

    private sealed class WindowsTheoryAttribute : TheoryAttribute {
        public WindowsTheoryAttribute() {
            if (!OperatingSystem.IsWindows()) { Skip = "Compares with the Windows Event Log API."; }
        }
    }
}

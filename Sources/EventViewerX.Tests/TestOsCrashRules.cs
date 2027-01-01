using EventViewerX.Native;
using EventViewerX.Rules.Windows;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestOsCrashRules {
    [Theory]
    [InlineData(0x200e, "complete")]
    [InlineData(0x200f, "complete")]
    [InlineData(0x061c, "complete")]
    [InlineData(0x2066, "complete")]
    [InlineData(0x200e, "missing-date")]
    [InlineData(0x200e, "missing-time")]
    public void OSCrash_KnowsNoShutdownTimeForIncompleteFragments(int markCode, string fragments) {
        char mark = (char)markCode;
        string time = fragments == "missing-time" ? $"{mark}" : $"{mark}10:06:28 AM{mark}";
        string date = fragments == "missing-date" ? $"{mark}" : $"{mark}11/{mark}5/{mark}2026";
        EventObject source = CreateEvent(6008, "EventLog", $"""
            <Data>{time}</Data>
            <Data>{date}</Data>
            """);

        var crash = new OSCrash(source);
        DateTime? expected = fragments == "complete"
            ? new DateTime(2026, 11, 5, 10, 6, 28, DateTimeKind.Local).ToUniversalTime()
            : null;

        Assert.True(crash.CanHandle(source));
        Assert.Equal(expected, crash.ActionTimestampUtc);
        Assert.Equal(expected?.ToLocalTime() ?? source.TimeCreated, crash.When);
    }

    [Theory]
    [InlineData("05.11.2026", "10:06:28", true)]
    [InlineData("5/11/2026", "10.06.28", true)]
    [InlineData("11/5/2026", "10:06:28 AM", true)]
    [InlineData("2026/11/05", "10:06:28", true)]
    [InlineData("November 5, 2026", "10:06:28 AM", true)]
    [InlineData("2026-11-05", "10:06:28.000", true)]
    [InlineData("26-11-05", "10:06:28", true)]
    [InlineData("03.04.2026", "10:06:28", false)] // Both readings are long before the event.
    [InlineData("28.12.2026", "10:06:28", false)] // After the event.
    [InlineData("05.11.2026", "10:06:28 vorm.", false)]
    public void OSCrash_ReadsTheDateInTheOrderOfTheComputersLanguage(string date, string time, bool readable) {
        EventObject source = CreateEvent(6008, "EventLog", $"<Data>{time}</Data><Data>{date}</Data>");

        DateTime? expected = readable
            ? new DateTime(2026, 11, 5, 10, 6, 28, DateTimeKind.Local).ToUniversalTime()
            : null;
        Assert.Equal(expected, new OSCrash(source).ActionTimestampUtc);
    }

    [Theory]
    // The same moment as local time (UTC+9) and as UTC, followed by numbers that are not used.
    [InlineData("EA070B0004000500120006001C000000EA070B0004000500090006001C000000600900003C000000", true)]
    [InlineData("EA070B0004000500120006001C000000", false)]
    [InlineData("", false)]
    public void OSCrash_OfAnotherComputerHasItsTimeOnlyFromTheBinaryData(string binary, bool isKnown) {
        EventObject source = CreateEvent(6008, "EventLog", $"<Data>6:06:28 PM</Data><Data>11/5/2026</Data><Binary>{binary}</Binary>", "srv1.contoso.com");

        Assert.Equal(isKnown ? new DateTime(2026, 11, 5, 9, 6, 28, DateTimeKind.Utc) : null, new OSCrash(source).ActionTimestampUtc);
    }

    [Theory]
    [InlineData("wer")]
    [InlineData("named")]
    [InlineData("positional")]
    [InlineData("wer-positional")]
    public void OSBugCheck_MapsCodeParametersAndReportFields(string layout) {
        string data = layout switch {
            "wer" => """
                <Data Name="param1">0x0000000a (0xffff800000000001, 0x0000000000000002, 0x0000000000000000, 0xffff800000000004)</Data>
                <Data Name="param2">C:\Windows\MEMORY.DMP</Data>
                <Data Name="param3">11111111-2222-3333-4444-555555555555</Data>
                """,
            "named" => """
                <Data Name="BugcheckCode">0x0000000a</Data>
                <Data Name="BugcheckParameter1">0xffff800000000001</Data>
                <Data Name="BugcheckParameter2">0x0000000000000002</Data>
                <Data Name="BugcheckParameter3">0x0000000000000000</Data>
                <Data Name="BugcheckParameter4">0xffff800000000004</Data>
                <Data Name="DumpFile">C:\Windows\MEMORY.DMP</Data>
                <Data Name="ReportId">11111111-2222-3333-4444-555555555555</Data>
                """,
            _ => """
                <Data Name="param1">0x0000000a</Data>
                <Data Name="param2">0xffff800000000001</Data>
                <Data Name="param3">0x0000000000000002</Data>
                <Data Name="param4">0x0000000000000000</Data>
                <Data Name="param5">0xffff800000000004</Data>
                <Data Name="DumpFile">C:\Windows\MEMORY.DMP</Data>
                <Data Name="ReportId">11111111-2222-3333-4444-555555555555</Data>
                """
        };
        EventObject source = CreateEvent(1001,
            layout == "positional" ? "BugCheck" : "Microsoft-Windows-WER-SystemErrorReporting", data);

        var bugcheck = new OSBugCheck(source);

        Assert.True(bugcheck.CanHandle(source));
        Assert.Equal("0x0000000a", bugcheck.BugCheckCode);
        Assert.Equal("0xffff800000000001", bugcheck.Parameter1);
        Assert.Equal("0x0000000000000002", bugcheck.Parameter2);
        Assert.Equal("0x0000000000000000", bugcheck.Parameter3);
        Assert.Equal("0xffff800000000004", bugcheck.Parameter4);
        Assert.Equal(@"C:\Windows\MEMORY.DMP", bugcheck.DumpFile);
        Assert.Equal("11111111-2222-3333-4444-555555555555", bugcheck.ReportId);
        Assert.Equal(source.TimeCreated, bugcheck.When);
    }

    private static EventObject CreateEvent(int id, string provider, string data, string? computer = null) {
        computer ??= Environment.MachineName;
        var metadata = new NativeEventMetadata(
            provider, providerId: null, id, qualifiers: null, level: 2,
            task: null, opcode: null, keywords: null,
            timeCreated: new DateTime(2026, 11, 5, 10, 9, 31, DateTimeKind.Local),
            recordId: id, activityId: null, relatedActivityId: null,
            processId: null, threadId: null, logName: "System", machineName: computer,
            userId: null, version: null);
        string xml = $"""
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event">
              <EventData>{data}</EventData>
            </Event>
            """;
        return new EventObject(metadata, xml, bookmark: null, queriedMachine: computer, containerLog: "System");
    }
}

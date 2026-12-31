using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Principal;
using System.Reflection;
using System.Runtime.Serialization;
using Xunit;

namespace EventViewerX.Tests;

public class TestRuleHelpers
{
    [Theory]
    [InlineData("KdcErrSKeyExpired", 0x1Bu)]
    [InlineData("KdcErrAuthExp", 0x1Cu)]
    [InlineData("KdcErrPreauthBadIntegrity", 0x1Du)]
    [InlineData("KdcErrAdditionalTickets", 0x1Fu)]
    [InlineData("StatusNoTrust", 0xC000005Eu)]
    [InlineData("0xC000018B", 0xC000018Bu)]
    [InlineData("0xFFFFFF1B", null)]
    [InlineData("0x18", 0x18u)]
    public void StatusCode_AnObsoleteNameHasItsOriginalCode(string text, uint? expected)
        => Assert.Equal(expected, (uint?)EventsHelper.GetStatusCode(text));

    [Theory]
    [InlineData(@"SCSI\Disk&Ven_Contoso&Prod_Model", "Contoso")]
    [InlineData(@"SCSI\DiskContoso_Model", "Contoso")]
    [InlineData(@"SCSI\DiskContoso_Model___1.0", "Contoso")]
    public void TranslateVendor_ReadsTheVendorOfAScsiDisk(string id, string expected)
        => Assert.Equal(expected, EventsHelper.TranslateVendor(id));

    [Fact]
    public void ParseUnlabeledOsTimestamp_ParsesDateAndTime()
    {
        var data = new Dictionary<string, string>
        {
            { "NoNameA1", "2025-01-02" },
            { "NoNameA0", "13:45:00" }
        };

        var eo = BuildEventObject(message: string.Empty, provider: "TestProvider", containerLog: "System", data: data);

        var actual = Rules.RuleHelpers.ParseUnlabeledOsTimestamp(eo);
        Assert.True(actual.HasValue);

        var expectedLocal = DateTime.Parse("2025-01-02 13:45:00", CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
        Assert.Equal(expectedLocal.ToUniversalTime(), actual.Value);
    }

    [Fact]
    public void IsProvider_IsCaseInsensitive()
    {
        var eo = BuildEventObject(message: string.Empty, provider: "Microsoft-Windows-Eventlog", containerLog: "System");
        Assert.True(Rules.RuleHelpers.IsProvider(eo, "microsoft-windows-eventlog"));
        Assert.False(Rules.RuleHelpers.IsProvider(eo, "OtherProvider"));
    }

    [Fact]
    public void IsChannel_IsCaseInsensitive()
    {
        var eo = BuildEventObject(message: string.Empty, provider: "Test", containerLog: "Application");
        Assert.True(Rules.RuleHelpers.IsChannel(eo, "application"));
        Assert.False(Rules.RuleHelpers.IsChannel(eo, "System"));
    }

    [Fact]
    public void IsChannel_UsesOriginalChannelForForwardedEvents()
    {
        var eo = BuildEventObject(
            message: string.Empty,
            provider: "Test",
            containerLog: "ForwardedEvents",
            originalLog: "Security");

        Assert.True(Rules.RuleHelpers.IsChannel(eo, "security"));
        Assert.False(Rules.RuleHelpers.IsChannel(eo, "ForwardedEvents"));
        Assert.Equal("Security", eo.OriginalLogName);
        Assert.Equal("ForwardedEvents", eo.ContainerLogName);
    }

    [Fact]
    public void GetMessage_PrefersLongestAvailable()
    {
        var data = new Dictionary<string, string> { { "NoNameA0", "DataFallback" } };
        var eo = BuildEventObject(message: "Short", messageSubject: "SubjectIsLonger", provider: "P", containerLog: "C", data: data);
        Assert.Equal("SubjectIsLonger", Rules.RuleHelpers.GetMessage(eo));
    }

    [Fact]
    public void GetMessage_FallsBackToData()
    {
        var data = new Dictionary<string, string> { { "NoNameA0", "FromData" } };
        var eo = BuildEventObject(message: string.Empty, messageSubject: string.Empty, provider: "P", containerLog: "C", data: data);
        Assert.Equal("FromData", Rules.RuleHelpers.GetMessage(eo));
    }

    private static EventObject BuildEventObject(string message, string provider, string containerLog, Dictionary<string, string>? data = null, string messageSubject = "", string? originalLog = null)
    {
        var record = (FakeEventRecord)FormatterServices.GetUninitializedObject(typeof(FakeEventRecord));
        SetField(record, "_provider", provider);
        SetField(record, "_log", originalLog ?? containerLog);
        SetField(record, "_message", message);

        var eo = new TestEventObject(record, "local", EventReadMode.Message);
        eo.MessageSubject = messageSubject;
        eo.ContainerLog = containerLog;
        eo.XMLData = string.Empty;
        eo.GatheredFrom = "local";
        eo.GatheredLogName = containerLog;
        SetProperty(eo, nameof(EventObject.Data), data ?? new Dictionary<string, string>());
        SetProperty(eo, nameof(EventObject.MessageData), new Dictionary<string, string>());
        SetProperty(eo, nameof(EventObject.Attachments), Array.Empty<byte[]>());
        SetProperty(eo, nameof(EventObject.NicIdentifiers), new List<string>());

        return eo;
    }

    private static void SetField(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        f!.SetValue(target, value);
    }

    private static void SetProperty(object target, string name, object value)
    {
        var p = typeof(EventObject).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        p!.SetValue(target, value);
    }

    private sealed class FakeEventRecord : TestEventRecord
    {
        private readonly string _provider;
        private readonly string _log;
        private readonly string _message;

        public FakeEventRecord(string provider, string log, string message)
        {
            _provider = provider;
            _log = log;
            _message = message;
        }

        public override string ProviderName => _provider;
        public override string LogName => _log;
        public override string FormatDescription() => _message;
        public override long? RecordId => 0;
    }
}

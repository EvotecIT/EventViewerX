using System;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Principal;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventObjectReadMode {
    [Fact]
    public void MetadataModeDefersOptionalMutableCollectionsUntilRequested() {
        var snapshot = new TestEventObject(new SampleRecord(), "testhost", EventReadMode.Metadata);
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        Assert.Null(typeof(EventObject).GetField("_data", Flags)!.GetValue(snapshot));
        Assert.Null(typeof(EventObject).GetField("_messageData", Flags)!.GetValue(snapshot));
        Assert.Null(typeof(EventObject).GetField("_nicIdentifiers", Flags)!.GetValue(snapshot));

        snapshot.Data["Field"] = "Value";
        snapshot.MessageData["Message"] = "Subject";
        snapshot.NicIdentifiers.Add("nic");

        Assert.Equal("Value", snapshot.Data["field"]);
        Assert.Equal("Subject", snapshot.MessageData["message"]);
        Assert.Equal("nic", Assert.Single(snapshot.NicIdentifiers));
    }

    [Fact]
    public void DeferredCollectionsAreNotSharedBetweenSnapshots() {
        var first = new TestEventObject(new SampleRecord(), "testhost", EventReadMode.Metadata);
        var second = new TestEventObject(new SampleRecord(), "testhost", EventReadMode.Metadata);

        first.Data["Field"] = "Value";
        first.MessageData["Message"] = "Subject";
        first.NicIdentifiers.Add("nic");

        Assert.Empty(second.Data);
        Assert.Empty(second.MessageData);
        Assert.Empty(second.NicIdentifiers);
    }

    [Fact]
    public void MessageModeDefersKeyValueProjectionUntilRequested() {
        var snapshot = new TestEventObject(new SampleRecord(), "testhost", EventReadMode.Message);
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        Assert.Equal("Subject", snapshot.MessageSubject);
        Assert.Null(typeof(EventObject).GetField("_messageData", Flags)!.GetValue(snapshot));
        Assert.Null(typeof(EventObject).GetField("_messageLines", Flags)!.GetValue(snapshot));

        snapshot.MessageSubject = "Override";
        Assert.Equal("Value", snapshot.MessageData["Key"]);
        Assert.Equal("Override", snapshot.MessageSubject);
        Assert.NotNull(typeof(EventObject).GetField("_messageData", Flags)!.GetValue(snapshot));
        Assert.Null(typeof(EventObject).GetField("_messageLines", Flags)!.GetValue(snapshot));
    }

    [Fact]
    public void StructuredDataModeDefersPayloadParsingAndDoesNotFormatMessage() {
        var record = new SampleRecord();

        var snapshot = new TestEventObject(record, "testhost", EventReadMode.StructuredData);
        const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic;

        Assert.Null(typeof(EventObject).GetField("_data", Flags)!.GetValue(snapshot));
        Assert.Null(typeof(EventObject).GetField("_attachments", Flags)!.GetValue(snapshot));
        Assert.False((bool)typeof(EventObject).GetField("_payloadParsed", Flags)!.GetValue(snapshot)!);

        Assert.Equal("StructuredValue", snapshot.Data["Field"]);
        Assert.True((bool)typeof(EventObject).GetField("_payloadParsed", Flags)!.GetValue(snapshot)!);
        Assert.Empty(snapshot.Message);
        Assert.Empty(snapshot.Attachments);
    }

    [Fact]
    public void FullModeDecodesBinaryAttachments() {
        var record = new SampleRecord();

        var snapshot = new TestEventObject(record, "testhost", EventReadMode.Full);

        byte[] attachment = Assert.Single(snapshot.Attachments);
        Assert.Equal(new byte[] { 1, 2, 255 }, attachment);
    }

    [Fact]
    public void StructuredDataAndMessageModePreservesTypedInputsWithoutDecodingAttachments() {
        var record = new SampleRecord();

        var snapshot = new TestEventObject(
            record,
            "testhost",
            EventReadMode.StructuredDataAndMessage);

        Assert.Equal("Subject", snapshot.MessageSubject);
        Assert.Equal("Value", snapshot.MessageData["Key"]);
        Assert.Equal("StructuredValue", snapshot.Data["Field"]);
        Assert.Empty(snapshot.Attachments);
        Assert.Equal(EventReadMode.StructuredDataAndMessage, snapshot.ReadMode);
    }

    private sealed class SampleRecord : TestEventRecord {
        public override string LogName => "System";
        public override string FormatDescription() => "Subject\r\nKey: Value";
        public override string ToXml() => "<Event><EventData><Data Name='Field'>StructuredValue</Data><Data Name='Payload' Type='Binary'>0102FF</Data></EventData></Event>";
    }
}

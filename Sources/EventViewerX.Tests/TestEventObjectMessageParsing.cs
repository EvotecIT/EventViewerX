using System;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventObjectMessageParsing
{
    [Fact]
    public void ParseMessage_UsesFirstColonOnlyAndCaseInsensitiveKeys()
    {
        var message = "Subject line\r\nKey: value:with:colon\r\nAnother: entry";
        var record = new MessageRecord(message: message);

        var eo = new TestEventObject(record, "localhost");

        Assert.Equal("Subject line", eo.MessageSubject);
        Assert.Equal("value:with:colon", eo.MessageData["key"]);
        Assert.Equal("entry", eo.MessageData["ANOTHER"]);
    }

    [Fact]
    public void TryGetMessageLine_SupportsNegativeIndexesAndTrimming()
    {
        var message = "first\r\n second \r\nthird";
        var record = new MessageRecord(message: message);
        var eo = new TestEventObject(record, "localhost");

        Assert.True(eo.TryGetMessageLine(1, out var second));
        Assert.Equal("second", second);

        Assert.True(eo.TryGetMessageLine(-1, out var last));
        Assert.Equal("third", last);

        Assert.False(eo.TryGetMessageLine(99, out _));
        Assert.Equal(string.Empty, eo.GetMessageLineOrEmpty(99));
    }

    private sealed class MessageRecord : TestEventRecord
    {
        private readonly string _message;

        public MessageRecord(string message) => _message = message;

        public override string FormatDescription() => _message;
    }
}

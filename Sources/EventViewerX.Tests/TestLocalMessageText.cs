using System;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public class TestLocalMessageText {
    [Theory]
    [InlineData("Same text.", "Same text.", true)]
    [InlineData("Type:\tDefault (1)\r\nLabel:\tLow", "Type:\t%%1936\r\nLabel:\tLow", true)]
    [InlineData("A: Read, B: Write", "A: %%1537, B: %%1538", true)]
    [InlineData("Usage 100%% done", "Usage 100%% done", true)]
    [InlineData("Id: 1b2c", "Id: 0x1b2c", false)]
    [InlineData("Same text. ", "Same text.", false)]
    [InlineData("Same", "Same text.", false)]
    [InlineData("Type:\tDefault\r\nLabel:\tHigh", "Type:\t%%1936\r\nLabel:\tLow", false)]
    [InlineData("Type:\t\r\nLabel:\tLow", "Type:\t%%1936\r\nLabel:\tLow", false)]
    [InlineData("Type:\tDefault\r\nNew line\r\nLabel", "Type:\t%%1936\r\nLabel", false)]
    public void OnlyNamedCodesMayDifferFromTheRemoteMessage(string local, string remote, bool expected) =>
        Assert.Equal(expected, WindowsEventLocalMessageText.Matches(local, remote));

    [Theory]
    [InlineData("", false)]
    [InlineData("Cab Guid: %23", false)]
    [InlineData("Type: %%1936", false)]
    [InlineData("100% done, 5%", true)]
    public void AMessageWithoutTextOrWithAnUnfilledInsertIsNotUsed(string message, bool expected) =>
        Assert.Equal(expected, WindowsEventLocalMessageText.IsComplete(message));

    [Fact]
    public void AKindIsWrittenLocallyAfterThreeMatchesUntilAComparisonDiffers() {
        var text = new WindowsEventLocalMessageText();
        NativeEventMetadata started = Event(4688, 2);
        for (int match = 0; match < 3; match++) {
            Assert.True(text.NeedsComparison(started));
            Assert.True(text.Compare(started, "Started", "Started"));
        }
        Assert.True(text.NeedsComparison(Event(4688, 1)));

        int written = 0;
        while (!text.NeedsComparison(started)) {
            Assert.True(++written < 1000, "The kind is never compared again.");
        }
        Assert.True(written > 200);
        Assert.False(text.Compare(started, "Started", "Started now"));
        Assert.False(text.MayUse(started));
        Assert.True(text.MayUse(Event(4688, 1)));
    }

    [Fact]
    public void QueryPlansKeepTheOption() {
        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(new EventQueryDefinition {
            LogNames = new[] { "System", "Application" },
            Options = new EventLogQueryOptions { RemoteMessageText = true }
        });
        Assert.True(batch.ChannelQueries.Count + batch.StructuredQueries.Count > 0);
        Assert.All(batch.ChannelQueries, query => Assert.True(query.RemoteMessageText));
        Assert.All(batch.StructuredQueries, query => Assert.True(query.RemoteMessageText));
    }

    [Theory]
    [InlineData(null, EventReadMode.Message, false)]
    [InlineData("server.example.test", EventReadMode.RawXml, false)]
    [InlineData("server.example.test", EventReadMode.Message, true)]
    public void OnlyRemoteQueriesWithMessagesMustAgreeOnTheOptionToBeCombined(string? machine, EventReadMode mode, bool refused) {
        var query = EventLogBatchQuery.ForChannels(new[] { true, false }.Select(remote =>
            new EventLogChannelQuery(remote ? "System" : "Application") { MachineName = machine, ReadMode = mode, RemoteMessageText = remote }));
        Exception? error = Record.Exception(() => EventLogBatchConsolidator.Consolidate(query));
        Assert.Equal(refused, error is ArgumentException);
        Assert.True(refused || error == null, error?.Message);
    }

    private static NativeEventMetadata Event(int id, byte version) =>
        new("Provider", null, id, null, null, null, null, null, DateTime.UtcNow, 1, null, null, null, null, "Security", "server.example.test", null, version);
}

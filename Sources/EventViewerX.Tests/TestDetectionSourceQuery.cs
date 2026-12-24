#if NET10_0
using EventViewerX.Cli;
using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestDetectionSourceQuery {
    private static readonly DateTime Time = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    [Theory]
    [InlineData(false, 0)]
    [InlineData(false, 700)]
    [InlineData(true, 0)]
    [InlineData(true, 700)]
    public void FilterWithManyEventIdsReturnsEachEventOnceAndInFileOrder(bool isPortable, int maximumEvents) {
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "Active Directory Web Services.evtx"));
        ISavedEventReader? reader = isPortable ? new EvtxSavedEventReader() : null;
        // One Windows filter holds 22 conditions. These IDs need four, and 1000 is in the first and the last of them.
        int[] eventIds = [1000, .. Enumerable.Range(20_000, 30), 1200, .. Enumerable.Range(20_030, 30), 1004, 1000];
        IEnumerable<long?> expected = EventLogEngine.ReadFile(new EventLogFileQuery(path) { Oldest = true })
            .Where(source => eventIds.Contains(source.Id)).Select(static source => source.RecordId);

        long?[] actual = EventLogBatchEngine.Read(DetectionSourceQuery.ForFile(
                path, reader, diagnosticHandler: null, new EventFilter { EventIds = eventIds }, maximumEvents))
            .Select(static source => source.RecordId).ToArray();

        Assert.Equal(maximumEvents == 0 ? expected : expected.Take(maximumEvents), actual);
        Assert.True(actual.Length >= 700);
    }

    [Fact]
    public void LargeFilterForALogIsOneQueryWithValidFilters() {
        EventLogBatchQuery query = DetectionSourceQuery.ForLog("Application", machineName: null, isCollector: false,
            new EventFilter { EventIds = Enumerable.Range(1, 87).ToArray() }, maximumEvents: 5);

        Assert.Equal(5, query.MaxEvents);
        Assert.True(EventLogBatchEngine.Read(query).Count() <= 5);
        string xml = Assert.Single(query.StructuredQueries).QueryXml;
        Assert.All(Enumerable.Range(1, 87), id => Assert.Contains($"EventID={id})", xml, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Security", 4624, true)]
    [InlineData("Security", 9999, false)]
    [InlineData("System", 4624, false)]
    public void CollectorReturnsMatchingEventsOfTheRequestedLog(string originalLogName, int eventId, bool isMatch) {
        EventLogBatchQuery query = DetectionSourceQuery.ForLog("Security", machineName: null, isCollector: true,
            new EventFilter { EventIds = [4624, .. Enumerable.Range(1, 30)] }, maximumEvents: 0);

        EventLogChannelQuery channel = Assert.Single(query.ChannelQueries);
        Assert.Equal("ForwardedEvents", channel.LogName);
        Assert.Equal("*", channel.XPath);
        Assert.Equal(isMatch, channel.ManagedPredicate!(CreateForwardedEvent(originalLogName, eventId, Time)));
    }

    [Theory]
    [InlineData("Security", true)]
    [InlineData("ForwardedEvents", false)]
    public void TimeLimitsFindForwardedEventsThatArriveOutOfOrder(string logName, bool isCollector) {
        EventLogChannelQuery channel = Assert.Single(DetectionSourceQuery.ForLog(logName, machineName: null, isCollector,
            new EventFilter { StartTime = Time.AddHours(-1), EndTime = Time.AddHours(1) }, maximumEvents: 0).ChannelQueries);
        int[] hoursInArrivalOrder = [0, 2, -2, 1, 3, -1];

        // With these limits the reader stops at the first event after the end, here the second one.
        Assert.Null(channel.ManagedStartTimeUtc);
        Assert.Null(channel.ManagedEndTimeUtc);
        Assert.Equal([0, 1, -1], hoursInArrivalOrder.Where(hours =>
            channel.ManagedPredicate!(CreateForwardedEvent("Security", 4624, Time.AddHours(hours)))));
    }

    private static EventObject CreateForwardedEvent(string originalLogName, int eventId, DateTime timeUtc) => new SavedEventRecord {
        ProviderName = "Provider", Channel = originalLogName, EventId = eventId, RecordId = 1, Computer = "SOURCE01",
        TimeCreatedUtc = timeUtc
    }.ToEventObject("forwarded.evtx", EventReadMode.Metadata);
}
#endif

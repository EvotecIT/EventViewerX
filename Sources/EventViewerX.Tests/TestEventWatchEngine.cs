using System.Collections.Concurrent;
using System.ComponentModel;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventWatchEngine {
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    [Fact]
    public async Task EveryLogIsWatchedOnItsOwnAndALostOneLeavesTheOthers() {
        // Windows refuses a whole query list when one of its logs can't be opened.
        EventLogBatchQuery query = EventLogBatchConsolidator.Consolidate(EventLogBatchQuery.ForChannels(new[] {
            new EventLogChannelQuery("System") { XPath = "*[System[EventID=1]]" },
            new EventLogChannelQuery("System") { XPath = "*[System[EventID=2]]" },
            new EventLogChannelQuery("Security")
        }));
        Assert.Single(query.StructuredQueries);
        query.MaxEvents = 1;
        var logs = new FakeLogs { Refused = "Security" };
        logs.Started += log => { if (log.Query.LogName == "System") { log.Received(Event(2)); } };

        List<EventObject> events = await Read(EventWatchEngine.WatchAsync(query, new EventWatchOptions { FailureHandler = static _ => { } }, logs.Subscribe, Timeout()));

        Assert.Equal(2, Assert.Single(events).Id);
        FakeLog system = Assert.Single(logs.Open);
        Assert.Contains("EventID=1", system.Query.XPath);
        Assert.Contains("EventID=2", system.Query.XPath);
        Assert.Equal(EventLogSubscriptionStart.Future, system.Query.Start);
        Assert.True(system.Disposed);
    }

    [Fact]
    public async Task TheStreamEndsWhenNoLogIsLeft() {
        var logs = new FakeLogs();
        var lost = new ConcurrentQueue<EventLogSubscriptionFailure>();
        logs.Started += log => {
            log.Received(Event(1));
            log.Failed(new EventLogSubscriptionFailure(log.Query.LogName, null, new Win32Exception(1722), terminal: true));
        };

        List<EventObject> events = await Read(EventWatchEngine.WatchAsync(Channels("System", "Application"), new EventWatchOptions { FailureHandler = lost.Enqueue }, logs.Subscribe, Timeout()));

        Assert.Equal(2, events.Count);
        Assert.Equal(new[] { "Application", "System" }, lost.Select(static failure => failure.LogName).OrderBy(static name => name));
    }

    [Fact]
    public async Task WithoutAFailureHandlerTheFirstLostLogEndsTheStream() {
        var logs = new FakeLogs { Refused = "Security" };

        await Assert.ThrowsAsync<Win32Exception>(() => Read(EventWatchEngine.WatchAsync(Channels("System", "Security"), null, logs.Subscribe, Timeout())));
        Assert.All(logs.Open, static log => Assert.True(log.Disposed));
    }

    [Fact]
    public async Task ASlowReaderGetsEveryEvent() {
        const int count = 1000;
        var logs = new FakeLogs();
        logs.Started += log => Task.Factory.StartNew(() => {
            for (int id = 1; id <= count; id++) { log.Received(Event(id)); }
        }, TaskCreationOptions.LongRunning);
        EventLogBatchQuery query = Channels("System");
        query.MaxEvents = count;

        List<EventObject> events = await Read(EventWatchEngine.WatchAsync(query, null, logs.Subscribe, Timeout()));

        Assert.Equal(Enumerable.Range(1, count), events.Select(static item => item.Id));
    }

    [Fact]
    public async Task ATypedWatchReturnsWhatIsAlreadyThereAndStopsAtItsLimit() {
        if (!OperatingSystem.IsWindows()) { return; }
        EventObject newest = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxEvents = 1 }).Single();
        var definition = new EventDefinition {
            Name = "Newest",
            Sources = new[] { new EventDefinitionSource { LogName = "System", EventIds = new[] { newest.Id } } },
            Fields = new[] { new EventDefinitionField { Name = "Computer", Source = EventFieldSource.Metadata, SourceName = nameof(EventObject.ComputerName) } }
        };
        var query = new EventDefinitionQuery(definition) { StartTime = newest.TimeCreated.AddMinutes(-1), MaxEvents = 1 };

        // No further event has to arrive before the stream ends.
        var records = new List<CustomEventRecord>();
        await foreach (CustomEventRecord record in EventWatchEngine.WatchAsync(query, null, Timeout())) { records.Add(record); }

        Assert.Equal(newest.Id, Assert.Single(records).SourceEvent.Id);
    }

    [Fact]
    public async Task FilesAndEndTimesAreRefused() {
        await Assert.ThrowsAsync<ArgumentException>(() => Read(EventWatchEngine.WatchAsync(EventLogBatchQuery.ForFiles(new[] { new EventLogFileQuery("saved.evtx") }))));
        Assert.Throws<ArgumentException>(() => EventWatchEngine.WatchAsync(new EventTypeQuery(new[] { EventType.OSStartup }) { EndTime = DateTime.Now }));
    }

    private static CancellationToken Timeout() => new CancellationTokenSource(Limit).Token;

    private static EventLogBatchQuery Channels(params string[] names) => EventLogBatchQuery.ForChannels(names.Select(static name => new EventLogChannelQuery(name)));

    private static async Task<List<EventObject>> Read(IAsyncEnumerable<EventObject> events) {
        var read = new List<EventObject>();
        await foreach (EventObject item in events) { read.Add(item); }
        return read;
    }

    private static EventObject Event(int id) => new SavedEventRecord {
        ProviderName = "Example", Channel = "System", EventId = id, RecordId = id, Computer = "DC01",
        TimeCreatedUtc = new DateTime(2026, 8, 16, 10, 0, 0, DateTimeKind.Utc)
    }.ToEventObject("System", EventReadMode.Metadata);

    private sealed class FakeLogs {
        internal string? Refused { get; init; }
        internal ConcurrentQueue<FakeLog> Open { get; } = new();
        internal event Action<FakeLog>? Started;

        internal IDisposable Subscribe(EventLogSubscriptionQuery query, Action<EventObject> received, Action<EventLogSubscriptionFailure> failed, CancellationToken cancellationToken) {
            if (query.LogName == Refused) { throw new Win32Exception(5); }
            var log = new FakeLog(query, received, failed);
            Open.Enqueue(log);
            Started?.Invoke(log);
            return log;
        }
    }

    private sealed record FakeLog(EventLogSubscriptionQuery Query, Action<EventObject> Received, Action<EventLogSubscriptionFailure> Failed) : IDisposable {
        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}

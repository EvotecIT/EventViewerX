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
    public async Task AQueryOverSeveralLogsIsSplitWithItsSuppressions() {
        const string xml = """
            <QueryList><Query Id="0" Path="System">
              <Select>*[System[Level=2]]</Select><Select Path="Security">*</Select>
              <Suppress>*[System[EventID=10]]</Suppress><Suppress Path="Security">*[System[EventID=20]]</Suppress>
            </Query></QueryList>
            """;
        var logs = new FakeLogs { Refused = "Security" };
        logs.Started += log => log.Received(Event(1));
        EventLogBatchQuery query = EventLogBatchQuery.ForStructured(new[] { new EventLogStructuredQuery(xml) });
        query.MaxEvents = 1;

        Assert.Single(await Read(EventWatchEngine.WatchAsync(query, new EventWatchOptions { FailureHandler = static _ => { } }, logs.Subscribe, Timeout())));

        FakeLog system = Assert.Single(logs.Open);
        Assert.Contains("Level=2", system.Query.XPath);
        Assert.Contains("EventID=10", system.Query.XPath);
        Assert.DoesNotContain("Security", system.Query.XPath);
        Assert.DoesNotContain("EventID=20", system.Query.XPath);
    }

    [Fact]
    public async Task AScanLimitCountsEventsThatTheFilterDrops() {
        bool reached = false;
        EventLogBatchQuery query = Channels("ForwardedEvents");
        EventLogChannelQuery channel = query.ChannelQueries.Single();
        channel.ManagedPredicate = static item => item.Id == 2;
        channel.ManagedMaxEventsScanned = 1;
        channel.ManagedScanLimitReached = () => reached = true;
        var logs = new FakeLogs();
        // The stream ends with the first event. It doesn't wait for another one.
        logs.Started += log => log.Received(Event(1));

        IAsyncEnumerable<EventObject> watch = EventWatchEngine.WatchAsync(query, null, logs.Subscribe, Timeout());
        Assert.Empty(await Read(watch));
        Assert.True(reached);

        // Reading the same watch again starts counting again.
        reached = false;
        Assert.Empty(await Read(watch));
        Assert.True(reached);
    }

    [Fact]
    public async Task ALogIsReleasedAtItsScanLimitWhileTheOthersAreStillWatched() {
        EventLogBatchQuery query = Channels("ForwardedEvents", "System");
        query.ChannelQueries.Single(static channel => channel.LogName == "ForwardedEvents").ManagedMaxEventsScanned = 1;
        var logs = new FakeLogs();
        FakeLog Log(string name) {
            Assert.True(SpinWait.SpinUntil(() => logs.Open.Any(log => log.Query.LogName == name), TimeSpan.FromSeconds(10)));
            return logs.Open.Single(log => log.Query.LogName == name);
        }

        await using IAsyncEnumerator<EventObject> watch = EventWatchEngine.WatchAsync(query, null, logs.Subscribe, Timeout()).GetAsyncEnumerator();
        ValueTask<bool> next = watch.MoveNextAsync();
        FakeLog forwarded = Log("ForwardedEvents");
        FakeLog system = Log("System");
        forwarded.Received(Event(1));
        Assert.True(await next);
        Assert.True(SpinWait.SpinUntil(() => forwarded.Disposed, TimeSpan.FromSeconds(10)));

        Assert.False(system.Disposed);
        system.Received(Event(2));
        Assert.True(await watch.MoveNextAsync());
        Assert.Equal(2, watch.Current.Id);
    }

    [Fact]
    public async Task AWatchCanEndWhileALogReachesItsScanLimit() {
        EventLogBatchQuery query = Channels("System");
        query.MaxEvents = 1;
        query.ChannelQueries.Single().ManagedMaxEventsScanned = 1;
        // Like a real subscription, this one waits for its handler when it is disposed.
        IDisposable Subscribe(EventLogSubscriptionQuery _, Action<EventObject> received, Action<EventLogSubscriptionFailure> failed, CancellationToken stop) {
            Task handler = Task.Run(() => received(Event(1)));
            return new WaitsForHandler(handler);
        }

        for (int round = 0; round < 200; round++) {
            await Read(EventWatchEngine.WatchAsync(query, null, Subscribe, Timeout())).WaitAsync(TimeSpan.FromSeconds(10));
        }
    }

    [Fact]
    public async Task AnEventThatMatchesAnOldAndANewWatchOfALogIsReturnedOnce() {
        EventWatchEngine.Plan plan = (_, _) => Channels("System");
        var logs = new FakeLogs();
        logs.Started += log => log.Received(Event(1));

        await using IAsyncEnumerator<EventObject> watch = EventWatchEngine.WatchAsync(
            new[] { (plan, true), (plan, false) }, new EventWatchOptions(), 2, Timeout(), logs.Subscribe).GetAsyncEnumerator();
        Assert.True(await watch.MoveNextAsync());
        Assert.True(SpinWait.SpinUntil(() => logs.Open.Count == 2, TimeSpan.FromSeconds(10)));
        logs.Open.First().Received(Event(2));

        Assert.True(await watch.MoveNextAsync());
        Assert.Equal(2, watch.Current.Id);

        // Forwarded events keep the record ID of their own computer and log.
        logs.Open.First().Received(Event(2, "DC02"));
        logs.Open.First().Received(Event(2, "DC02", "Security"));
        Assert.True(await watch.MoveNextAsync());
        Assert.Equal("DC02", watch.Current.ComputerName);
        Assert.True(await watch.MoveNextAsync());
        Assert.Equal("Security", watch.Current.OriginalLogName);
    }

    [Fact]
    public async Task ALongReplayOfOldEventsDoesNotRepeatANewEvent() {
        const int Replayed = 100_001;
        EventWatchEngine.Plan plan = (_, _) => Channels("System");
        var logs = new FakeLogs();

        await using IAsyncEnumerator<EventObject> watch = EventWatchEngine.WatchAsync(
            new[] { (plan, true), (plan, false) }, new EventWatchOptions(), 2, Timeout(), logs.Subscribe).GetAsyncEnumerator();
        ValueTask<bool> first = watch.MoveNextAsync();
        Assert.True(SpinWait.SpinUntil(() => logs.Open.Count == 2, TimeSpan.FromSeconds(10)));
        DateTime now = DateTime.UtcNow;
        Task delivery = Task.Run(() => {
            logs.Open.First().Received(Event(1, time: now));
            for (int id = 2; id < Replayed + 2; id++) { logs.Open.Last().Received(Event(id)); }
            logs.Open.Last().Received(Event(1, time: now));
            logs.Open.Last().Received(Event(Replayed + 2));
        });

        Assert.True(await first);
        int repeated = 0;
        while (await watch.MoveNextAsync() && watch.Current.RecordId != Replayed + 2) { repeated += watch.Current.RecordId == 1 ? 1 : 0; }
        await delivery;
        Assert.Equal(0, repeated);
    }

    [Fact]
    public async Task ADefinitionWatchEndsWithItsLastCandidateEvenWhenThatIsDropped() {
        if (!OperatingSystem.IsWindows()) { return; }
        EventObject newest = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxEvents = 1 }).Single();
        var definition = new EventDefinition {
            Name = "Dropped",
            Sources = new[] { new EventDefinitionSource { LogName = "System", EventIds = new[] { newest.Id } } }
        };
        int seen = 0;
        var query = new EventDefinitionQuery(definition) { TimePeriod = TimePeriod.Everything, MaxCandidates = 1, ResultPredicate = _ => { seen++; return false; } };

        await foreach (CustomEventRecord record in EventWatchEngine.WatchAsync(query, null, Timeout())) { Assert.Fail("The filter drops every event."); }

        Assert.Equal(1, seen);
    }

    [Fact]
    public async Task ForwardedEventsAreNeverFilteredByWindows() {
        // A filtered query can stop the Event Log service of some Windows Server 2025 builds.
        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(new EventQueryDefinition {
            LogNames = new[] { "ForwardedEvents", "System" },
            Filter = new EventFilter { EventIds = new[] { 1, 2 } },
            Suppress = new EventFilter { EventIds = new[] { 2 } }
        });
        var logs = new FakeLogs();
        logs.Started += log => {
            if (log.Query.LogName == "ForwardedEvents") { foreach (int id in new[] { 3, 2, 1 }) { log.Received(Event(id)); } }
        };
        batch.MaxEvents = 1;

        Assert.Equal(1, Assert.Single(await Read(EventWatchEngine.WatchAsync(batch, null, logs.Subscribe, Timeout()))).Id);
        Assert.Equal("*", logs.Open.Single(static log => log.Query.LogName == "ForwardedEvents").Query.XPath);

        foreach (string clause in new[] {
            "<Query><Select Path='ForwardedEvents'>*[System[EventID=1]]</Select></Query>",
            "<Query Path='ForwardedEvents'><Select Path=''>*[System[EventID=1]]</Select></Query>"
        }) {
            var filtered = EventLogBatchQuery.ForStructured(new[] { new EventLogStructuredQuery($"<QueryList>{clause}</QueryList>") });
            await Assert.ThrowsAsync<ArgumentException>(() => Read(EventWatchEngine.WatchAsync(filtered, null, logs.Subscribe, Timeout())));
        }
    }

    [Fact]
    public async Task AComputerIsWatchedWhileAnotherIsStillAskedForItsLogs() {
        using var answered = new ManualResetEventSlim();
        var logs = new FakeLogs();
        logs.Started += log => log.Received(Event(1));
        var plans = new EventWatchEngine.Plan[] {
            (_, stop) => { answered.Wait(stop); return null; },
            (_, _) => Channels("System")
        };

        await foreach (EventObject item in EventWatchEngine.WatchAsync(plans, new EventWatchOptions(), 8, Timeout(), logs.Subscribe)) {
            Assert.False(answered.IsSet);
            Assert.Equal(1, item.Id);
            break;
        }
        Assert.Single(logs.Open);
    }

    [Fact]
    public async Task APeriodWithoutAStartReturnsWhatIsAlreadyThere() {
        if (!OperatingSystem.IsWindows()) { return; }
        EventObject newest = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxEvents = 1 }).Single();
        var definition = new EventDefinition {
            Name = "Everything",
            Sources = new[] { new EventDefinitionSource { LogName = "System", EventIds = new[] { newest.Id } } }
        };
        var query = new EventDefinitionQuery(definition) { TimePeriod = TimePeriod.Everything, MaxEvents = 1 };

        var records = new List<CustomEventRecord>();
        await foreach (CustomEventRecord record in EventWatchEngine.WatchAsync(query, null, Timeout())) { records.Add(record); }

        Assert.InRange(Assert.Single(records).SourceEvent.RecordId!.Value, 1, newest.RecordId!.Value);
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

        EventLogBatchQuery ended = Channels("ForwardedEvents");
        ended.ChannelQueries.Single().ManagedEndTimeUtc = DateTime.UtcNow;
        Assert.Throws<ArgumentException>(() => EventWatchEngine.WatchAsync(ended));
    }

    [Fact]
    public void ALimitOfOneLogIsRefusedUnlessTheWholeWatchEndsFirst() {
        EventLogBatchQuery query = Channels("System", "Application");
        EventLogChannelQuery channel = query.ChannelQueries.First();
        channel.MaxEvents = 5;
        Assert.Throws<ArgumentException>(() => EventWatchEngine.WatchAsync(query));
        query.MaxEvents = 5;
        Assert.NotNull(EventWatchEngine.WatchAsync(query));
        channel.MaxEvents = 0;
        query.MaxEvents = -1;
        Assert.Throws<ArgumentOutOfRangeException>(() => EventWatchEngine.WatchAsync(query));
    }

    private static CancellationToken Timeout() => new CancellationTokenSource(Limit).Token;

    private static EventLogBatchQuery Channels(params string[] names) => EventLogBatchQuery.ForChannels(names.Select(static name => new EventLogChannelQuery(name)));

    private static async Task<List<EventObject>> Read(IAsyncEnumerable<EventObject> events) {
        var read = new List<EventObject>();
        await foreach (EventObject item in events) { read.Add(item); }
        return read;
    }

    private static EventObject Event(int id, string computer = "DC01", string log = "System", DateTime? time = null) => new SavedEventRecord {
        ProviderName = "Example", Channel = log, EventId = id, RecordId = id, Computer = computer,
        TimeCreatedUtc = time ?? new DateTime(2026, 8, 16, 10, 0, 0, DateTimeKind.Utc)
    }.ToEventObject("System", EventReadMode.Metadata);

    private sealed class WaitsForHandler(Task handler) : IDisposable {
        public void Dispose() => handler.Wait();
    }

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

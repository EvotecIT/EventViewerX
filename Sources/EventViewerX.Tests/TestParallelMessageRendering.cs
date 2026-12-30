using System.Collections;
using System.Text;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestParallelMessageRendering {
    private static string LogPath(string name) => Path.GetFullPath(Path.Combine(
        "..", "..", "..", "..", "..", "Tests", "Logs", name));

    [Theory]
    [InlineData(EventReadMode.Message, true)]
    [InlineData(EventReadMode.Message, false)]
    [InlineData(EventReadMode.StructuredDataAndMessage, true)]
    [InlineData(EventReadMode.Full, false)]
    public void SeveralThreadsReturnTheSameEventsAsOne(EventReadMode readMode, bool oldest) {
        string[] one = Read(1).Select(Describe).ToArray();
        string[] several = Read(8).Select(Describe).ToArray();

        Assert.True(one.Length > 2 * WindowsEventHandleEnumerator.BatchSize);
        Assert.Equal(one, several);

        IEnumerable<EventObject> Read(int threads) => EventLogEngine.ReadFile(
            new EventLogFileQuery(LogPath("NamedFilterExamples.evtx")) {
                ReadMode = readMode,
                Oldest = oldest,
                IncludeBookmark = true,
                MaxConcurrency = threads
            });
    }

    [Theory]
    [InlineData(1)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(130)]
    public void ALimitReturnsTheFirstEvents(int maxEvents) {
        long?[] all = Read(0, 1);

        Assert.Equal(all.Take(maxEvents), Read(maxEvents, 8));

        static long?[] Read(long limit, int threads) => EventLogEngine.ReadFile(
                new EventLogFileQuery(LogPath("NamedFilterExamples.evtx")) {
                    Oldest = true,
                    MaxEvents = limit,
                    MaxConcurrency = threads
                })
            .Select(static item => item.RecordId)
            .ToArray();
    }

    [Fact]
    public void ANameThatComesBackForAnotherNumberIsReadAgain() {
        // Windows repeats the first name of a handle for every later number.
        using var provider = new WindowsEventProviderHandles(new WindowsEventNativeMethods.EventHandle(), 0, "en-US");
        int again = 0;
        string Name(bool isTask, long value, string? own) => provider.GetName(isTask, value, () => "Task completed", () => { again++; return own; });

        Assert.Equal("Task completed", Name(true, 102, "Task completed"));
        Assert.Equal("Action started", Name(true, 200, "Action started"));
        Assert.Equal("Action started", Name(true, 200, "not read"));
        Assert.Equal(string.Empty, Name(true, 103, string.Empty));
        Assert.Equal("Task completed", Name(true, 104, null));
        Assert.Equal("Task completed", Name(false, 200, "not read"));
        Assert.Equal(3, again);
    }

    [Fact]
    public void ABookmarkFromALaterBatchResumesAfterItsEvent() {
        EventObject[] all = Read(null).ToArray();

        Assert.Equal(
            all.Skip(101).Select(Describe),
            Read(all[100].BookmarkXml).Select(Describe));

        static IEnumerable<EventObject> Read(string? bookmark) => EventLogEngine.ReadFile(
            new EventLogFileQuery(LogPath("NamedFilterExamples.evtx")) {
                Oldest = true,
                IncludeBookmark = true,
                BookmarkXml = bookmark
            });
    }

    [Fact]
    public void ASubscriptionDeliversEventsInOrderWithTheMessagesOfARead() {
        EventObject[] read = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") {
            Oldest = true, MaxEvents = 300, MaxConcurrency = 1, ReadMode = EventReadMode.StructuredDataAndMessage
        }).ToArray();
        var watched = new List<EventObject>();
        using var enough = new ManualResetEventSlim();
        using (new EventLogSubscription(new EventLogSubscriptionQuery("System") {
            Start = EventLogSubscriptionStart.Oldest, ReadMode = EventReadMode.StructuredDataAndMessage
        }, item => {
            if (watched.Count < read.Length) { watched.Add(item); }
            if (watched.Count == read.Length) { enough.Set(); }
        })) {
            Assert.True(enough.Wait(TimeSpan.FromSeconds(30)));
        }

        Assert.True(read.Length > WindowsEventHandleEnumerator.BatchSize);
        Assert.Equal(watched.Select(static item => item.RecordId).OrderBy(static id => id), watched.Select(static item => item.RecordId));
        // The log may drop its oldest events between both reads.
        Dictionary<long, string> messages = watched.ToDictionary(static item => item.RecordId!.Value, static item => item.Message);
        EventObject[] both = read.Where(item => messages.ContainsKey(item.RecordId!.Value)).ToArray();
        Assert.NotEmpty(both);
        Assert.All(both, item => Assert.Equal(item.Message, messages[item.RecordId!.Value]));
    }

    [Fact]
    public void ASubscriptionThatFailsWithinABatchDeliversTheEarlierEventsReportsItAndStops() {
        int seen = 0;
        int delivered = 0;
        int deliveredBeforeFailure = -1;
        using var failed = new ManualResetEventSlim();
        EventLogSubscriptionFailure? failure = null;
        using (new EventLogSubscription(new EventLogSubscriptionQuery("System") {
            Start = EventLogSubscriptionStart.Oldest,
            ManagedPredicate = _ => ++seen < 10 ? true : throw new InvalidDataException("event 10")
        }, _ => { Thread.Sleep(10); delivered++; }, reported => { failure = reported; deliveredBeforeFailure = delivered; failed.Set(); })) {
            Assert.True(failed.Wait(TimeSpan.FromSeconds(30)));
        }

        Assert.True(failure!.Terminal);
        Assert.Equal("event 10", failure.Exception.Message);
        Assert.Equal(10, seen);
        Assert.Equal(9, deliveredBeforeFailure);
    }

    [Fact]
    public void CancellationStopsWithinABatch() {
        using var cancellation = new CancellationTokenSource();
        using IEnumerator<EventObject> events = EventLogEngine.ReadFile(
                new EventLogFileQuery(LogPath("NamedFilterExamples.evtx")),
                cancellation.Token)
            .GetEnumerator();
        for (int index = 0; index < 70; index++) {
            Assert.True(events.MoveNext());
        }

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => events.MoveNext());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(65)]
    public void ConcurrencyOutsideTheLimitsIsRefused(int threads) {
        string path = LogPath("NamedFilterExamples.evtx");

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EventLogEngine.ReadFile(new EventLogFileQuery(path) { MaxConcurrency = threads }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxConcurrency = threads }));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new EventLogSubscription(new EventLogSubscriptionQuery("System") { MaxConcurrency = threads }, static _ => { }));
    }

    [Fact]
    public void AMergedQueryKeepsTheLowestConcurrency() {
        EventLogBatchQuery merged = EventLogBatchConsolidator.Consolidate(EventLogBatchQuery.ForFiles(new[] {
            new EventLogFileQuery("one.evtx") { XPath = "*[System[EventID=1]]" },
            new EventLogFileQuery("one.evtx") { XPath = "*[System[EventID=2]]", MaxConcurrency = 1 }
        }));

        EventLogStructuredQuery source = Assert.Single(merged.StructuredQueries);
        Assert.Equal(1, source.MaxConcurrency);
        Assert.Equal(1, EventLogQuerySnapshot.Copy(source).MaxConcurrency);
        Assert.Equal(1, WindowsEventRenderingThreads.GetConcurrency(CreateQuery(1)));
        Assert.InRange(WindowsEventRenderingThreads.GetConcurrency(CreateQuery(64)), 1, WindowsEventRenderingThreads.MaximumPerQuery);

        static NativeEventQuery CreateQuery(int threads) => new(
            IntPtr.Zero, "System", "*", WindowsEventNativeMethods.QueryFlags.ChannelPath, "System", maximumConcurrency: threads);
    }

    [Fact]
    public void AFailureIsThrownAfterTheEventsBeforeIt() {
        using var batch = new WindowsEventBatchRenderer<int>(4, static () => new FakeRenderer(static value =>
            value == 38 ? throw new InvalidDataException("event 38") : value));
        batch.Start(Handles(64), 64);

        for (int index = 0; index < 37; index++) {
            Assert.Equal(index + 1, batch.Take(index));
        }
        Assert.Equal("event 38", Assert.Throws<InvalidDataException>(() => batch.Take(37)).Message);
    }

    [Fact]
    public void ABatchKeepsItsOrderWhenEarlyEventsTakeLongest() {
        using var batch = new WindowsEventBatchRenderer<int>(4, static () => new FakeRenderer(static value => {
            Thread.Sleep(value % 8 == 1 ? 5 : 0);
            return value;
        }));
        for (int round = 0; round < 3; round++) {
            int count = 64 - round * 21;
            batch.Start(Handles(count), count);
            Assert.Equal(Enumerable.Range(1, count), Enumerable.Range(0, count).Select(batch.Take).ToArray());
        }
    }

    [Fact]
    public void ManyShortBatchesStayWithinTheThreadLimit() {
        int active = 0;
        int highest = 0;
        using var batch = new WindowsEventBatchRenderer<int>(2, () => new FakeRenderer(value => {
            int now = Interlocked.Increment(ref active);
            int seen;
            while (now > (seen = Volatile.Read(ref highest)) && Interlocked.CompareExchange(ref highest, now, seen) != seen) {
            }
            Thread.SpinWait(200);
            Interlocked.Decrement(ref active);
            return value;
        }));
        for (int round = 0; round < 2000; round++) {
            batch.Start(Handles(16), 16);
            Assert.Equal(Enumerable.Range(1, 16), Enumerable.Range(0, 16).Select(batch.Take).ToArray());
        }
        Assert.InRange(Volatile.Read(ref highest), 1, 2);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void CancellationStopsRenderingTheRestOfABatch(int threads) {
        using var cancellation = new CancellationTokenSource();
        int rendered = 0;
        using (var batch = new WindowsEventBatchRenderer<int>(threads, () => new FakeRenderer(value => {
            Interlocked.Increment(ref rendered);
            if (value == 2) {
                cancellation.Cancel();
            } else if (value > 4) {
                // The other threads are in the middle of an event when the query is cancelled.
                cancellation.Token.WaitHandle.WaitOne();
            }
            return value;
        }), cancellation.Token)) {
            batch.Start(Handles(64), 64);

            Assert.Equal(1, batch.Take(0));
            Assert.Equal(2, batch.Take(1));
            Assert.Throws<OperationCanceledException>(() => batch.Take(2));
        }
        Assert.InRange(rendered, 2, threads + 1);
    }

    [Fact]
    public void StoppingEarlyWaitsForTheOtherThreadsAndReleasesTheirRenderers() {
        int active = 0;
        var renderers = new List<FakeRenderer>();
        var batch = new WindowsEventBatchRenderer<int>(4, () => {
            var renderer = new FakeRenderer(value => {
                Interlocked.Increment(ref active);
                Thread.Sleep(5);
                Interlocked.Decrement(ref active);
                return value;
            });
            lock (renderers) {
                renderers.Add(renderer);
            }
            return renderer;
        });
        batch.Start(Handles(64), 64);
        Assert.Equal(1, batch.Take(0));

        batch.Dispose();

        Assert.Equal(0, Volatile.Read(ref active));
        Assert.All(renderers, static renderer => Assert.True(renderer.Disposed));
    }

    [Fact]
    public void AProviderIsOpenedOnceUntilTheLimitIsReached() {
        using var providers = new WindowsEventSharedProviders(capacity: 1);
        int opened = 0;

        WindowsEventProviderHandles?[] shared = Enumerable.Range(0, 32)
            .AsParallel()
            .WithDegreeOfParallelism(4)
            .Select(_ => providers.GetOrOpen("One", Open))
            .ToArray();

        Assert.Equal(1, opened);
        Assert.All(shared, item => Assert.Same(shared[0], item));
        Assert.Same(shared[0], providers.GetOrOpen("ONE", Open));
        Assert.Null(providers.GetOrOpen("Two", Open));

        WindowsEventProviderHandles Open() {
            Interlocked.Increment(ref opened);
            return new WindowsEventProviderHandles(
                new WindowsEventNativeMethods.EventHandle(), 0, "en-US");
        }
    }

    private static IntPtr[] Handles(int count) =>
        Enumerable.Range(1, count).Select(static value => new IntPtr(value)).ToArray();

    private static string Describe(EventObject item) {
        var text = new StringBuilder();
        foreach (var property in typeof(EventObject).GetProperties().Where(static property => property.Name != nameof(EventObject.Bookmark))) {
            text.Append(property.Name).Append('=');
            Append(property.GetValue(item));
            text.AppendLine();
        }
        return text.ToString();

        void Append(object? value) {
            switch (value) {
                case EventPropertyValue wrapped:
                    Append(wrapped.Value);
                    break;
                case IEnumerable items and not string:
                    foreach (object? element in items) {
                        Append(element);
                        text.Append(';');
                    }
                    break;
                default:
                    text.Append(value);
                    break;
            }
        }
    }

    private sealed class FakeRenderer : IWindowsEventPartRenderer<int> {
        private readonly Func<int, int> _render;

        internal FakeRenderer(Func<int, int> render) {
            _render = render;
        }

        internal bool Disposed { get; private set; }

        public int Render(IntPtr eventHandle) => _render(eventHandle.ToInt32());

        public void Dispose() => Disposed = true;
    }
}

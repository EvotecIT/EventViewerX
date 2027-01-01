using System.Security.Principal;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestForwardedEventsQuerySafety {
    [Fact]
    public void QueryFactoryKeepsCompleteForwardedFilterOutOfNativeXPath() {
        DateTime start = new(2026, 8, 18, 10, 0, 0, DateTimeKind.Utc);
        DateTime end = start.AddHours(1);

        EventLogBatchQuery batch = EventLogQueryFactory.ForChannels(
            new[] { "ForwardedEvents", "System" },
            filter: new EventFilter {
                EventIds = new[] { 4624 },
                StartTime = start,
                EndTime = end
            },
            options: new EventLogQueryOptions {
                MaxEventsScanned = 250
            });

        EventLogChannelQuery forwarded = Assert.Single(batch.ChannelQueries);
        EventLogStructuredQuery system = Assert.Single(batch.StructuredQueries);
        Assert.Equal("ForwardedEvents", forwarded.LogName);
        Assert.Equal("*", forwarded.XPath);
        Assert.DoesNotContain("EventID", forwarded.XPath, StringComparison.Ordinal);
        Assert.DoesNotContain("TimeCreated", forwarded.XPath, StringComparison.Ordinal);
        Assert.NotNull(forwarded.ManagedPredicate);
        Assert.Equal(250, forwarded.ManagedMaxEventsScanned);
        Assert.True(forwarded.ManagedPredicate!(Create(start.AddMinutes(30))));
        Assert.Equal(start, forwarded.ManagedStartTimeUtc);
        Assert.Equal(end, forwarded.ManagedEndTimeUtc);
        Assert.Contains("TimeCreated", system.QueryXml, StringComparison.Ordinal);
        Assert.Null(system.ManagedStartTimeUtc);
        Assert.Null(system.ManagedEndTimeUtc);
    }

    [Fact]
    public void ManagedWindowIsInclusive() {
        DateTime start = new(2026, 8, 18, 10, 0, 0, DateTimeKind.Utc);
        DateTime end = start.AddHours(1);
        EventObject atStart = Create(start);
        EventObject atEnd = Create(end);
        EventObject before = Create(start.AddTicks(-1));
        EventObject after = Create(end.AddTicks(1));

        Assert.True(ForwardedEventsQuerySafety.ShouldInclude(atStart, start, end));
        Assert.True(ForwardedEventsQuerySafety.ShouldInclude(atEnd, start, end));
        Assert.False(ForwardedEventsQuerySafety.ShouldInclude(before, start, end));
        Assert.False(ForwardedEventsQuerySafety.ShouldInclude(after, start, end));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ManagedWindowFindsEventsThatAreOutOfTimeOrder(bool oldest) {
        // Record 1641 of this log is 43 minutes older than the record before it.
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
        DateTime boundary = new(2020, 4, 30, 17, 0, 0, DateTimeKind.Utc);
        EventLogStructuredQuery all = EventLogStructuredQuery.ForFiles(new[] { path }, "*");
        all.Oldest = oldest;
        EventLogStructuredQuery limited = EventLogStructuredQuery.ForFiles(new[] { path }, "*");
        limited.Oldest = oldest;
        if (oldest) {
            limited.ManagedEndTimeUtc = boundary;
        } else {
            limited.ManagedStartTimeUtc = boundary;
        }

        long?[] expected = EventLogEngine.ReadStructured(all)
            .Where(item => oldest
                ? item.TimeCreated.ToUniversalTime() <= boundary
                : item.TimeCreated.ToUniversalTime() >= boundary)
            .Select(static item => item.RecordId)
            .ToArray();

        Assert.Equal(oldest, expected.Contains(1641));
        Assert.Equal(expected, EventLogEngine.ReadStructured(limited).Select(static item => item.RecordId));
    }

    [Fact]
    public void LowLevelNativeFiltersFailBeforeOpeningForwardedEvents() {
        var channel = new EventLogChannelQuery("ForwardedEvents") {
            XPath = "*[System[TimeCreated[@SystemTime>='2026-08-18T10:00:00.0000000Z']]]"
        };
        var structured = EventLogStructuredQuery.ForChannels(
            new[] { "ForwardedEvents" },
            "*[System[EventID=4624]]");

        ArgumentException channelFailure = Assert.Throws<ArgumentException>(
            () => EventLogEngine.ReadChannel(channel).ToArray());
        ArgumentException structuredFailure = Assert.Throws<ArgumentException>(
            () => EventLogEngine.ReadStructured(structured).ToArray());

        Assert.Contains("Windows Server 2025", channelFailure.Message, StringComparison.Ordinal);
        Assert.Contains("Windows Server 2025", structuredFailure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ConsolidatorPreservesForwardedEventsAsSingleChannelQueries() {
        EventLogBatchQuery input = EventLogBatchQuery.ForChannels(
            new[] {
                new EventLogChannelQuery("ForwardedEvents") {
                    XPath = "*[System[EventID=4624]]"
                },
                new EventLogChannelQuery("System") {
                    XPath = "*[System[EventID=7040]]"
                }
            });

        EventLogBatchQuery consolidated = EventLogBatchConsolidator.Consolidate(input);

        Assert.Equal("ForwardedEvents", Assert.Single(consolidated.ChannelQueries).LogName);
        Assert.Contains("System", Assert.Single(consolidated.StructuredQueries).QueryXml);
    }

    [Fact]
    public void OverlappingForwardedFiltersReturnAnEventOnce() {
        DateTime now = DateTime.UtcNow;
        EventLogChannelQuery Query(DateTime? start, params int[] ids) => new("ForwardedEvents") {
            ManagedStartTimeUtc = start,
            ManagedPredicate = ManagedEventFilter.CreatePredicate(new EventFilter { EventIds = ids })
        };

        EventLogChannelQuery merged = Assert.Single(EventLogBatchConsolidator.Consolidate(EventLogBatchQuery.ForChannels(
            new[] { Query(now.AddHours(-1), 1, 2), Query(now.AddHours(-3), 2, 3) })).ChannelQueries);

        bool Accepts(int id, double hours) {
            var item = new TestEventObject(new SyntheticEventRecord(now.AddHours(-hours), "<Event/>", eventId: id), "collector", EventReadMode.StructuredData);
            return ForwardedEventsQuerySafety.ShouldInclude(item, merged.ManagedStartTimeUtc, merged.ManagedEndTimeUtc) && merged.ManagedPredicate!(item);
        }
        Assert.True(Accepts(1, 0.5));
        Assert.True(Accepts(3, 2));
        // Each filter keeps its own times.
        Assert.False(Accepts(1, 2));
        Assert.False(Accepts(4, 0.5));
    }

    [Fact]
    public void MergedForwardedQueriesKeepTheLowestConcurrencyAndUnsupportedFilters() {
        static EventLogChannelQuery Query(int concurrency, string xpath = "*") => new("ForwardedEvents") { MaxConcurrency = concurrency, XPath = xpath };

        IReadOnlyList<EventLogChannelQuery> queries = EventLogBatchConsolidator.Consolidate(EventLogBatchQuery.ForChannels(
            new[] { Query(8), Query(1, ""), Query(8, "*[System[EventID=4624]]") })).ChannelQueries;

        Assert.Equal(new[] { "*", "*[System[EventID=4624]]" }, queries.Select(static query => query.XPath));
        Assert.Equal(1, queries[0].MaxConcurrency);
    }

    [Theory]
    [InlineData(0, 2)]
    [InlineData(5, 2)]
    [InlineData(1, 1)]
    public void ForwardedQueriesWithTheirOwnLimitStaySeparate(long batchLimit, int expected) {
        EventLogBatchQuery batch = EventLogBatchQuery.ForChannels(new[] { 1, 2 }.Select(static id => new EventLogChannelQuery("ForwardedEvents") {
            MaxEvents = 1, ManagedPredicate = item => item.Id == id
        }).ToArray());
        batch.MaxEvents = batchLimit;

        Assert.Equal(expected, EventLogBatchConsolidator.Consolidate(batch).ChannelQueries.Count);
    }

    [Theory]
    [InlineData("0x80073d02", "2147958018", true)]
    [InlineData("2147958018", "0x80073D02", true)]
    [InlineData("0x10", "10", false)]
    [InlineData("0xText", "0xtext", true)]
    public void ManagedFilterComparesNumbersLikeWindows(string recorded, string wanted, bool matches) =>
        Assert.Equal(matches, ManagedEventFilter.CreatePredicate(new EventFilter {
            NamedData = new Dictionary<string, IReadOnlyList<string>> { ["errorCode"] = new[] { wanted } }
        })!(WithData($"<Data Name=\"errorCode\">{recorded}</Data>")));

    [Fact]
    public void ManagedFilterPreservesNativeEventFilterSemantics() {
        var filter = new EventFilter {
            EventIds = new[] { 4624 },
            RecordIds = new long[] { 42 },
            MinimumRecordIdExclusive = 40,
            MaximumRecordIdExclusive = 50,
            ProviderNames = new[] { "TestProvider" },
            Levels = new byte[] { 0 },
            Keywords = new long[] { 0x10 },
            Data = new[] { "alice" },
            NamedData = new Dictionary<string, IReadOnlyList<string>> {
                ["TargetUserName"] = new[] { "alice" }
            },
            ExcludedNamedData = new Dictionary<string, IReadOnlyList<string>> {
                ["IpAddress"] = new[] { "192.0.2.99" }
            },
            ExcludedEventIds = new[] { 4625 }
        };
        Func<EventObject, bool> predicate =
            ManagedEventFilter.CreatePredicate(filter)!;
        EventObject matching = new TestEventObject(
            new SyntheticEventRecord(
                DateTime.UtcNow,
                "<Event><EventData><Data Name=\"TargetUserName\">alice</Data><Data Name=\"IpAddress\">192.0.2.10</Data></EventData></Event>"),
            "collector",
            EventReadMode.StructuredData);

        Assert.True(predicate(matching));

        filter.ExcludedNamedData =
            new Dictionary<string, IReadOnlyList<string>> {
                ["TargetUserName"] = new[] { "alice" }
            };
        Assert.False(ManagedEventFilter.CreatePredicate(filter)!(matching));
    }

    [Theory]
    [InlineData("<Data Name=\"Message\">Code: 7</Data>", false)]
    [InlineData("<Data Name=\"Code\">7</Data>", true)]
    [InlineData("<Data Name=\"Code\">7</Data><Data Name=\"Code\">8</Data>", true)]
    public void ManagedFilterUsesOnlyFieldsThatTheEventHolds(string data, bool matches) {
        EventObject item = WithData(data);
        Assert.Equal(matches, ManagedEventFilter.CreatePredicate(new EventFilter {
            NamedData = new Dictionary<string, IReadOnlyList<string>> { ["Code"] = new[] { "7" } }
        })!(item));
        Assert.Equal(matches, ManagedEventFilter.CreatePredicate(new EventFilter { Data = new[] { "7" } })!(item));
        Assert.Equal(!matches, ManagedEventFilter.CreatePredicate(new EventFilter {
            ExcludedNamedData = new Dictionary<string, IReadOnlyList<string>> { ["Code"] = new[] { "7" } }
        })!(item));
    }

    [Fact]
    public void ManagedFilterReadsProviderNamesAndEmptyValuesLikeWindows() {
        Assert.True(ManagedEventFilter.CreatePredicate(new EventFilter { ProviderNames = new[] { " TestProvider " } })!(WithData("")));

        Func<EventObject, bool> empty = ManagedEventFilter.CreatePredicate(new EventFilter { Data = new[] { string.Empty } })!;
        Assert.True(empty(WithData("<Data></Data>")));
        Assert.False(empty(WithData("<Data>value</Data>")));
    }

    [Theory]
    [InlineData("<EventData><Data>7</Data></EventData>", "NoNameA0", true)]
    [InlineData("<EventData><Binary>7</Binary></EventData>", "Binary", false)]
    [InlineData("<UserData><Change><Code>7</Code></Change></UserData>", "Code", false)]
    public void ManagedFilterComparesTheSameElementsAsWindows(string payload, string name, bool matchesValue) {
        var item = new TestEventObject(new SyntheticEventRecord(DateTime.UtcNow, $"<Event>{payload}</Event>"), "collector", EventReadMode.StructuredData);
        var named = new Dictionary<string, IReadOnlyList<string>> { [name] = new[] { "7" } };

        Assert.False(ManagedEventFilter.CreatePredicate(new EventFilter { NamedData = named })!(item));
        Assert.True(ManagedEventFilter.CreatePredicate(new EventFilter { ExcludedNamedData = named })!(item));
        Assert.Equal(matchesValue, ManagedEventFilter.CreatePredicate(new EventFilter { Data = new[] { "7" } })!(item));
    }

    private static EventObject WithData(string data) => new TestEventObject(
        new SyntheticEventRecord(DateTime.UtcNow, $"<Event><EventData>{data}</EventData></Event>"), "collector", EventReadMode.StructuredData);

    [Fact]
    public void BoundedCheckpointProbeDistinguishesAMissFromAnExhaustiveSearch() {
        EventCheckpointBoundaryProbeResult limited = EventCheckpointBoundaryProbe.Find(
            new[] { Create(DateTime.UtcNow, 500), Create(DateTime.UtcNow, 400), Create(DateTime.UtcNow, 300) },
            checkpoint: 100,
            maximumEvents: 2);
        EventCheckpointBoundaryProbeResult exhausted = EventCheckpointBoundaryProbe.Find(
            new[] { Create(DateTime.UtcNow, 500) },
            checkpoint: 100,
            maximumEvents: 2);
        EventCheckpointBoundaryProbeResult reset = EventCheckpointBoundaryProbe.Find(
            new[] { Create(DateTime.UtcNow, 50), Create(DateTime.UtcNow, 40), Create(DateTime.UtcNow, 30) },
            checkpoint: 100,
            maximumEvents: 2);
        EventCheckpointBoundaryProbeResult found = EventCheckpointBoundaryProbe.Find(
            new[] { Create(DateTime.UtcNow, 500), Create(DateTime.UtcNow, 100) },
            checkpoint: 100,
            maximumEvents: 2);

        Assert.Equal(EventCheckpointBoundaryProbeState.LimitReached, limited.State);
        Assert.Null(limited.BoundaryEvent);
        Assert.Equal(EventCheckpointBoundaryProbeState.ExhaustedWithoutMatch, exhausted.State);
        Assert.Null(exhausted.BoundaryEvent);
        Assert.Equal(EventCheckpointBoundaryProbeState.ExhaustedWithoutMatch, reset.State);
        Assert.Null(reset.BoundaryEvent);
        Assert.Equal(EventCheckpointBoundaryProbeState.Found, found.State);
        Assert.Equal(100, found.BoundaryEvent!.RecordId);
    }

    [Fact]
    public void ForwardedCheckpointFollowsTheArrivalOfAnEventInsteadOfItsRecordId() {
        // Three computers with their own record IDs, newest arrival first.
        EventObject[] newestFirst = { Forwarded(12, 30), Forwarded(900_000, 20), Forwarded(20, 10) };

        EventCheckpointBoundaryProbeResult found = EventCheckpointBoundaryProbe.Find(newestFirst, checkpoint: 20, maximumEvents: 10);
        EventCheckpointBoundaryProbeResult removed = EventCheckpointBoundaryProbe.Find(newestFirst, checkpoint: 900_000, maximumEvents: 10);

        Assert.Equal(900_000, found.BoundaryEvent!.RecordId);
        Assert.Equal(EventCheckpointBoundaryProbeState.ExhaustedWithoutMatch, removed.State);
        Assert.True(EventCheckpointBoundaryIdentity.IsArrival(EventCheckpointBoundaryIdentity.CreateForPosition(found.BoundaryEvent)));
        Assert.False(EventCheckpointBoundaryIdentity.IsArrival(EventCheckpointBoundaryIdentity.Create(found.BoundaryEvent)));
    }

    private static EventObject Forwarded(long recordId, long arrival) => new(
        new NativeEventMetadata("TestProvider", null, 1, null, 4, 0, 0, 0, DateTime.UtcNow, recordId, null, null, 1, 1,
            "Security", "source.example.com", userId: null, version: 0),
        new EventBookmark(EventBookmarkXml.Create("ForwardedEvents", arrival)),
        "collector", "ForwardedEvents");

    private static EventObject Create(DateTime timeCreated, long recordId = 42) {
        return new TestEventObject(
            new SyntheticEventRecord(timeCreated, recordId: recordId),
            "collector",
            EventReadMode.Metadata);
    }

    private sealed class SyntheticEventRecord : TestEventRecord {
        private readonly DateTime _timeCreated;
        private readonly string _xml;
        private readonly long _recordId;
        private readonly int _eventId;

        internal SyntheticEventRecord(
            DateTime timeCreated,
            string xml = "<Event />",
            long recordId = 42,
            int eventId = 4624) {

            _eventId = eventId;

            _timeCreated = timeCreated;
            _xml = xml;
            _recordId = recordId;
        }

        public override string MachineName => "source.ad.evotec.xyz";
        public override int Id => _eventId;
        public override byte? Level => 0;
        public override int? Task => 0;
        public override long? Keywords => 0x10;
        public override DateTime? TimeCreated => _timeCreated;
        public override long? RecordId => _recordId;
        public override string ToXml() => _xml;
    }
}

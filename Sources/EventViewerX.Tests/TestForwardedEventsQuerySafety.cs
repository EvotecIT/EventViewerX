using System.Diagnostics.Eventing.Reader;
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
        EventObject matching = new EventObject(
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
        var item = new EventObject(new SyntheticEventRecord(DateTime.UtcNow, $"<Event>{payload}</Event>"), "collector", EventReadMode.StructuredData);
        var named = new Dictionary<string, IReadOnlyList<string>> { [name] = new[] { "7" } };

        Assert.False(ManagedEventFilter.CreatePredicate(new EventFilter { NamedData = named })!(item));
        Assert.True(ManagedEventFilter.CreatePredicate(new EventFilter { ExcludedNamedData = named })!(item));
        Assert.Equal(matchesValue, ManagedEventFilter.CreatePredicate(new EventFilter { Data = new[] { "7" } })!(item));
    }

    private static EventObject WithData(string data) => new(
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
        return new EventObject(
            new SyntheticEventRecord(timeCreated, recordId: recordId),
            "collector",
            EventReadMode.Metadata);
    }

    private sealed class SyntheticEventRecord : EventRecord {
        private readonly DateTime _timeCreated;
        private readonly string _xml;
        private readonly long _recordId;

        internal SyntheticEventRecord(
            DateTime timeCreated,
            string xml = "<Event />",
            long recordId = 42) {

            _timeCreated = timeCreated;
            _xml = xml;
            _recordId = recordId;
        }

        public override string ProviderName => "TestProvider";
        public override string LogName => "Security";
        public override string MachineName => "source.ad.evotec.xyz";
        public override int Id => 4624;
        public override byte? Level => 0;
        public override int? Task => 0;
        public override long? Keywords => 0x10;
        public override IEnumerable<string> KeywordsDisplayNames => Array.Empty<string>();
        public override short? Opcode => 0;
        public override string OpcodeDisplayName => string.Empty;
        public override string TaskDisplayName => string.Empty;
        public override Guid? ProviderId => null;
        public override Guid? ActivityId => null;
        public override Guid? RelatedActivityId => null;
        public override int? ProcessId => 1;
        public override int? ThreadId => 1;
        public override string LevelDisplayName => "Information";
        public override IList<EventProperty> Properties => Array.Empty<EventProperty>();
        public override DateTime? TimeCreated => _timeCreated;
        public override int? Qualifiers => null;
        public override long? RecordId => _recordId;
        public override byte? Version => 0;
        public override SecurityIdentifier UserId => null!;
        public override EventBookmark Bookmark => null!;
        public override string FormatDescription() => string.Empty;
        public override string FormatDescription(IEnumerable<object> values) => string.Empty;
        public override string ToXml() => _xml;
        protected override void Dispose(bool disposing) { }
    }
}

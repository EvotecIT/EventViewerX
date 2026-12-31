using System;
using System.Collections.Generic;
using System.Runtime.Serialization;
using System.Security.Principal;
using EventViewerX.Reports.Evtx;
using EventViewerX.Reports.Live;
using EventViewerX.Reports.Stats;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventObjectTimeCreated
{
    [Fact]
    public void TimeCreated_NullFallsBackToMinValue()
    {
        var record = new NullTimeEventRecord();
        var eo = new TestEventObject(record, "local", EventReadMode.Metadata);

        Assert.Equal(DateTime.MinValue, eo.TimeCreated);
    }

    [Fact]
    public void MissingTimeDoesNotBecomeAStatisticsExtremum()
    {
        var record = new NullTimeEventRecord();
        var eventObject =
            new TestEventObject(
                record,
                "local",
                EventReadMode.Metadata);
        var builder =
            new EvtxStatsReportBuilder();

        builder.Add(eventObject);

        Assert.Equal(1, builder.Scanned);
        Assert.Null(builder.MinUtc);
        Assert.Null(builder.MaxUtc);
    }

    [Fact]
    public void LiveProjectionPreservesMissingTimeAndRecordId() {
        var eventObject =
            new TestEventObject(
                new NullTimeEventRecord(),
                "local",
                EventReadMode.Metadata);

        LiveEventRow row =
            LiveEventQueryExecutor.ProjectRow(
                eventObject,
                includeMessage: false,
                maxMessageChars: 0);

        Assert.Null(row.TimeCreatedUtc);
        Assert.Null(row.RecordId);
    }

    [Fact]
    public void EvtxProjectionPreservesMissingTimeAndRecordId() {
        var eventObject =
            new TestEventObject(
                new NullTimeEventRecord(),
                "local",
                EventReadMode.Metadata);

        EvtxEventReportRow row =
            EvtxEventReportBuilder.ProjectRow(
                eventObject,
                includeMessage: false,
                maxMessageChars: 0);

        Assert.Null(row.TimeCreatedUtc);
        Assert.Null(row.RecordId);
    }

    [Fact]
    public void MissingMetadataRemainsNullAndUsesItsOwnStatisticsCount() {
        var eventObject =
            new TestEventObject(
                new NullTimeEventRecord(
                    level: null),
                "local",
                EventReadMode.Metadata);

        LiveEventRow live =
            LiveEventQueryExecutor.ProjectRow(
                eventObject,
                includeMessage: false,
                maxMessageChars: 0);
        EvtxEventReportRow offline =
            EvtxEventReportBuilder.ProjectRow(
                eventObject,
                includeMessage: false,
                maxMessageChars: 0);
        var builder =
            new EvtxStatsReportBuilder();
        builder.Add(eventObject);
        EvtxStatsReport statistics =
            builder.Build();

        Assert.Null(live.Level);
        Assert.Null(live.Task);
        Assert.Equal(0, live.Opcode);
        Assert.Null(live.Keywords);
        Assert.Null(offline.Level);
        Assert.Equal(1, statistics.Scanned);
        Assert.Equal(1, statistics.EventsWithoutLevel);
        Assert.Empty(statistics.ByLevel);
    }

    private sealed class NullTimeEventRecord : TestEventRecord
    {
        private readonly byte? _level;

        public NullTimeEventRecord(
            byte? level = 4) {

            _level = level;
        }

        public override string LogName => "TestLog";
        public override byte? Level => _level;
        public override DateTime? TimeCreated => null;
        public override long? RecordId => null;
    }
}

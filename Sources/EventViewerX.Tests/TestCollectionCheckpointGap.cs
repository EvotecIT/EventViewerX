#if NET10_0
using EventViewerX.Cli;
using EventViewerX.Native;
using EventViewerX.Storage;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>The first collection has no saved position that would show a gap later, so it has to say it itself.</summary>
public sealed class TestCollectionCheckpointGap {
    private static readonly DateTime Start = new(2026, 3, 2, 6, 0, 0, DateTimeKind.Utc);

    [Theory]
    // The log overwrote the events from the start on, before or while they were read.
    [InlineData(200, 1, true)]
    [InlineData(200, -1, false)]
    // The log is new, or nothing happened until then.
    [InlineData(1, 1, false)]
    [InlineData(null, 0, false)]
    public void TheFirstRunSaysWhenTheLogNoLongerGoesBackToItsStart(int? oldest, int hoursAfterStart, bool isGap) {
        string? gap = DescribeGap(saved: null, Start, oldest, Start.AddHours(hoursAfterStart));

        if (isGap) { Assert.Contains("ForwardedEvents on WEC01 goes back only to", gap); } else { Assert.Null(gap); }
    }

    [Theory]
    [InlineData(200, true)]
    [InlineData(1, false)]
    public void ARunAfterAnEmptyLogSaysWhenItDoesNotStartWithTheFirstEvent(int oldest, bool isGap) {
        string? gap = DescribeGap(new EventStoreCheckpoint { Consumer = "c", Computer = "WEC01", Container = "ForwardedEvents" }, null, oldest, Start);

        if (isGap) { Assert.Contains("was empty at the last run", gap); } else { Assert.Null(gap); }
    }

    private static string? DescribeGap(EventStoreCheckpoint? saved, DateTime? start, int? oldest, DateTime oldestTime) {
        var range = new Program.EventLogRecordRange(oldest, oldest == null ? null : oldestTime, oldest + 900, null);
        return Program.DescribeGap(new Program.CollectionCheckpointContext(new EventStore("never.db"),
            new EventStoreCheckpoint { Consumer = "c", Computer = "WEC01", Container = "ForwardedEvents" }, saved, "WEC01", range, start), range);
    }
}
#endif

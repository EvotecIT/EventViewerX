using System.Globalization;
using EventViewerX.Evtx;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestEvtxFileTime {
    // Around the last leap second in UTC, now, and both ends of the range. Windows leap seconds start after 2017.
    public static TheoryData<long> Values => new() {
        0, 1, 131_277_023_999_999_999, 131_277_024_000_000_000, 131_592_383_999_999_999, 131_592_384_000_000_000,
        DateTime.UtcNow.AddMinutes(-1).ToFileTimeUtc(), DateTime.UtcNow.AddYears(5).ToFileTimeUtc(), 2_650_467_743_999_999_999
    };

    [Theory]
    [MemberData(nameof(Values))]
    public void TimestampsAreThoseOfTheSystemConversion(long fileTime) {
        DateTime expected = DateTime.FromFileTimeUtc(fileTime);
        var output = new EvtxTextBuffer();

        EvtxValueFormatter.Append(output, BitConverter.GetBytes(fileTime), 0, 8, EvtxValueType.FileTime, isAttribute: false);

        Assert.Equal(expected.ToString("yyyy-MM-ddTHH:mm:ss.fffffffZ", CultureInfo.InvariantCulture), output.ToString());
        Assert.Equal(expected, EvtxValueFormatter.ToDateTime(fileTime));
        Assert.Equal(DateTimeKind.Utc, EvtxValueFormatter.ToDateTime(fileTime).Kind);
    }
}

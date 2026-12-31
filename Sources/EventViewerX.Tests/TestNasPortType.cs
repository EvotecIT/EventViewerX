using Xunit;

namespace EventViewerX.Tests;

public class TestNasPortType {
    [Fact]
    public void ParseNumericValue() {
        var result = EventsHelper.GetNasPortType("15");
        Assert.Equal(NasPortType.Ethernet, result);
    }

    [Theory]
    [InlineData("22", NasPortType.WirelessCDMA)]
    [InlineData("23", NasPortType.WirelessUMTS)]
    [InlineData("24", NasPortType.Wireless1XEV)]
    [InlineData("25", NasPortType.IAPP)]
    [InlineData("26", NasPortType.FTTP)]
    [InlineData("27", NasPortType.WirelessIEEE80216)]
    [InlineData("36", NasPortType.WirelessXGP)]
    public void NumbersHaveTheirRegisteredNames(string number, NasPortType expected) =>
        Assert.Equal(expected, EventsHelper.GetNasPortType(number));

    [Fact]
    public void ParseStringValue() {
        var result = EventsHelper.GetNasPortType("WirelessIEEE80211");
        Assert.Equal(NasPortType.WirelessIEEE80211, result);
    }
}

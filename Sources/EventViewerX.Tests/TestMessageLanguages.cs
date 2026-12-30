using System.Globalization;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public class TestMessageLanguages {
    // Windows returned the first two for providers without German texts. The others are the documented forms of the same.
    [Theory]
    [InlineData(-2147023081, 1815, true)]
    [InlineData(-2147009796, 15100, true)]
    [InlineData(15105, 15105, true)]
    [InlineData(15027, 15027, true)]
    [InlineData(15033, 15033, true)]
    [InlineData(5, 5, false)]
    [InlineData(-2147024891, 5, false)]
    [InlineData(0, 0, false)]
    public void ErrorsAboutAMissingLanguageLeadToTheOtherLanguage(int error, int code, bool missing) {
        Assert.Equal(code, WindowsEventMessageRenderer.Win32Code(error));
        Assert.Equal(missing, WindowsEventMessageRenderer.IsMissingText(WindowsEventMessageRenderer.Win32Code(error)));
    }

    [Fact]
    public void TheOtherLanguageIsOpenedOnceAndOnlyWhenItIsNeeded() {
        int opened = 0;
        using var provider = new WindowsEventProviderHandles(new WindowsEventNativeMethods.EventHandle(), 0, "de-DE", () => {
            opened++;
            return new WindowsEventProviderHandles(new WindowsEventNativeMethods.EventHandle(), 0, "en-US");
        });
        Assert.Equal(0, opened);
        Assert.Equal("en-US", provider.Fallback!.CultureName);
        Assert.Same(provider.Fallback, provider.Fallback);
        Assert.Equal(1, opened);
    }

    [Theory]
    [InlineData("fo-FO", "en-US")]
    [InlineData("fo-FO", "kl-GL")]
    [InlineData("fo-FO", "eo")]
    [InlineData(null, null)]
    public void EventsHaveTheirTextWhenTheLanguageIsNotInstalled(string? language, string? fallback) {
        CultureInfo before = CultureInfo.CurrentUICulture;
        try {
            EventObject[] expected = Read(CultureInfo.GetCultureInfo("en-US"), null);
            Assert.Contains(expected, static item => item.Message.Length > 0);
            // No Windows language pack exists for Faroese and Greenlandic.
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("fo-FO");
            Dictionary<long, string> actual = Read(
                language == null ? null : CultureInfo.GetCultureInfo(language), fallback == null ? null : CultureInfo.GetCultureInfo(fallback))
                .ToDictionary(static item => item.RecordId!.Value, static item => item.Message);
            // Without the chosen languages, the text comes in one of this computer, whichever that is.
            // The log may drop its oldest events between both reads.
            EventObject[] both = expected.Where(item => item.Message.Length > 0 && actual.ContainsKey(item.RecordId!.Value)).ToArray();
            Assert.NotEmpty(both);
            Assert.All(both, item => {
                string message = actual[item.RecordId!.Value];
                Assert.True(fallback == "en-US" ? message == item.Message : message.Length > 0);
            });
        } finally {
            CultureInfo.CurrentUICulture = before;
        }
    }

    [Theory]
    [InlineData("en-DE", 0x409)]
    [InlineData("de-DE", 0x407)]
    [InlineData(null, 0)]
    public void ALanguageWithoutANumberUsesTheTextsOfItsParent(string? name, int expected) =>
        Assert.Equal(expected, WindowsMessageLanguage.Number(name == null ? null : CultureInfo.GetCultureInfo(name)));

    [Theory]
    [InlineData(EventReadMode.Metadata, false)]
    [InlineData(EventReadMode.StructuredData, false)]
    [InlineData(EventReadMode.Message, true)]
    public void ALanguageThatWindowsDoesNotHaveOnlyMattersForMessages(EventReadMode mode, bool fails) {
        var query = new EventLogChannelQuery("System") { MaxEvents = 1, ReadMode = mode, MessageCulture = CultureInfo.GetCultureInfo("eo") };
        Exception? error = Record.Exception(() => Assert.Single(EventLogEngine.ReadChannel(query)));
        Assert.Equal(fails, error is CultureNotFoundException);
        if (!fails) { Assert.Null(error); }
    }

    [Fact]
    public void AMixedLanguageOfTheProgramStillReadsEvents() {
        CultureInfo before = CultureInfo.CurrentUICulture;
        try {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-DE");
            Assert.Contains(Read(null, CultureInfo.CurrentUICulture), static item => item.Message.Length > 0);
        } finally {
            CultureInfo.CurrentUICulture = before;
        }
    }

    private static EventObject[] Read(CultureInfo? culture, CultureInfo? fallback) => EventLogEngine.ReadChannel(new EventLogChannelQuery("System") {
        MaxEvents = 100, Oldest = true, ReadMode = EventReadMode.Message, MessageCulture = culture, FallbackMessageCulture = fallback
    }).ToArray();
}

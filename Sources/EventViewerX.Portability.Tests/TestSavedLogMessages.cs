using EventViewerX.Evtx;
using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Portability.Tests;

public sealed class TestSavedLogMessages {
    [Theory]
    [InlineData(true, EventReadMode.Message)]
    [InlineData(true, EventReadMode.Full)]
    [InlineData(false, EventReadMode.Message)]
    [InlineData(false, EventReadMode.Full)]
    public void ASavedLogShowsTheTextsOfTheFile(bool portable, EventReadMode mode) {
        if (!portable && !OperatingSystem.IsWindows()) { return; }
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx");
        EventObject plain = Read(path, portable: true, EventReadMode.Full, file: null).First(static item => item.Data.Count > 0);
        string value = EventMessageFile.ReadValues(plain.XMLData)[0];
        var file = new EventMessageFile();
        file.Add(new EventProviderMessages {
            ProviderName = plain.ProviderName, Computers = { "srv1" }, Culture = "de-DE", Levels = { [plain.Level!.Value] = "Stufe" },
            Events = { new EventProviderMessage { Id = plain.Id, Version = plain.Version ?? 0, Text = "Wert: %1" } }
        });

        EventObject item = Read(path, portable, mode, file).Single(item => item.RecordId == plain.RecordId);

        Assert.Equal("Wert: " + value, item.Message);
        Assert.Equal("de-DE", item.MessageCulture);
        Assert.Equal(EventMessageRenderStatus.Rendered, item.MessageRenderStatus);
        if (portable) {
            Assert.Equal("Stufe", item.LevelDisplayName);
            Assert.Empty(plain.Message);
        }
    }

    [Fact]
    public async Task AReportOfASavedLogUsesTheTextsInTheRequestedLanguage() {
        string path = Path.Combine(AppContext.BaseDirectory, "Fixtures", "NamedFilterExamples.evtx");
        EventObject first = Read(path, portable: true, EventReadMode.Metadata, file: null).First();
        var file = new EventMessageFile();
        foreach (string language in new[] { "en-US", "de-DE", "fr-FR" }) {
            file.Add(new EventProviderMessages {
                ProviderName = first.ProviderName, Computers = { "srv1" }, Culture = language, CapturedUtc = DateTime.UtcNow,
                Events = { new EventProviderMessage { Id = first.Id, Version = first.Version ?? 0, Text = language } }
            });
        }
        EventReportRequest request = EventReportRequest.ForFiles(new[] { path });
        request.EventIds = new[] { first.Id };
        request.ProviderNames = new[] { first.ProviderName };
        request.SavedEventReader = new EvtxSavedEventReader();
        request.MessageFile = file;
        request.MessageCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");

        EventReport report = await EventReportEngine.QueryAsync(request);

        Assert.NotEmpty(report.Rows);
        Assert.All(report.Rows, static row => Assert.Equal("de-DE", row.Message));
    }

    private static IEnumerable<EventObject> Read(string path, bool portable, EventReadMode mode, EventMessageFile? file) =>
        EventLogEngine.ReadFile(new EventLogFileQuery(path) { ReadMode = mode, MessageFile = file, MessageCulture = file == null ? null : System.Globalization.CultureInfo.GetCultureInfo("de-DE"), SavedEventReader = portable ? new EvtxSavedEventReader() : null });
}

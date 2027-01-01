using System.Text.Json;
using EventViewerX.Reporting.Scheduling;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Sends with a stand-in for the module Mailozaurr, in the same separate process as the real one.</summary>
public sealed class TestScheduledReportMailozaurr : IDisposable {
    private static readonly string[] To = { "admins@contoso.com", "other@contoso.com" };
    private readonly ScheduledReportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task EverySettingArrivesAsItWasGiven() {
        const string secret = "Zażółć 'quotes' \"and\" $env:TEMP";
        Setup(
            new() { Name = "Graph", Kind = ScheduledReportMailSettingKind.Switch, Text = "True" },
            new() { Name = "Port", Text = "465" },
            new() { Name = "Server", Kind = ScheduledReportMailSettingKind.List, Items = new[] { "one", "two" } },
            new() { Name = "Credential", Kind = ScheduledReportMailSettingKind.Credential, Text = "id@tenant", Secret = secret },
            new() { Name = "Region", Kind = ScheduledReportMailSettingKind.Script, Text = "'run ' + (1 + 1)" });

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(To, result.MailedTo);
        using JsonDocument sent = JsonDocument.Parse(File.ReadAllText(Path.Combine(_fixture.Mailozaurr, "sent.json")));
        string Value(string name) => sent.RootElement.GetProperty(name).ToString();
        Assert.Equal(("True", "465", "one,two", "id@tenant", secret, "run 2"), (Value("Graph"), Value("Port"), Value("Server"), Value("User"), Value("Password"), Value("Region")));
        Assert.Equal(("evx@contoso.com", string.Join(",", To)), (Value("From"), Value("To")));
        Assert.Contains("AD changes", Value("Subject"));
        Assert.Contains("<html", Value("Html"));
        Assert.EndsWith(".html", Value("Attachment"));
        // The values can be secrets, so only their names can be read.
        string setup = string.Concat(Directory.GetFiles(Path.Combine(_fixture.Folder, "setup"), "*", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Contains("Credential", setup);
        Assert.DoesNotContain("id@tenant", setup);
        Assert.DoesNotContain("quotes", setup);
    }

    [Fact]
    public async Task AFailureSaysWhyAndTheNextReportTriesAgain() {
        Setup(new ScheduledReportMailSetting { Name = "Region", Text = "fail" });

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.False(result.Succeeded);
        Assert.Contains("The mailbox isn't licensed.", result.Error);
        Assert.Empty(result.MailedTo);
        Setup(new ScheduledReportMailSetting { Name = "Region", Text = "ok" });
        await _fixture.RunAsync();
        Assert.Equal(new long[] { 1 }, _fixture.LastReport);
    }

    [Fact]
    public async Task AnEmailThatNobodyGotIsNotCalledSentWhenOneAddressWasRefused() {
        Setup(new ScheduledReportMailSetting { Name = "Region", Text = "reject other@contoso.com" });

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.False(result.Succeeded);
        Assert.Empty(result.MailedTo);
        Assert.Contains("refused other@contoso.com, so nobody got it", result.Error);
        Setup(new ScheduledReportMailSetting { Name = "Region", Text = "ok" });
        await _fixture.RunAsync();
        Assert.Equal(new long[] { 1 }, _fixture.LastReport);
    }

    [Fact]
    public async Task PasswordsAreNotLoggedWhenWindowsLogsTheValuesOfCommands() {
        string secret = "evx-" + Guid.NewGuid().ToString("N");
        Setup(
            new ScheduledReportMailSetting { Name = "Credential", Kind = ScheduledReportMailSettingKind.Credential, Text = "id@tenant", Secret = secret });

        Assert.True((await _fixture.RunAsync()).Succeeded);

        string logged = string.Concat(EventLogEngine.ReadChannel(new EventLogChannelQuery("Windows PowerShell") {
            XPath = "*[System[EventID=800 and TimeCreated[timediff(@SystemTime) <= 60000]]]", ReadMode = EventReadMode.StructuredData
        }).Select(static item => item.XMLData));
        // The report itself was logged, so a password would have been too.
        Assert.Contains(_fixture.Folder, logged);
        Assert.DoesNotContain(secret, logged);
    }

    [Fact]
    public async Task ARefusedAddressDoesNotStopTheOthers() {
        Setup(new ScheduledReportMailSetting { Name = "Region", Text = "refuse other@contoso.com" });

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.Equal(new[] { To[0] }, result.MailedTo);
        Assert.Contains("tries again", Assert.Single(result.Refused));
    }

    [Theory]
    [InlineData("Subject", "Text", "-Title")]
    [InlineData("MgGraphRequest", "Switch", "app registration")]
    [InlineData("Bad name", "Text", "isn't a parameter")]
    [InlineData("Credential", "Credential", "access token")]
    public void SettingsThatCannotWorkAreRefused(string name, string kind, string reason) {
        var setting = new ScheduledReportMailSetting { Name = name, Kind = Enum.Parse<ScheduledReportMailSettingKind>(kind), Text = "Mailozaurr.GraphAccessToken" };
        Assert.Contains(reason, Assert.Throws<ArgumentException>(() => ScheduledReportMailSetting.Validate(new[] { setting })).Message);
    }

    [Fact]
    public void AnOldOrPersonalModuleIsNotUsed() {
        string root = Path.Combine(_fixture.Folder, "old");
        Directory.CreateDirectory(Path.Combine(root, "Mailozaurr", "3.1.1"));
        File.WriteAllText(Path.Combine(root, "Mailozaurr", "3.1.1", "Mailozaurr.psd1"), "@{}");
        Assert.Contains("-Scope AllUsers", Assert.Throws<FileNotFoundException>(() => ScheduledReportMailozaurr.FindModule(new[] { root, Path.Combine(root, "missing") })).Message);
    }

    private void Setup(params ScheduledReportMailSetting[] settings) {
        ScheduledReportMailSetting.Validate(settings);
        _fixture.Logs.Remove("DC1", static _ => true);
        _fixture.Logs.Add("DC1", 1, ScheduledReportFixture.Start.AddHours(-1));
        ScheduledReportPlan plan = _fixture.Plan(save: false);
        plan.Deliveries.Mail = new ScheduledReportMailDelivery {
            To = To, From = "evx@contoso.com", Mailozaurr = settings.Select(static item => item.Name).ToArray(), Attach = new[] { ScheduledReportFormat.Html }
        };
        ScheduledReportPlanValidator.Validate(plan, hasPassword: true);
        _fixture.Setup(plan, secret: ScheduledReportMailSetting.Write(settings));
    }
}

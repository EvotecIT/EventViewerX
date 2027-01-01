using System.Text;
using System.Text.RegularExpressions;
using EventViewerX.Reporting;
using EventViewerX.Reporting.Scheduling;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestScheduledReportMail : IDisposable {
    // A PNG with one pixel.
    private static readonly byte[] Logo = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
    private readonly ScheduledReportFixture _fixture = new();
    private readonly LoopbackSmtpServer _server = new();

    public void Dispose() {
        _server.Dispose();
        _fixture.Dispose();
    }

    [Fact]
    public async Task TheEmailHasTextHtmlLogoButtonAndAttachment() {
        ScheduledReportPlan plan = _fixture.Plan(_server);
        plan.Title = "Directory changes";
        plan.Deliveries.Folder!.Url = "https://reports.contoso.com/events/";
        plan.Deliveries.Mail!.Attach = new[] { ScheduledReportFormat.Html };
        plan.Deliveries.Mail.Intro = "Questions? Ask <ops> & friends.";
        plan.Deliveries.Mail.HasLogo = true;
        _fixture.Setup(plan, Logo);
        _fixture.Logs.Add("DC1", 1, ScheduledReportFixture.Start.AddHours(-1));

        ScheduledReportRunResult result = await _fixture.RunAsync(test: true);

        Assert.True(result.Succeeded, result.Error);
        string message = Assert.Single(_server.Messages);
        string file = Path.GetFileName(Assert.Single(result.SavedFiles));
        Assert.Matches(@"(?m)^Subject: Test: Directory changes", message);
        string text = Part(message, "text/plain");
        string html = Part(message, "text/html");
        Assert.Contains("Questions? Ask <ops> & friends.", text);
        Assert.Contains("Questions? Ask &lt;ops&gt; &amp; friends.", html);
        Assert.Contains("https://reports.contoso.com/events/" + Uri.EscapeDataString(file), html);
        Assert.Contains("Open the full report", html);
        Assert.DoesNotContain("<script>alert", html);
        string id = Regex.Match(html, "src=\"cid:([^\"]+)\"").Groups[1].Value;
        Assert.Matches(@"(?i)content-id: <" + Regex.Escape(id) + ">", message);
        Assert.Contains(Convert.ToBase64String(Logo).Substring(0, 60), message);
        Assert.Matches(@"(?is)content-disposition: attachment.*AD changes.*\.html", message);
    }

    [Fact]
    public async Task AnEmptyDayStillSendsAnEmail() {
        _fixture.Setup(_fixture.Plan(_server, false, "DC1", "DC2"));

        Assert.True((await _fixture.RunAsync()).Succeeded);

        Assert.Contains("Nothing to report, 2 computers read", Part(Assert.Single(_server.Messages), "text/plain"));
    }

    [Fact]
    public async Task EventsThatOnlyTheEmailMissesAreInTheResult() {
        _fixture.Setup(_fixture.Plan(_server));
        for (int id = 1; id <= 5; id++) { _fixture.Logs.Add("DC1", id, ScheduledReportFixture.Start.AddHours(-1)); }
        await _fixture.RunAsync();
        _server.RefusesMail = true;
        for (int id = 6; id <= 10; id++) { _fixture.Logs.Add("DC1", id, ScheduledReportFixture.Start.AddHours(1)); }
        _fixture.Now = ScheduledReportFixture.Start.AddDays(1);
        await _fixture.RunAsync();
        _server.RefusesMail = false;
        // The folder already has events 6 to 10. The email still needs them, and they are gone when it is its turn.
        for (int id = 11; id <= 12; id++) { _fixture.Logs.Add("DC1", id, ScheduledReportFixture.Start.AddDays(1.5)); }
        int queries = 0;
        _fixture.Logs.BeforeQuery = () => { if (++queries == 2) { _fixture.Logs.Remove("DC1", static id => id <= 8); } };
        _fixture.Now = ScheduledReportFixture.Start.AddDays(2);

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.Equal(2, queries);
        Assert.Contains("some events may be missing", Assert.Single(result.Notes));
    }

    [Fact]
    public async Task TheEmailHasALateEventThatTheFirstSavedReportLeavesOut() {
        ScheduledReportPlan plan = _fixture.Plan(_server);
        plan.Deliveries.Folder!.Url = "https://reports.contoso.com/events/";
        _fixture.Setup(plan);
        // A file where the folder should be, so only the email of the first run arrives.
        File.WriteAllText(_fixture.Saved, "");
        _fixture.Logs.Add("DC1", 1, ScheduledReportFixture.Start.AddHours(-1));
        Assert.False((await _fixture.RunAsync()).Succeeded);
        File.Delete(_fixture.Saved);
        _fixture.Logs.Remove("DC1", static _ => true);
        _fixture.Logs.Add("DC1", 2, ScheduledReportFixture.Start.AddHours(1));
        _fixture.Logs.Add("DC1", 3, ScheduledReportFixture.Start.AddDays(-7));
        _fixture.Now = ScheduledReportFixture.Start.AddDays(1);

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(new[] { new long[] { 2 }, new long[] { 2, 3 } }, _fixture.Logs.Reports.Skip(_fixture.Logs.Reports.Count - 2));
        // This time the folder catches up, and not the email.
        Assert.Contains("An earlier email or saved report failed", Part(_server.Messages[1], "text/plain"));
    }

    [Fact]
    public async Task AnAddressThatIsRefusedForNowGetsTheMissedEventsLater() {
        ScheduledReportPlan plan = _fixture.Plan(_server, save: false);
        plan.Deliveries.Mail!.To = new[] { "admins@contoso.com", "busy@contoso.com" };
        _fixture.Setup(plan);
        async Task<ScheduledReportRunResult> RunAsync(int day) {
            _fixture.Logs.Add("DC1", day + 1, ScheduledReportFixture.Start.AddDays(day).AddHours(-1));
            _fixture.Now = ScheduledReportFixture.Start.AddDays(day);
            return await _fixture.RunAsync();
        }
        _server.RefusedRecipient = "busy@contoso.com";
        _server.RefusalReply = "450 try later";
        Assert.Contains("tries again", Assert.Single((await RunAsync(0)).Refused));
        ScheduledReportRunResult again = await RunAsync(1);
        Assert.True(again.Succeeded, again.Error);
        Assert.Equal(new[] { "admins@contoso.com" }, again.MailedTo);
        Assert.Equal(new long[] { 2 }, _fixture.Logs.Reports[1]);

        _server.RefusedRecipient = null;
        _fixture.Logs.Reports.Clear();
        ScheduledReportRunResult caughtUp = await RunAsync(2);

        Assert.Equal(plan.Deliveries.Mail.To, caughtUp.MailedTo);
        Assert.Empty(caughtUp.Refused);
        Assert.Equal(new[] { new long[] { 3 }, new long[] { 1, 2, 3 } }, _fixture.Logs.Reports);
        Assert.DoesNotContain("busy@contoso.com", _server.Messages[2]);
        Assert.Contains("busy@contoso.com", _server.Messages[3]);
        // From now on, both get the same email again.
        await RunAsync(3);
        Assert.Equal(new long[] { 4 }, _fixture.LastReport);
        Assert.Equal(5, _server.Messages.Count);
    }

    [Fact]
    public async Task ASentEmailIsNotCalledUnsentWhenItsPositionCannotBeSaved() {
        _fixture.Setup(_fixture.Plan(_server));
        await _fixture.RunAsync();
        _fixture.Logs.Add("DC1", 1, ScheduledReportFixture.Start.AddHours(1));
        _fixture.Now = ScheduledReportFixture.Start.AddDays(1);

        ScheduledReportRunResult result;
        using (File.OpenRead(_fixture.Store.GetProgressPath("AD changes"))) { result = await _fixture.RunAsync(); }

        Assert.False(result.Succeeded);
        Assert.Single(result.MailedTo);
        Assert.StartsWith("The report was delivered, but the next one will repeat its events.", result.Error);
    }

    [Fact]
    public async Task AFailedEmailIsReportedAlsoWhenNoLogCanBeRead() {
        _fixture.Setup(_fixture.Plan(_server));
        _fixture.Logs.Unreadable.Add("DC1");
        _server.RefusesMail = true;

        string error = (await _fixture.RunAsync()).Error!;

        Assert.StartsWith("No event log could be read.", error);
        Assert.Contains("The email wasn't sent.", error);
    }

    [Fact]
    public async Task ARefusedAddressIsShownLaterToo() {
        ScheduledReportPlan plan = _fixture.Plan(_server);
        plan.Deliveries.Mail!.To = new[] { "admins@contoso.com", "gone@contoso.com" };
        _fixture.Setup(plan);
        _server.RefusedRecipient = "gone@contoso.com";

        ScheduledReportRunResult result = await _fixture.RunAsync();

        Assert.True(result.Succeeded, result.Error);
        Assert.Equal(new[] { "admins@contoso.com" }, result.MailedTo);
        ScheduledReportInfo info = new ScheduledReportManager(_fixture.Store, new FakeScheduler(), _fixture.Logs, static _ => { }, TimeSpan.Zero, TimeSpan.Zero).Get("AD changes");
        Assert.Equal("Succeeded, some addresses were refused", info.LastResult);
        Assert.Contains("gone@contoso.com", info.LastError);
    }

    [Fact]
    public async Task APasswordIsNeverSentWithoutEncryption() {
        ScheduledReportMailDelivery mail = _fixture.Plan(_server).Deliveries.Mail!;
        mail.Tls = true;
        mail.UserName = "evx";
        EventEmailPackage content = await EventReportEmailRenderer.RenderAsync(EventReportEngine.Create(Array.Empty<object>(), "Empty"));

        Exception refused = await Assert.ThrowsAnyAsync<Exception>(() => ScheduledReportMailer.SendAsync(mail, mail.To, "Pa55word-test", content, Array.Empty<string>(), default));

        Assert.Contains("-NoTls", refused.Message);
        Assert.DoesNotContain("Pa55word-test", refused.ToString());
        Assert.DoesNotContain(_server.Commands, static command => command.StartsWith("AUTH", StringComparison.Ordinal));
        Assert.Empty(_server.Messages);
        mail.Tls = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => ScheduledReportMailer.SendAsync(mail, mail.To, "Pa55word-test", content, Array.Empty<string>(), default));
    }

    private static string Part(string message, string type) {
        Match part = Regex.Match(message, $@"(?is)content-type: {type}; charset=utf-8(?<headers>.*?)\r\n\r\n(?<body>.*?)\r\n--");
        Assert.True(part.Success, type);
        string body = part.Groups["body"].Value;
        return part.Groups["headers"].Value.Contains("base64", StringComparison.OrdinalIgnoreCase)
            ? Encoding.UTF8.GetString(Convert.FromBase64String(body))
            : Encoding.UTF8.GetString(Regex.Replace(body.Replace("=\r\n", ""), "=([0-9A-F]{2})", static code => ((char)Convert.ToByte(code.Groups[1].Value, 16)).ToString()).Select(static item => (byte)item).ToArray());
    }
}

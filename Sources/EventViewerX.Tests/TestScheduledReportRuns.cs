using EventViewerX.Reporting.Scheduling;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>A scheduled report has every event once, or says that some are missing.</summary>
public sealed class TestScheduledReportRuns : IDisposable {
    private readonly ScheduledReportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    private void Event(long id, double day, string computer = "DC1") => _fixture.Logs.Add(computer, id, ScheduledReportFixture.Start.AddDays(day));

    private async Task<ScheduledReportRunResult> RunAsync(double day, bool test = false) {
        _fixture.Now = ScheduledReportFixture.Start.AddDays(day);
        return await _fixture.RunAsync(test);
    }

    [Fact]
    public async Task AReportContinuesAfterThePreviousOneAlsoWhenTheComputerWasOff() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -3);
        Event(2, -0.5);
        Assert.True((await RunAsync(0)).Succeeded);
        Assert.Equal(new long[] { 2 }, _fixture.LastReport);

        Event(3, 0.5);
        Event(4, 4);
        ScheduledReportRunResult afterFiveDays = await RunAsync(5);

        Assert.Equal(new long[] { 3, 4 }, _fixture.LastReport);
        Assert.Empty(afterFiveDays.Notes);
    }

    [Theory]
    [InlineData(5, 7, new DayOfWeek[0], "goes back only 7 hours, but up to 24 hours pass")]
    [InlineData(5, 72, new[] { DayOfWeek.Friday, DayOfWeek.Monday }, "goes back only 3 days, but up to 4 days pass")]
    [InlineData(5, 100, new[] { DayOfWeek.Friday, DayOfWeek.Monday }, null)]
    [InlineData(5, 30, new DayOfWeek[0], null)]
    [InlineData(1, 7, new DayOfWeek[0], null)]
    public async Task TheTestSaysWhenALogOverwritesEventsBeforeTheNextReport(long firstId, int hours, DayOfWeek[] days, string? expected) {
        ScheduledReportPlan plan = _fixture.Plan();
        plan.Trigger.Days = days;
        _fixture.Setup(plan);
        Event(firstId, -hours / 24.0);

        ScheduledReportRunResult result = await RunAsync(0, test: true);

        Assert.True(result.Succeeded);
        if (expected == null) { Assert.Empty(result.Notes); } else { Assert.Contains(expected, Assert.Single(result.Notes)); }
    }

    /// <summary>Monday to Friday has pauses of up to three days, but the first report covers a whole week.</summary>
    [Theory]
    [InlineData(500, 4, true)]
    [InlineData(500, 8, false)]
    // The log is new, or nothing happened before.
    [InlineData(1, 4, false)]
    public async Task TheFirstReportSaysWhenTheLogDoesNotCoverItsWholePeriod(long oldestId, int oldestDays, bool isGap) {
        ScheduledReportPlan plan = _fixture.Plan();
        plan.Trigger.Days = new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday };
        _fixture.Setup(plan);
        Event(oldestId, -oldestDays);
        Event(oldestId + 1, -1);

        ScheduledReportRunResult result = await RunAsync(0);

        Assert.True(result.Succeeded);
        string report = File.ReadAllText(Assert.Single(result.SavedFiles));
        if (isGap) {
            Assert.Contains("may be missing", Assert.Single(result.Notes));
            Assert.Contains("may be missing", report);
        } else {
            Assert.Empty(result.Notes);
            Assert.DoesNotContain("may be missing", report);
        }
        // Later reports continue at a position, so they don't repeat it.
        Event(oldestId + 2, 0.5);
        Assert.Empty((await RunAsync(1)).Notes);
    }

    [Fact]
    public async Task AnEventThatArrivesWhileTheLogIsReadIsInTheNextReport() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -0.5);
        _fixture.Logs.BeforeQuery = () => { Event(2, 0); _fixture.Logs.BeforeQuery = null; };
        await RunAsync(0);
        Assert.Equal(new long[] { 1 }, _fixture.LastReport);

        await RunAsync(1);
        Assert.Equal(new long[] { 2 }, _fixture.LastReport);
    }

    [Fact]
    public async Task AFailedEmailIsRepeatedWithoutSavingItsEventsTwice() {
        using var server = new LoopbackSmtpServer { RefusesMail = true };
        _fixture.Setup(_fixture.Plan(server));
        Event(1, -0.5);
        ScheduledReportRunResult failed = await RunAsync(0);
        Assert.False(failed.Succeeded);
        Assert.Single(failed.SavedFiles);
        Assert.Contains("127.0.0.1", failed.Error);

        server.RefusesMail = false;
        Event(2, 0.5);
        Assert.True((await RunAsync(1)).Succeeded);
        // The folder gets the new event, and the email also the one that it missed.
        Assert.Equal(new[] { new long[] { 2 }, new long[] { 1, 2 } }, _fixture.Logs.Reports.Skip(1));

        Event(3, 1.5);
        await RunAsync(2);
        Assert.Equal(4, _fixture.Logs.Reports.Count);
        Assert.Equal(new long[] { 3 }, _fixture.LastReport);
    }

    [Fact]
    public async Task AComputerThatCannotBeReadIsNamedAndCaughtUp() {
        _fixture.Setup(_fixture.Plan(null, true, "DC1", "DC2"));
        Event(1, -0.5);
        Event(1, -0.5, "DC2");
        _fixture.Logs.Unreadable.Add("DC2");
        ScheduledReportRunResult partial = await RunAsync(0);
        Assert.True(partial.Succeeded);
        ScheduledReportUnreadLog unread = Assert.Single(partial.NotRead);
        Assert.Equal("DC2", unread.Computer);
        Assert.Contains("Event Log Readers", unread.Reason);

        _fixture.Logs.Unreadable.Clear();
        Event(2, 2.5, "DC2");
        Assert.Empty((await RunAsync(3)).NotRead);
        // Two days later, the first event is older than one period. It still belongs to a report.
        Assert.Equal(new long[] { 1, 2 }, _fixture.LastReport);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(50, true)]
    public async Task ALogThatOverwroteEventsBeforeItsFirstReadHasAGap(long firstId, bool isGap) {
        _fixture.Setup(_fixture.Plan(null, true, "DC1", "dc2"));
        Event(1, -0.5);
        _fixture.Logs.Unreadable.Add("DC2");
        await RunAsync(0);
        // The same computer, written in another way, still waits since the first report.
        _fixture.Setup(_fixture.Plan(null, true, "DC1", "DC2"));
        await RunAsync(1);

        _fixture.Logs.Unreadable.Clear();
        Event(firstId, 0.5, "DC2");
        Event(firstId + 1, 4, "DC2");
        ScheduledReportRunResult result = await RunAsync(5);

        Assert.Equal(new[] { firstId, firstId + 1 }, _fixture.LastReport);
        if (isGap) { Assert.Contains("may be missing", Assert.Single(result.Notes)); } else { Assert.Empty(result.Notes); }
    }

    [Theory]
    [InlineData("cleared")]
    [InlineData("cleared and refilled")]
    [InlineData("overwritten")]
    public async Task LostEventsAreReported(string change) {
        _fixture.Setup(_fixture.Plan());
        for (int id = 1; id <= 5; id++) { Event(id, -0.5); }
        await RunAsync(0);
        _fixture.Logs.Remove("DC1", static _ => true);
        switch (change) {
            case "cleared":
                Event(1, 0.5);
                break;
            case "cleared and refilled":
                for (int id = 1; id <= 8; id++) { _fixture.Logs.Add("DC1", id, ScheduledReportFixture.Start.AddDays(0.5), "another event " + id); }
                break;
            default:
                Event(9, 0.5);
                break;
        }
        ScheduledReportRunResult result = await RunAsync(1);

        Assert.Contains("Events are missing", Assert.Single(result.Notes));
        Assert.Contains(change == "overwritten" ? 9L : 1L, _fixture.LastReport);
        // The gap is reported once, and reading goes on from there.
        Event(10, 1.5);
        Assert.Empty((await RunAsync(2)).Notes);
        Assert.Equal(new long[] { 10 }, _fixture.LastReport);
    }

    [Fact]
    public async Task EventsThatAreOverwrittenDuringTheRunAreReported() {
        _fixture.Setup(_fixture.Plan());
        for (int id = 1; id <= 5; id++) { Event(id, -0.5); }
        await RunAsync(0);
        for (int id = 6; id <= 10; id++) { Event(id, 0.5); }
        // Event 5 was in the previous report already, so losing it doesn't matter.
        _fixture.Logs.BeforeQuery = () => _fixture.Logs.Remove("DC1", static id => id <= 5);
        Assert.Empty((await RunAsync(1)).Notes);

        for (int id = 11; id <= 15; id++) { Event(id, 1.5); }
        _fixture.Logs.BeforeQuery = () => _fixture.Logs.Remove("DC1", static id => id <= 12);
        ScheduledReportRunResult result = await RunAsync(2);

        Assert.Equal(new long[] { 13, 14, 15 }, _fixture.LastReport);
        Assert.Contains("some events may be missing", Assert.Single(result.Notes));
        Assert.Contains("some events may be missing", File.ReadAllText(Assert.Single(result.SavedFiles)));
    }

    [Fact]
    public async Task TheFirstReportAlsoSaysWhenEventsAreOverwrittenDuringTheRun() {
        _fixture.Setup(_fixture.Plan());
        for (int id = 1; id <= 5; id++) { Event(id, -0.5); }
        _fixture.Logs.BeforeQuery = () => _fixture.Logs.Remove("DC1", static id => id <= 3);

        Assert.Contains("some events may be missing", Assert.Single((await RunAsync(0)).Notes));
    }

    [Fact]
    public async Task AnOldEventThatArrivedLateIsOnlyInLaterReports() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -0.5);
        Event(2, -7);
        Event(3, -0.4);
        await RunAsync(0);
        Assert.Equal(new long[] { 1, 3 }, _fixture.LastReport);
        Event(4, -7);
        await RunAsync(1);
        Assert.Equal(new long[] { 4 }, _fixture.LastReport);
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(100, true)]
    public async Task ALogThatWasEmptyAndThenOverwroteEventsHasAGap(long firstId, bool isGap) {
        _fixture.Setup(_fixture.Plan());
        await RunAsync(0);
        Event(firstId, 0.5);

        Assert.Equal(isGap ? 1 : 0, (await RunAsync(1)).Notes.Count);
        Assert.Equal(new[] { firstId }, _fixture.LastReport);
    }

    [Fact]
    public void ForwardedEventsAreNeverFilteredByWindows() {
        // The log may be missing or closed to this account. Only a refused query is an ArgumentException.
        Exception? problem = Record.Exception(() => new ScheduledReportLogs().FindSince(null, "ForwardedEvents", DateTime.UtcNow.AddDays(-1), CancellationToken.None));
        Assert.False(problem is ArgumentException, problem?.Message);
    }

    [Fact]
    public async Task ACollectorWithoutNewEventsIsRead() {
        ScheduledReportPlan plan = _fixture.Plan(null, true, "WEC1");
        plan.Source.Kind = ScheduledReportSourceKind.Collectors;
        _fixture.Setup(plan);
        Event(1, -0.5, "WEC1");
        await RunAsync(0);
        Assert.Equal(new long[] { 1001 }, _fixture.LastReport);

        ScheduledReportRunResult quiet = await RunAsync(1);

        Assert.True(quiet.Succeeded, quiet.Error);
        Assert.Equal((0, 1), (quiet.Events, quiet.ComputersRead));
        Event(2, 1.5, "WEC1");
        await RunAsync(2);
        Assert.Equal(new long[] { 1002 }, _fixture.LastReport);
    }

    [Fact]
    public void WindowsReadsNothingAfterTheNewestEvent() {
        // ForwardedEvents is empty on most computers, and every log has the same bookmarks.
        EventObject newest = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") { MaxEvents = 1, ReadMode = EventReadMode.Metadata }).Single();

        EventObject[] next = EventLogEngine.ReadChannel(new EventLogChannelQuery("System") {
            Oldest = true, MaxEvents = 1, ReadMode = EventReadMode.Metadata, StrictBookmark = false,
            BookmarkXml = EventViewerX.Native.EventBookmarkXml.Create("System", newest.RecordId!.Value)
        }).ToArray();

        // Windows can write another event in the meantime.
        Assert.All(next, item => Assert.True(item.RecordId > newest.RecordId));
    }

    [Fact]
    public async Task EventsSinceTheFirstReportAreKeptWhileNoDomainControllerIsFound() {
        ScheduledReportPlan plan = _fixture.Plan();
        plan.Source = new ScheduledReportSource { Kind = ScheduledReportSourceKind.DomainControllers };
        _fixture.Setup(plan);
        Assert.Contains("No domain controllers", (await RunAsync(0)).Error);
        Event(1, -0.5);
        Event(2, 2.5);

        Assert.True((await RunAsync(3)).Succeeded);

        Assert.Equal(new long[] { 1, 2 }, _fixture.LastReport);
    }

    [Fact]
    public async Task EventsAreNotRepeatedWhenOnlyTheCheckAfterReadingFails() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -0.5);
        _fixture.Logs.AfterQuery = () => _fixture.Logs.Unreadable.Add("DC1");
        ScheduledReportRunResult result = await RunAsync(0);
        Assert.Empty(result.NotRead);
        Assert.Contains("couldn't be checked", Assert.Single(result.Notes));

        _fixture.Logs.AfterQuery = null;
        _fixture.Logs.Unreadable.Clear();
        Event(2, 0.5);
        await RunAsync(1);
        Assert.Equal(new long[] { 2 }, _fixture.LastReport);
    }

    [Fact]
    public async Task ALogThatIsClearedAndRefilledWhileItIsReadIsReportedAtOnce() {
        _fixture.Setup(_fixture.Plan());
        for (int id = 1; id <= 2; id++) { Event(id, -0.5); }
        _fixture.Logs.BeforeQuery = () => {
            _fixture.Logs.BeforeQuery = null;
            _fixture.Logs.Remove("DC1", static _ => true);
            for (int id = 1; id <= 3; id++) { _fixture.Logs.Add("DC1", id, ScheduledReportFixture.Start, "another event " + id); }
        };
        Assert.Contains("was cleared while", Assert.Single((await RunAsync(0)).Notes));

        Assert.Empty((await RunAsync(1)).Notes);
        Assert.Equal(new long[] { 1, 2, 3 }, _fixture.LastReport);
    }

    [Fact]
    public async Task TwoReportsWithTheSameLocalTimeAreBothSaved() {
        _fixture.Setup(_fixture.Plan());
        await RunAsync(0);

        ScheduledReportRunResult second = await RunAsync(0);

        Assert.True(second.Succeeded, second.Error);
        Assert.Equal(2, Directory.GetFiles(_fixture.Saved).Length);
    }

    [Fact]
    public void AReportIsSavedInAllFormatsOrNotAtAll() {
        string[] files = { "report.html", "report.xlsx" };
        foreach (string file in files) { File.WriteAllText(Path.Combine(_fixture.Folder, file), ""); }
        Directory.CreateDirectory(_fixture.Saved);
        string occupied = Path.Combine(_fixture.Saved, "report.xlsx");
        File.WriteAllText(occupied, "other");

        Assert.Throws<IOException>(() => ScheduledReportFiles.Publish(files.Select(file => Path.Combine(_fixture.Folder, file)), _fixture.Saved));

        Assert.Equal(occupied, Assert.Single(Directory.GetFiles(_fixture.Saved)));
        Assert.Equal("other", File.ReadAllText(occupied));
    }

    [Fact]
    public async Task ATestLeavesTheNextReportAlone() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -0.5);
        await RunAsync(0);
        Event(2, 0.5);
        ScheduledReportRunResult test = await RunAsync(0.6, test: true);
        Assert.Equal(new long[] { 2 }, _fixture.LastReport.Except(new long[] { 1 }));
        Assert.EndsWith(" test.html", Assert.Single(test.SavedFiles));

        await RunAsync(1);
        Assert.Equal(new long[] { 2 }, _fixture.LastReport);
    }

    [Fact]
    public async Task EventsOfALogThatBreaksOffAreShownAndRepeated() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -0.5);
        _fixture.Logs.BreakingOff.Add("DC1");

        Assert.Contains("The next one has them again", Assert.Single((await RunAsync(0)).NotRead).Reason);

        _fixture.Logs.BreakingOff.Clear();
        Event(2, 0.5);
        await RunAsync(1);
        Assert.Equal(new long[] { 1, 2 }, _fixture.LastReport);
    }

    [Fact]
    public async Task AScheduledRunWaitsForTheOneBeforeIt() {
        _fixture.Setup(_fixture.Plan());
        Event(1, -0.5);
        Task<ScheduledReportRunResult> waiting;
        using (_fixture.Store.Lock("AD changes")) {
            waiting = _fixture.Runner.RunAsync("AD changes", isTest: false, isNew: false, CancellationToken.None, TimeSpan.FromMinutes(1));
            Assert.False(waiting.IsCompleted);
        }

        Assert.True((await waiting).Succeeded);
    }

    [Fact]
    public async Task AnotherUserCannotStopAReportByReservingItsFiles() {
        _fixture.Setup(_fixture.Plan());
        string result = Path.Combine(_fixture.Store.Root, "AD changes", "state", "run.json");
        using var reserved = new ManualResetEventSlim();
        using var finished = new ManualResetEventSlim();
        Task other = Task.Factory.StartNew(() => {
            using IDisposable ownership = FilePublication.AcquireOwnership(result);
            reserved.Set();
            finished.Wait();
        }, TaskCreationOptions.LongRunning);
        reserved.Wait();
        try {
            Assert.True((await RunAsync(0)).Succeeded);
        } finally {
            finished.Set();
            await other;
        }
    }

    [Fact]
    public async Task ASecondRunAtTheSameTimeEndsWithAMessage() {
        _fixture.Setup(_fixture.Plan());
        using (_fixture.Store.Lock("AD changes")) {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(0));
            Assert.Contains("being created right now", exception.Message);
        }
    }

    [Fact]
    public async Task OnlyOldFilesOfTheReportAreDeleted() {
        ScheduledReportPlan plan = _fixture.Plan();
        plan.Deliveries.Folder!.KeepDays = 30;
        _fixture.Setup(plan);
        Directory.CreateDirectory(_fixture.Saved);
        string[] kept = { "AD changes 2026-02-27 060000 0a1b2c3d.html", "AD changes notes.html", "AD changes extra 2020-01-01 060000 0a1b2c3d.html", "Other 2020-01-01 060000 0a1b2c3d.html", "AD changes 2020-01-01 060000 0a1b2c3d.docx" };
        foreach (string name in kept.Append("AD changes 2020-01-01 060000 0a1b2c3d.html").Append("AD changes 2020-01-01 060000 0a1b2c3d test.xlsx")) { File.WriteAllText(Path.Combine(_fixture.Saved, name), ""); }
        Directory.CreateDirectory(Path.Combine(_fixture.Saved, "AD changes 2020-01-02 060000 0a1b2c3d.html"));

        const string open = "AD changes 2019-01-01 060000 0a1b2c3d.html";
        ScheduledReportRunResult result;
        using (File.Create(Path.Combine(_fixture.Saved, open))) { result = await RunAsync(0); }

        Assert.Contains("1 old report", Assert.Single(result.Notes));
        Assert.Equal(kept.Append(open).Append(Path.GetFileName(Assert.Single(result.SavedFiles))).Order(), Directory.GetFiles(_fixture.Saved).Select(Path.GetFileName).Order());
        Assert.Single(Directory.GetDirectories(_fixture.Saved));
    }
}

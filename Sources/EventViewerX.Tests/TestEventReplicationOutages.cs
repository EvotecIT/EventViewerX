using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Replication events are joined into outages, because most of them only say that a connection paused.</summary>
public class TestEventReplicationOutages {
    private const string DirectoryService = "Microsoft-Windows-ActiveDirectory_DomainService";
    private const string Kernel = "Microsoft-Windows-Kernel-General";
    private static readonly DateTime Start = new(2026, 11, 2, 1, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ABackupPauseIsNoProblem() {
        EventReportAnalysis analysis = Analyze(Partner(5014, 0, 9036), Partner(5004, 4));

        EventReportOutage outage = Assert.Single(analysis.ReplicationOutages);
        Assert.Equal(EventReportOutageState.Recovered, outage.State);
        Assert.True(outage.IsBrief);
        Assert.Equal("SYSVOL", outage.Subject);
        Assert.Equal("Paused for a backup", outage.Reason);
        Assert.DoesNotContain(analysis.Problems, static issue => issue.NeedsAttention);
    }

    [Fact]
    public void AnOutageGoesOnUntilThePartnerIsBack() {
        EventReportAnalysis analysis = Analyze(Partner(5014, 0, 1726), Partner(5008, 180, 1722), Partner(5008, 600, 1722), Partner(5004, 7200));

        EventReportOutage outage = Assert.Single(analysis.ReplicationOutages);
        Assert.Equal(TimeSpan.FromHours(2), outage.Duration);
        Assert.Equal(3, outage.Rows.Count);
        Assert.Equal("The connection broke", outage.Reason);
        EventReportIssue problem = Assert.Single(analysis.Problems, static issue => issue.NeedsAttention);
        Assert.EndsWith("and works again", problem.Title, StringComparison.Ordinal);
        Assert.Contains(problem.Evidence, static fact => fact.Label == "Outages" && fact.Value == "1, all recovered");
    }

    [Fact]
    public void PartnersAndGroupsFailOnTheirOwn() {
        EventReportOutage[] outages = Analyze(
            Partner(5008, 0, 1722), Partner(5008, 1, 1722, partner: "DC03"), Partner(5008, 2, 1722, group: "Files"),
            Partner(5004, 900)).ReplicationOutages.ToArray();

        Assert.Equal(new[] { "DC02 SYSVOL Recovered", "DC02 Files NotRecovered", "DC03 SYSVOL NotRecovered" }.OrderBy(static text => text),
            outages.Select(static item => item.Partner + " " + item.Subject + " " + item.State).OrderBy(static text => text));
    }

    [Theory]
    [InlineData(5014)]
    [InlineData(5008)]
    public void ABackupIsNamedAsTheCauseOfAPause(int eventId) =>
        Assert.Contains("backup", Assert.Single(Analyze(Partner(eventId, 0, 9036), Partner(5004, 4)).Problems).LikelyCause, StringComparison.Ordinal);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ARepairThatIsDoneNeedsNoWaiting(bool done) {
        EventReportRow Volume(int eventId, int second) => Row("DFSR", eventId, second, "DC01.corp.example.com", ("NoNameA1", "C:"));
        EventReportRow[] rows = { Volume(2213, 0), Volume(2212, 60), Volume(2214, 600) };

        EventReportIssue repair = Assert.Single(Analyze(done ? rows : rows.Take(2).ToArray()).Problems, static issue => issue.RuleId == "dfs-replication-repair");

        Assert.Equal(done, repair.Title.EndsWith("and works again", StringComparison.Ordinal));
        Assert.Equal(!done, repair.NextSteps.Any(static step => step.StartsWith("Wait", StringComparison.Ordinal)));
    }

    [Fact]
    public void ARestartDoesNotReplaceTheCauseThatAnEventNames() {
        EventReportIssue problem = Assert.Single(Analyze(Row(Kernel, 13, 0, "DC01.corp.example.com"), Row(Kernel, 12, 100, "DC01.corp.example.com"),
            Row("DFSR", 4012, 160, "DC01.corp.example.com", ("NoNameA6", "Domain System Volume"))).Problems, static issue => issue.RuleId == "dfs-replication");

        Assert.Contains("out of contact", problem.LikelyCause, StringComparison.Ordinal);
        Assert.Contains(problem.Evidence, static fact => fact.Label == "Restart");
    }

    [Theory]
    [InlineData("DC01")]
    [InlineData("DC01.corp.example.com")]
    public void SilenceAfterARestartIsNoticedWithAnyFormOfTheName(string computer) {
        EventReportRow lost = Row("DFSR", 5008, 0, computer, ("NoNameA1", "DC02"), ("NoNameA2", "Domain System Volume"));

        EventReportOutage outage = Assert.Single(Analyze(lost, Row(Kernel, 13, 7200, "DC01.corp.example.com"), Row(Kernel, 12, 7300, "DC01.corp.example.com")).ReplicationOutages);

        Assert.Equal(EventReportOutageState.NotReportedSince, outage.State);
    }

    [Fact]
    public void AnEarlierRecoveryWithALaterTimeEndsNothing() {
        // The clock was set back by two minutes between the recovery and the new failure.
        const string computer = "DC01.corp.example.com";
        (string, object?)[] values = { ("NoNameA1", "DC02"), ("NoNameA2", "Domain System Volume") };

        EventReportOutage outage = Assert.Single(Analyze(Row("DFSR", 5004, 120, 99, computer, values), Row("DFSR", 5008, 0, 100, computer, values)).ReplicationOutages);

        Assert.Equal(EventReportOutageState.NotRecovered, outage.State);
        // Numbers that start again belong to a new log, so this recovery is a later one.
        outage = Assert.Single(Analyze(Row("DFSR", 5008, 0, 100, computer, values), Row("DFSR", 5004, 120, 1, computer, values)).ReplicationOutages);
        Assert.Equal(EventReportOutageState.Recovered, outage.State);
    }

    [Fact]
    public void AnEventThatWasReadTwiceIsOneOutage() {
        EventReportRow Closed() => Row("DFSR", 5014, 0, 23, "DC01.corp.example.com", ("NoNameA1", "DC02"), ("NoNameA2", "Domain System Volume"));

        Assert.Equal(EventReportOutageState.NotRecovered, Assert.Single(Analyze(Closed(), Closed()).ReplicationOutages).State);
    }

    [Fact]
    public void ADatabaseRepairIsNotBlamedOnAPartner() {
        EventReportIssue interruption = Assert.Single(Analyze(Row("DFSR", 2212, 0, "DC01.corp.example.com", ("NoNameA1", "C:")),
            Row("DFSR", 2214, 3600, "DC01.corp.example.com", ("NoNameA1", "C:"))).Issues, static issue => issue.RuleId == "replication-interruption");

        Assert.DoesNotContain("partner", interruption.LikelyCause, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AGroupNamedLikeAnEventIdDoesNotEndADirectoryOutage() {
        EventReportRow directory = Row(DirectoryService, 2042, 0, "DC01.corp.example.com", ("NoNameA2", "DC02"));

        Assert.Equal(EventReportOutageState.NotRecovered, Assert.Single(Analyze(directory, Partner(5004, 60, group: "2042")).ReplicationOutages).State);
    }

    [Fact]
    public void AShortPauseWithSeveralEventsCountsOnce() {
        EventReportAnalysis analysis = Analyze(Partner(5008, 0, 1722), Partner(5008, 60, 1722), Partner(5008, 120, 1722), Partner(5004, 240));

        Assert.True(Assert.Single(analysis.ReplicationOutages).IsBrief);
        Assert.Contains("paused once", Assert.Single(analysis.Problems).Title, StringComparison.Ordinal);
    }

    [Fact]
    public void ARecoveryInTheSameSecondEndsTheOutageInAnyOrder() {
        EventReportRow lost = Partner(5008, 0, 1722, record: 1), back = Partner(5004, 0, record: 2);

        Assert.Equal(EventReportOutageState.Recovered, Assert.Single(Analyze(back, lost).ReplicationOutages).State);
    }

    [Fact]
    public void AGroupNamedSysvolIsNotTheSysvolOfTheDomain() {
        EventReportOutage outage = Assert.Single(Analyze(Partner(5008, 0, 1722), Partner(5004, 60, group: "SYSVOL")).ReplicationOutages);

        Assert.Equal(EventReportOutageState.NotRecovered, outage.State);
    }

    [Fact]
    public void AConnectionThatClosesAgainHadRecovered() {
        // After a restart the service doesn't always record that a partner is back.
        EventReportOutage[] outages = Analyze(Partner(5008, 0, 1722), Partner(5014, 14400, 9036), Partner(5004, 14404)).ReplicationOutages.ToArray();

        Assert.Equal(2, outages.Length);
        Assert.Equal(EventReportOutageState.Recovered, outages[1].State);
        Assert.Null(outages[1].Duration);
        Assert.False(outages[1].IsBrief);
    }

    [Fact]
    public void ARestartOfThePartnerExplainsTheOutage() {
        EventReportRow requested = Row("User32", 1074, 0, "DC02.corp.example.com", ("param7", @"CORP\robin"));
        EventReportAnalysis analysis = Analyze(requested, Row(Kernel, 13, 20, "DC02.corp.example.com"), Row(Kernel, 12, 200, "DC02.corp.example.com"),
            Partner(5014, 10, 1726), Partner(5004, 400));

        EventReportOutage outage = Assert.Single(analysis.ReplicationOutages);
        Assert.Equal(@"CORP\robin", outage.Restart?.Actor);
        Assert.Contains(@"DC02 was restarted or shut down by CORP\robin and was down for 3 minutes",
            ReportHtml.Expand(EventReportHtmlRenderer.Render(Report(requested, Row(Kernel, 13, 20, "DC02.corp.example.com"), Row(Kernel, 12, 200, "DC02.corp.example.com"),
                Partner(5014, 10, 1726), Partner(5004, 400)))), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(24, EventReportOutageState.NotRecovered)]
    [InlineData(48, EventReportOutageState.NotReportedSince)]
    public void ADirectoryProblemLastsWhileWindowsRepeatsIt(int hoursOfSilence, EventReportOutageState expected) {
        EventReportOutage outage = Assert.Single(Analyze(
            Row(DirectoryService, 1925, 0, "DC01.corp.example.com", ("NoNameA3", "CN=NTDS Settings,CN=DC02,CN=Servers"), ("NoNameA5", "1722")),
            Row(DirectoryService, 1925, 3600, "DC01.corp.example.com", ("NoNameA3", "CN=NTDS Settings,CN=DC02,CN=Servers"), ("NoNameA5", "1722")),
            Row("Synthetic", 1, 3600 + hoursOfSilence * 3600, "DC01.corp.example.com")).ReplicationOutages);

        Assert.Equal(expected, outage.State);
        Assert.Equal("DC02", outage.Partner);
        Assert.Null(outage.EndedUtc);
    }

    [Fact]
    public void ADomainControllerThatGetsItsFirstSysvolIsReady() {
        EventReportRow waiting = Row("DFSR", 4614, 0, "DC01.corp.example.com", ("NoNameA1", @"C:\Windows\SYSVOL\domain"), ("NoNameA3", "Domain System Volume"), ("NoNameA6", "0"));

        EventReportAnalysis open = Analyze(waiting);
        Assert.Null(Assert.Single(open.ReplicationOutages).Partner);
        Assert.StartsWith("SYSVOL is waiting", Assert.Single(open.Problems).Title, StringComparison.Ordinal);

        EventReportAnalysis ready = Analyze(waiting, Row("DFSR", 4604, 3600, "DC01.corp.example.com", ("NoNameA1", @"C:\Windows\SYSVOL\domain"), ("NoNameA3", "Domain System Volume")));
        Assert.Equal(TimeSpan.FromHours(1), Assert.Single(ready.ReplicationOutages).Duration);
        Assert.DoesNotContain(ready.Problems, static issue => issue.NeedsAttention);
    }

    [Fact]
    public void AnOutageBelongsToTheLongRestartAroundItAlsoWhenOthersFollow() {
        // DC02 was down for an hour. Twenty short restarts of DC01 came before and after that.
        IEnumerable<EventReportRow> Restart(string computer, int down, int up) => new[] {
            Row(Kernel, 13, down, computer + ".corp.example.com"), Row(Kernel, 12, up, computer + ".corp.example.com")
        };
        var rows = Restart("DC02", 40_000, 43_600).ToList();
        for (int index = 0; index < 20; index++) {
            rows.AddRange(Restart("DC01", index * 4_000, index * 4_000 + 60));
        }
        rows.Add(Partner(5008, 42_500, 1722));

        EventReportOutage outage = Assert.Single(Analyze(rows.ToArray()).ReplicationOutages);

        Assert.Equal("DC02.corp.example.com", outage.Restart?.Computer);
        // DC01 restarted later and then no longer reported its partner.
        Assert.Equal(EventReportOutageState.NotReportedSince, outage.State);
    }

    private static EventReportRow Partner(int eventId, int second, int? error = null, string partner = "DC02", string group = "Domain System Volume", int? record = null) =>
        Row("DFSR", eventId, second, record, "DC01.corp.example.com", ("NoNameA1", partner), ("NoNameA2", group), (eventId == 5014 ? "NoNameA3" : "NoNameA6", error?.ToString()));

    private static EventReportAnalysis Analyze(params EventReportRow[] rows) => EventReportAnalyzer.Analyze(Report(rows));

    private static EventReport Report(params EventReportRow[] rows) =>
        EventReportEngine.CreateStored(rows, new[] { EventReportSectionSchema.CreateGeneric() }, "Synthetic report");

    private static EventReportRow Row(string provider, int eventId, int second, string computer, params (string Name, object? Value)[] values) =>
        Row(provider, eventId, second, null, computer, values);

    private static EventReportRow Row(string provider, int eventId, int second, int? record, string computer, params (string Name, object? Value)[] values) => new() {
        Type = "Generic", Provider = provider, EventId = eventId, TimeCreated = Start.AddSeconds(second), RecordId = record ?? second + 1,
        SourceComputer = computer, SourceLog = "System", Message = "Synthetic event",
        Values = values.ToDictionary(static item => item.Name, static item => item.Value)
    };
}

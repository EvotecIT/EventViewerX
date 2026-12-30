using System.Diagnostics.Eventing.Reader;
using System.Security.Principal;
using ConsoleMonster;
using ConsoleMonster.Canvas;
using ConsoleMonster.Capabilities;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using EventViewerX.Presentation;
using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventConsoleViews {
    [Fact]
    public void TextFromEventsNeverBecomesMarkupOrTerminalCommands() {
        const string message = "[red]User[/] \u001b[2J\u001b]0;title\u0007signed in";
        // Enough events for the charts, which show provider names.
        object[] events = Enumerable.Range(1, 12).Select(static id => (object)Event(id, message)).ToArray();

        string table = Render(EventConsoleViews.Events(events));
        string details = Render(EventConsoleViews.Events(events.Take(1)));

        foreach (string text in new[] { table, details }) {
            Assert.Contains("[red]User[/]", text);
            Assert.Contains("[bold]Contoso[/]", text);
            Assert.DoesNotContain('\u001b', text);
            Assert.DoesNotContain('\u0007', text);
        }
    }

    [Fact]
    public void LongResultsSayHowManyRowsAreLeftOutAndHowToGetThem() {
        object[] events = Enumerable.Range(1, EventConsoleViews.RowLimit + 7).Select(static id => (object)Event(id, "Message")).ToArray();

        string text = Render(EventConsoleViews.Report(EventReportEngine.Create(events), more: "use --json"));

        Assert.Contains($"{EventConsoleViews.RowLimit + 7} events", text);
        Assert.Contains("+7 more, use --json", text);
    }

    [Fact]
    public void RepeatedEventsTakeOneRowAndAreStillCounted() {
        object[] events = Enumerable.Repeat(0, 60).Select(static _ => (object)Event(1, "Same")).Append(Event(2, "Other")).ToArray();

        string text = Render(EventConsoleViews.Events(events));

        Assert.Contains("61 events", text);
        Assert.Equal(2, text.Split("Same").Length);
        Assert.Matches(@"Same\s+60", text);
        Assert.Contains("Other", text);
        Assert.DoesNotContain("more", text);
    }

    [Fact]
    public void EventsThatDifferBelowTheFirstLineStaySeparate() {
        object[] events = { Event(1, "Sign-in failed.\nAccount: Alice"), Event(1, "Sign-in failed.\nAccount: Bob") };

        Assert.Equal(3, Render(EventConsoleViews.Events(events)).Split("Sign-in failed.").Length);
    }

    [Fact]
    public void OneEventShowsItsWholeMessage() {
        string[] lines = Enumerable.Range(1, 30).Select(static line => $"Line {line}: " + new string('x', 450) + $" end{line}.").ToArray();

        string text = Render(EventConsoleViews.Events(new object[] { Event(1, string.Join("\r\n", lines)) }));

        Assert.All(Enumerable.Range(1, 30), line => Assert.Contains($"end{line}.", text));
    }

    [Fact]
    public void EveryEventTypeHasColumnsThatTellItsEventsApart() {
        string[] unclear = EventTypeCatalog.GetDefinitions()
            .Where(static definition => !definition.IsComposite)
            .Where(static definition => EventViewColumns.For(EventPredicateBuilder.ForType(definition.Type).Fields.Select(static field => field.Name)).Columns.Count == 0)
            .Select(static definition => definition.Name)
            .ToArray();

        Assert.Empty(unclear);
    }

    [Theory]
    [InlineData("User", @"CN=Smith\, Mia,OU=Sales,DC=corp,DC=example", "", "", "Smith, Mia")]
    [InlineData("User", @"CN=Sales\\,OU=Groups,DC=corp", "", "", @"Sales\")]
    [InlineData("User", "DC=pc01,DC=corp.example,CN=MicrosoftDNS,DC=DomainDnsZones,DC=corp,DC=example", "", "", "pc01.corp.example (DNS)")]
    [InlineData("User", "N=1 is not a name", "", "", "N=1 is not a name")]
    [InlineData("GpoName", "CN=Machine,CN={0A1B},CN=Policies,CN=System,DC=corp,DC=example", "", "", "{0A1B} Machine")]
    [InlineData("FieldValue", "514", "FieldChanged", "userAccountControl", "disabled, normal account")]
    [InlineData("FieldValue", "0", "FieldChanged", "lockoutTime", "not locked out")]
    [InlineData("FieldValue", "0", "FieldChanged", "adminCount", "0")]
    [InlineData("Action", "A directory service object was modified.", "OperationType", "Value Deleted", "Value Deleted")]
    [InlineData("FieldValue", "[LDAP://cn={0A1B},cn=policies,cn=system,DC=corp;0][LDAP://cn={2C3D},cn=policies,cn=system,DC=corp;2]", "FieldChanged", "gPLink", "{0A1B}, {2C3D} (enforced)")]
    [InlineData("User", @"CN=Zo\C3\AB\2C Mia,OU=Sales,DC=corp", "", "", "Zoë, Mia")]
    [InlineData("FieldValue", "67109376", "FieldChanged", "userAccountControl", "normal account, read-only domain controller")]
    [InlineData("FieldValue", "1073742336", "FieldChanged", "userAccountControl", "normal account, 0x40000000")]
    [InlineData("Action", "A user account was locked out.", "", "", "Locked out")]
    [InlineData("Action", "Ein Benutzerkonto wurde gesperrt.", "", "", "Ein Benutzerkonto wurde gesperrt.")]
    [InlineData("NewValue", @"HKLM\Defender\Result = 0x1", "OldValue", @"HKLM\Defender\Result = 0x0", "Result: 0x0 → 0x1")]
    public void ReportsShowValuesTheWayPeopleReadThem(string field, string value, string other, string otherValue, string expected) =>
        Assert.Equal(expected, EventViewValues.Text(Security(1, 0, (field, value), (other, otherValue)), field));

    [Fact]
    public void SeveralEventTypesStartWithAnOverview() {
        EventReportRow[] rows = new[] { "GpoCreated", "GpoModified", "GpoDeleted" }.SelectMany(static (type, index) => Enumerable.Range(0, index + 1).Select(second => {
            EventReportRow row = Security(5136, index * 100 + second, ("GpoName", "CN={0A1B},CN=Policies,CN=System,DC=corp"), ("Who", "mia"));
            row.Type = type;
            return row;
        })).ToArray();
        EventReportSectionSchema[] schemas = rows.Select(static row => row.Type).Distinct().Select(static type => EventReportSectionSchema.FromType(Enum.Parse<EventType>(type))).ToArray();

        string text = Render(EventConsoleViews.Report(EventReportEngine.CreateStored(rows, schemas, "Policies")));

        Assert.Contains("6 events · 3 event types", text);
    }

    [Fact]
    public void FindingsAreListedWorstFirst() {
        EventDetectionFinding[] findings = FixtureFindings().GroupBy(static finding => finding.Severity)
            .Select(static group => group.First()).OrderBy(static finding => finding.Severity).ToArray();
        Assert.True(findings.Length > 2);

        string text = Render(EventConsoleViews.Findings(findings));

        int[] positions = findings.OrderByDescending(static finding => finding.Severity)
            .Select(finding => text.IndexOf(finding.Title, StringComparison.Ordinal)).ToArray();
        Assert.DoesNotContain(-1, positions);
        Assert.Equal(positions.OrderBy(static position => position), positions);
    }

    [Fact]
    public void ResultWithoutFindingsSaysWhatWasNotRead() {
        EventDetectionCoverage coverage = EventDetectionCoverage.Create(
            expectedTargets: new[] { "DC01", "DC02" }, observedTargets: new[] { "DC01" }, failures: new[] { "Access to the Security log was denied." });

        string text = Render(EventConsoleViews.Findings(Array.Empty<EventDetectionFinding>(), coverage));

        Assert.Contains("incomplete", text);
        Assert.Contains("Access to the Security log was denied.", text);
        Assert.Contains("Not read: DC02", text);
    }

    [Fact]
    public void MatchedFindingStillSaysWhatWasNotRead() {
        EventDetectionFixture fixture = EventDetectionCatalog.GetBuiltInFixtures()[0];
        var options = new EventDetectionEngineOptions(coverage: EventDetectionCoverage.Create(expectedTargets: new[] { "DC01", "DC02" }, observedTargets: new[] { "DC01" }));
        EventDetectionFinding[] findings = EventDetectionEngine.Evaluate(
            fixture.Observations, EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules()), options).Findings
            .Where(static finding => finding.Status == EventDetectionFindingStatus.Matched).ToArray();
        Assert.NotEmpty(findings);

        Assert.Contains("Not read: DC02", Render(EventConsoleViews.Findings(findings)));
        Assert.Contains("Not read: DC02", Render(EventConsoleViews.Finding(findings[0])));
    }

    [Fact]
    public void NoFindingsWithUnknownCoverageDoNotLookHealthy() {
        EventDetectionExecutionResult result = EventDetectionEngine.Evaluate(
            Array.Empty<EventObservation>(), EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules()));

        string text = Render(EventConsoleViews.Findings(Array.Empty<EventDetectionFinding>(), result.Coverage));

        Assert.Contains("coverage unknown", text);
        Assert.DoesNotContain("incomplete", text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LockoutsWithFailedSignInsSayWhereTheWrongPasswordsComeFrom() {
        EventReportRow[] rows = {
            Security(4625, 0, ("TargetUserName", "mia"), ("SubStatus", "0xc000006a"), ("WorkstationName", "PC022")),
            Security(4740, 5, ("TargetUserName", "mia"), ("TargetDomainName", "PC022"))
        };

        string both = Render(EventConsoleViews.Report(EventReportEngine.CreateStored(rows, new[] { EventReportSectionSchema.CreateGeneric() }, "Lockouts")));
        string alone = Render(EventConsoleViews.Report(EventReportEngine.CreateStored(rows.Skip(1).ToArray(), new[] { EventReportSectionSchema.CreateGeneric() }, "Lockouts")));

        Assert.Matches(@"mia +1 +1 +PC022 .+ DC01 +not seen", both);
        Assert.DoesNotContain("Account lockouts", alone);
    }

    [Fact]
    public void LockoutPresetReadsEveryEventTheLockoutSummaryNeeds() {
        IEnumerable<int> collected = EventTypeCatalog.GetSources(EventMonitoringPresetCatalog.Get(EventMonitoringPreset.AccountLockouts).Types)
            .Where(static source => source.LogName == "Security").SelectMany(static source => source.EventIds);

        Assert.Empty(new[] { 4625, 4740, 4767, 4771 }.Except(collected));
    }

    [Fact]
    public void LiveViewCountsEveryEventAndKeepsTheNewestOnTop() {
        var started = new DateTime(2026, 8, 16, 10, 0, 0, DateTimeKind.Utc);
        var live = new EventLiveView("ServiceChanges", "DC01", started);
        Assert.Contains("waiting for the first event", Render(live.Screen(160, 60, started)));

        foreach (int id in Enumerable.Range(1, 200)) { live.Add(Event(id, $"Number {id}.")); }
        // 60 rows hold the frame, the chart and the headings around the newest events.
        string screen = Render(live.Screen(160, 60, started.AddMinutes(4)));
        Assert.Contains("200 events, 50 a minute", screen);
        Assert.InRange(screen.IndexOf("Number 200.", StringComparison.Ordinal), 0, screen.IndexOf("Number 199.", StringComparison.Ordinal));
        string text = Render(live.Summary(10));

        Assert.Contains("200 events", text);
        Assert.InRange(text.IndexOf("Number 200.", StringComparison.Ordinal), 0, text.IndexOf("Number 199.", StringComparison.Ordinal));
        Assert.Contains("Number 191.", text);
        Assert.DoesNotContain("Number 190.", text);
    }

    [Fact]
    public void LiveViewNamesTheComputerOfEveryRowOnceThereAreSeveral() {
        var live = new EventLiveView("ServiceChanges", "DC01");
        live.Add(Event(1, "First.", "DC01"));
        foreach (int id in Enumerable.Range(2, 3)) { live.Add(Event(id, "Later.", "DC02")); }

        Assert.Matches(@"Later\. .*DC02", Render(live.Summary(3)));
    }

    [Fact]
    public void LiveViewSortsByTimeWhenAComputerDeliversLate() {
        var live = new EventLiveView("ServiceChanges", "DC01, DC02");
        EventObject At(int minute, string message) => new SavedEventRecord {
            ProviderName = "Contoso", Channel = "Application", EventId = 1, RecordId = minute, Computer = "DC01", Message = message,
            TimeCreatedUtc = new DateTime(2026, 8, 16, 10, minute, 0, DateTimeKind.Utc)
        }.ToEventObject("Application", EventReadMode.Message);
        live.Add(At(2, "Later."));
        live.Add(At(1, "Earlier."));

        foreach (string text in new[] { Render(live.Screen(160, 60)), Render(live.Summary(5)) }) {
            Assert.InRange(text.IndexOf("Later.", StringComparison.Ordinal), 0, text.IndexOf("Earlier.", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void LiveViewSaysWhichComputersAreNotWatched() {
        var live = new EventLiveView("ServiceChanges", "DC01, DC02");
        live.Lost("System on DC02", "The RPC server is unavailable.");
        const string notice = "System on DC02 is not watched: The RPC server is unavailable.";

        Assert.Contains(notice, Render(live.Screen(160, 60)));
        Assert.Contains(notice, Render(live.Summary(3)));
        live.Add(Event(1, "First.", "DC01"));
        Assert.Contains(notice, Render(live.Screen(160, 60)));
        Assert.Contains(notice, Render(live.Summary(3)));
    }

    [Fact]
    public void LiveViewNamesTheComputerBehindACollector() {
        var live = new EventLiveView("ServiceChanges", "COLLECTOR");
        live.Add(Event(1, "Forwarded.", "DC01"));

        Assert.Matches(@"Forwarded\. .*DC01", Render(live.Screen(160, 60)));
    }

    [Fact]
    public void DetailsKeepTheRecordedPrivilegeNamesNextToTheirMeaning() {
        EventReportRow row = Security(4672, 0);
        row.Values = new Dictionary<string, object?> { ["Privileges"] = new List<string> { "SeShutdownPrivilege" }, ["PrivilegesTranslated"] = new List<string> { "Shut down the system" } };
        row.Type = nameof(EventType.ADUserPrivilegeUse);

        string text = Render(EventConsoleViews.Report(EventReportEngine.CreateStored(new[] { row }, new[] { EventReportSectionSchema.FromType(EventType.ADUserPrivilegeUse) }, "Privileges")));

        Assert.Contains("SeShutdownPrivilege", text);
        Assert.Contains("Shut down the system", text);
    }

    [Fact]
    public void DetailsKeepATimeThatDiffersFromTheRecordedOne() {
        EventReportRow row = Security(6008, 0);
        row.Type = nameof(EventType.OSCrash);
        row.Values = new Dictionary<string, object?> { ["When"] = row.TimeCreated, ["ActionTimestampUtc"] = row.TimeCreated.AddMinutes(-187) };

        string text = Render(EventConsoleViews.Report(EventReportEngine.CreateStored(new[] { row }, new[] { EventReportSectionSchema.FromType(EventType.OSCrash) }, "Crashes")));

        Assert.Contains(EventViewText.Time(row.TimeCreated.AddMinutes(-187)), text);
    }

    [Fact]
    public void ObjectsWithTheSameShortNameKeepTheirOwnRows() {
        EventReportRow[] rows = new[] { "Sales", "Sales", "IT" }.Select(static unit => Security(5136, 0, ("User", $"CN=Mia,OU={unit},DC=corp"), ("Who", "admin"))).ToArray();
        foreach (EventReportRow row in rows) { row.Type = nameof(EventType.ADUserChangeDetailed); }

        string text = Render(EventConsoleViews.Report(EventReportEngine.CreateStored(rows, new[] { EventReportSectionSchema.FromType(EventType.ADUserChangeDetailed) }, "Changes")));

        Assert.Equal(2, text.Split('\n').Count(static line => line.Contains("Mia", StringComparison.Ordinal) && line.Contains("admin", StringComparison.Ordinal)));
    }

    [Fact]
    public void BrowserFiltersEveryColumnAndShowsTheSelectedEventInFull() {
        object[] events = Enumerable.Range(1, 40).Select(static id => (object)Event(id, $"Number{id}.\nSecond line [red]of {id}[/].")).ToArray();
        var screens = new ScreenCapture(160, 40);
        var options = new InteractiveOptions {
            Capture = screens, Mode = InteractionMode.Rich, Profile = TerminalProfile.Fixed(160, 40, ColorDepth.None),
            Input = new ScriptedInput("\"dc01 number2\" wait:300 Down wait:300 Escape Escape") { RealTime = true }
        };

        EventBrowser.For(EventReportEngine.Create(events)).Run(options, CancellationToken.None);

        string[] frames = screens.Frames.Select(static frame => frame.ToPlainText()).ToArray();
        // Every event comes from DC01, which the title says. Numbers 2 and 20 to 29 match.
        string filtered = frames.First(static frame => frame.Contains("11 of 40", StringComparison.Ordinal));
        Assert.Contains("Number29.", filtered);
        Assert.DoesNotContain("Number30.", filtered);
        Assert.Contains(frames, static frame => frame.Contains("Second line [red]of 28[/].", StringComparison.Ordinal));
        Assert.DoesNotContain("11 of 40", frames[frames.Length - 1]);
    }

    [Theory]
    [InlineData(40)]
    [InlineData(60)]
    public void BrowserWorksInANarrowWindow(int width) {
        object[] events = Enumerable.Range(1, 40).Select(static id => (object)Event(id, $"Number{id}")).ToArray();
        var screens = new ScreenCapture(width, 20);
        var options = new InteractiveOptions {
            Capture = screens, Mode = InteractionMode.Rich, Profile = TerminalProfile.Fixed(width, 20, ColorDepth.None),
            Input = new ScriptedInput("wait:300 Escape") { RealTime = true }
        };

        EventBrowser.For(EventReportEngine.Create(events)).Run(options, CancellationToken.None);

        string[] frames = screens.Frames.Select(static frame => frame.ToPlainText()).ToArray();
        Assert.Contains(frames, static frame => frame.Contains("Number40", StringComparison.Ordinal) && frame.Contains("esc close", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(50)]
    [InlineData(60)]
    [InlineData(80)]
    public void AListSaysWhatHappenedAtEveryWidth(int width) {
        IWidget view = EventConsoleViews.Report(EventReportEngine.Create(Enumerable.Range(1, 5).Select(static id => (object)Event(id, $"Number{id}")).ToArray()));

        Assert.Contains("Number3", Terminal.Render(view, TerminalProfile.Fixed(width, 60, ColorDepth.None, mode: OutputMode.Plain)).ToPlainText());
    }

    [Theory]
    [InlineData(1, false)]
    [InlineData(5, true)]
    public void AColorNeedsHalfOfTheCountedEvents(int errors, bool colored) {
        var counts = new EventValueCounts();
        for (int index = 0; index < 10; index++) { counts.Add("DC01", index < errors ? EventWeight.Serious : EventWeight.Other); }
        counts.Add("DC02");
        var view = new Panel(title: "Computer").Content(content => counts.Chart(content));

        CellBuffer cells = Terminal.Render(view, TerminalProfile.Fixed(60, 10, ColorDepth.TrueColor));

        IEnumerable<object> Styles(string computer) {
            int row = Enumerable.Range(0, cells.Height).First(y => string.Concat(Enumerable.Range(0, cells.Width).Select(x => cells[x, y].Glyph)).Contains(computer));
            return Enumerable.Range(0, cells.Width).Select(x => (object)cells[x, row].Style);
        }
        Assert.Equal(colored, Styles("DC01").Except(Styles("DC02")).Any());
    }

    [Fact]
    public void ActivityShowsAPeriodWithOneEventNextToABusyOne() {
        EventReportRow[] rows = Enumerable.Range(0, 60).Select(static index => Security(4624, index == 0 ? 0 : 3600 + index)).ToArray();
        foreach (EventReportRow row in rows) { row.Type = nameof(EventType.ADUserLogon); }
        IWidget view = EventConsoleViews.Report(EventReportEngine.CreateStored(rows, new[] { EventReportSectionSchema.FromType(EventType.ADUserLogon) }, "Sign-ins"));

        string text = Terminal.Render(view, TerminalProfile.Fixed(160, 60, ColorDepth.None, GlyphTier.Basic, OutputMode.Plain)).ToPlainText();

        Assert.Matches("(?m)^ *[▄█]+ {20,}[▄█]+ *\\r?$", text);
    }

    [Fact]
    public void ActivityKeepsEveryEventWhenThePeriodGrows() {
        var activity = new EventActivity();
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        for (int minute = 0; minute < 5000; minute++) { activity.Add(start.AddMinutes(minute * 7)); }
        activity.Add(start.AddDays(-400));

        double[] parts = activity.Totals(activity.First!.Value, activity.Last!.Value, 60);

        Assert.Equal(60, parts.Length);
        Assert.Equal(5001, parts.Sum());
        Assert.Equal(1, parts[0]);
    }

    private static IReadOnlyList<EventDetectionFinding> FixtureFindings() => EventDetectionEngine.Evaluate(
        EventDetectionCatalog.GetBuiltInFixtures().SelectMany(static fixture => fixture.Observations).ToArray(),
        EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules())).Findings
        .Where(static finding => finding.Status == EventDetectionFindingStatus.Matched).ToArray();

    private static string Render(IWidget view) => Terminal.Render(view, TerminalProfile.Fixed(160, 60, ColorDepth.None, mode: OutputMode.Plain)).ToPlainText();

    private static EventReportRow Security(int eventId, int second, params (string Name, object? Value)[] values) => new() {
        Type = "Generic", Provider = "Microsoft-Windows-Security-Auditing", EventId = eventId, RecordId = second + 1, SourceComputer = "DC01.corp.example.com",
        TimeCreated = new DateTime(2026, 8, 16, 10, 0, 0, DateTimeKind.Utc).AddSeconds(second),
        SourceLog = "Security", Message = "Synthetic event", Values = values.ToDictionary(static item => item.Name, static item => item.Value)
    };

    private static EventObject Event(int id, string message, string computer = "DC01") => new(new MessageRecord(id, message, computer), computer, EventReadMode.StructuredDataAndMessage);

    private sealed class MessageRecord : EventRecord {
        private readonly int _id;
        private readonly string _message;

        internal MessageRecord(int id, string message, string computer) {
            MachineName = computer;
            _id = id;
            _message = message;
        }

        public override string ProviderName => "[bold]Contoso[/]";
        public override string LogName => "Application";
        public override string MachineName { get; }
        public override int Id => 100 + _id % 2;
        public override byte? Level => 4;
        public override int? Task => 0;
        public override long? Keywords => 0;
        public override IEnumerable<string> KeywordsDisplayNames => Array.Empty<string>();
        public override short? Opcode => 0;
        public override string OpcodeDisplayName => string.Empty;
        public override string TaskDisplayName => string.Empty;
        public override Guid? ProviderId => null;
        public override Guid? ActivityId => null;
        public override Guid? RelatedActivityId => null;
        public override int? ProcessId => 1;
        public override int? ThreadId => 1;
        public override string LevelDisplayName => "Information";
        public override IList<EventProperty> Properties => Array.Empty<EventProperty>();
        public override DateTime? TimeCreated => new DateTime(2026, 8, 16, 10, 0, 0, DateTimeKind.Utc).AddSeconds(_id);
        public override int? Qualifiers => null;
        public override long? RecordId => _id;
        public override byte? Version => 0;
        public override SecurityIdentifier UserId => null!;
        public override EventBookmark Bookmark => null!;
        public override string FormatDescription() => _message;
        public override string FormatDescription(IEnumerable<object> values) => _message;
        public override string ToXml() => "<Event><EventData /></Event>";
    }
}

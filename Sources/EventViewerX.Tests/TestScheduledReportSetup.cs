using System.Security.AccessControl;
using System.Security.Principal;
using System.Xml.Linq;
using EventViewerX.Reporting.Scheduling;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestScheduledReportSetup : IDisposable {
    private readonly ScheduledReportFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Theory]
    [InlineData("AD changes", true)]
    [InlineData("a_b-c.d 1", true)]
    [InlineData("", false)]
    [InlineData(" lead", false)]
    [InlineData("trail ", false)]
    [InlineData("trail.", false)]
    [InlineData("..", false)]
    [InlineData("a..b", false)]
    [InlineData(@"a\b", false)]
    [InlineData("a/b", false)]
    [InlineData("a'; exit; '", false)]
    [InlineData("line\nbreak", false)]
    [InlineData("CON", false)]
    [InlineData("nul.txt", false)]
    [InlineData("Zmiany\u2019", false)]
    public void ANameIsSafeInPathsAndCommands(string name, bool isAllowed) =>
        Assert.Equal(isAllowed, Record.Exception(() => ScheduledReportPlanValidator.RequireName(name)) == null);

    [Fact]
    public async Task ThePasswordStaysOutOfPlanOutputAndErrors() {
        using var server = new LoopbackSmtpServer();
        ScheduledReportPlan plan = _fixture.Plan(server);
        plan.Deliveries.Mail!.Tls = true;
        plan.Deliveries.Mail.UserName = "evx";
        var scheduler = new FakeScheduler();
        ScheduledReportManager manager = Manager(scheduler);

        ScheduledReportRegistrationResult result = await manager.RegisterAsync(plan, new ScheduledReportRegistration { ModuleFolder = _fixture.Folder, MailPassword = "Pa55word-test" });

        Assert.False(result.Test!.Succeeded);
        byte[] secret = File.ReadAllBytes(Path.Combine(_fixture.Folder, "setup", "AD changes", "mail.bin"));
        Assert.Equal("Pa55word-test", MachineSecret.Unprotect(secret));
        string written = string.Concat(Directory.GetFiles(_fixture.Folder, "*", SearchOption.AllDirectories).Select(File.ReadAllText)) +
            result.Test.Error + System.Text.Json.JsonSerializer.Serialize(result.Report) + string.Concat(scheduler.Xml.Values);
        Assert.DoesNotContain("Pa55word-test", written);
        Assert.DoesNotContain(Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("Pa55word-test")), written);
    }

    [Fact]
    public async Task AChangeThatFailsItsTestKeepsTheEarlierReport() {
        var scheduler = new FakeScheduler();
        ScheduledReportManager manager = Manager(scheduler);
        var options = new ScheduledReportRegistration { ModuleFolder = _fixture.Folder };
        ScheduledReportRegistrationResult first = await manager.RegisterAsync(_fixture.Plan(), options);
        Assert.True(first.Report.IsScheduled, first.Test!.Error);
        string task = scheduler.Xml["AD changes"];

        ScheduledReportPlan broken = _fixture.Plan();
        File.WriteAllText(Path.Combine(_fixture.Folder, "file"), "");
        broken.Deliveries.Folder!.Path = Path.Combine(_fixture.Folder, "file");
        broken.Trigger.At = TimeSpan.FromHours(9);
        ScheduledReportRegistrationResult second = await manager.RegisterAsync(broken, options);

        Assert.False(second.IsApplied);
        Assert.Contains("wasn't saved", second.Test!.Error);
        Assert.Equal(_fixture.Saved, manager.Get("AD changes").SaveTo);
        Assert.Equal(task, Assert.Single(scheduler.Xml).Value);
    }

    [Theory]
    [InlineData(3, 1.5)]
    [InlineData(0.5, -0.25)]
    public async Task TheFirstReportStartsWithTheRegistrationOrOnePeriodBefore(double firstRun, double eventTime) {
        await Manager(new FakeScheduler()).RegisterAsync(_fixture.Plan(), new ScheduledReportRegistration { ModuleFolder = _fixture.Folder });
        DateTime now = DateTime.UtcNow;
        _fixture.Logs.Add("DC1", 1, now.AddDays(eventTime));
        _fixture.Now = now.AddDays(firstRun);

        await _fixture.RunAsync();

        Assert.Equal(new long[] { 1 }, _fixture.LastReport);
    }

    [Fact]
    public async Task AChangeThatIsInUseIsNotCalledFailedWhenTheOldResultIsOpen() {
        ScheduledReportManager manager = Manager(new FakeScheduler());
        var options = new ScheduledReportRegistration { ModuleFolder = _fixture.Folder };
        await manager.RegisterAsync(_fixture.Plan(), options);
        ScheduledReportPlan changed = _fixture.Plan();
        changed.Trigger.At = TimeSpan.FromHours(9);

        ScheduledReportRegistrationResult result;
        using (File.OpenRead(Path.Combine(_fixture.Store.Root, "AD changes", "state", "test.json"))) { result = await manager.RegisterAsync(changed, options); }

        Assert.True(result.IsApplied);
        Assert.Equal("Every day at 09:00", result.Report.Schedule);
        Assert.False(_fixture.Store.HasNew("AD changes"));
    }

    [Fact]
    public async Task AReportThatCannotBeRemovedStaysComplete() {
        var scheduler = new FakeScheduler();
        ScheduledReportManager manager = Manager(scheduler);
        await manager.RegisterAsync(_fixture.Plan(), new ScheduledReportRegistration { ModuleFolder = _fixture.Folder });

        using (File.OpenRead(Path.Combine(_fixture.Store.Root, "AD changes", "state", "test.json"))) {
            Assert.Contains("wasn't removed", Assert.Throws<IOException>(() => manager.Unregister("AD changes")).Message);
        }

        Assert.True(manager.Get("AD changes").IsScheduled);
        manager.Unregister("AD changes");
        Assert.Empty(scheduler.Xml);
        Assert.Empty(Directory.GetFileSystemEntries(_fixture.Store.Root));
    }

    [Fact]
    public async Task ANewReportThatFailsItsTestIsKeptWithoutASchedule() {
        var scheduler = new FakeScheduler();
        ScheduledReportManager manager = Manager(scheduler);
        _fixture.Logs.Unreadable.Add("DC1");

        ScheduledReportRegistrationResult result = await manager.RegisterAsync(_fixture.Plan(), new ScheduledReportRegistration { ModuleFolder = _fixture.Folder });

        Assert.Contains("Event Log Readers", result.Test!.Error);
        Assert.Empty(scheduler.Xml);
        ScheduledReportInfo info = manager.Get("AD changes");
        Assert.Equal(("Not scheduled", "Test failed"), (info.Schedule, info.LastResult));

        manager.Unregister("AD changes");
        Assert.Empty(manager.GetNames());
        Assert.Throws<FileNotFoundException>(() => manager.Unregister("AD changes"));
        // -WhatIf asks this before it says what would be removed.
        Assert.Throws<FileNotFoundException>(() => manager.RequireExisting("AD changes"));
    }

    [Fact]
    public async Task AReportCannotBeChangedWhileItsNewSetupIsTested() {
        var scheduler = new FakeScheduler();
        ScheduledReportManager manager = Manager(scheduler);
        var options = new ScheduledReportRegistration { ModuleFolder = _fixture.Folder };
        Action test = scheduler.Run;
        var refused = new List<Exception?>();
        scheduler.Run = () => {
            refused.Add(Record.Exception(() => manager.RegisterAsync(_fixture.Plan(), options).GetAwaiter().GetResult()));
            refused.Add(Record.Exception(() => manager.Unregister("AD changes")));
            ScheduledReportPlan other = _fixture.Plan();
            other.Name = "Other report";
            refused.Add(Record.Exception(() => manager.RegisterAsync(other, options).GetAwaiter().GetResult()));
            test();
        };

        ScheduledReportRegistrationResult result = await manager.RegisterAsync(_fixture.Plan(), options);

        Assert.All(refused, static exception => Assert.Contains("being registered or removed", Assert.IsType<InvalidOperationException>(exception).Message));
        Assert.True(result.IsApplied);
        manager.Unregister("AD changes");
        Assert.Empty(Directory.GetFileSystemEntries(_fixture.Store.Root));
    }

    [Fact]
    public async Task ATestThatNeverStartsIsStillShownLater() {
        var scheduler = new FakeScheduler();
        ScheduledReportManager manager = Manager(scheduler);
        scheduler.Run = static () => { };

        await manager.RegisterAsync(_fixture.Plan(), new ScheduledReportRegistration { ModuleFolder = _fixture.Folder });

        ScheduledReportInfo info = manager.Get("AD changes");
        Assert.Equal("Test failed", info.LastResult);
        Assert.Contains("before it could create the report", info.LastError);
    }

    [Fact]
    public async Task ATestedSetupWaitsUntilTheTestProcessHasEnded() {
        _fixture.Store.WriteNew(new ScheduledReportSetup(_fixture.Plan(), null, null));
        IDisposable test = _fixture.Store.Lock("AD changes");
        Task end = Task.Run(async () => {
            await Task.Delay(300);
            test.Dispose();
        });

        _fixture.Store.ActivateNew("AD changes", static () => { });

        await end;
        Assert.True(_fixture.Store.Exists("AD changes"));
    }

    [Fact]
    public void ASetupWhosePermissionsCannotBeSetIsNotScheduled() {
        var guard = new ScheduledReportFixture.OpenGuard();
        var store = new ScheduledReportStore(Path.Combine(_fixture.Folder, "other"), guard);
        store.WriteNew(new ScheduledReportSetup(_fixture.Plan(), null, null));
        guard.Fails = true;
        bool isScheduled = false;

        Assert.Throws<UnauthorizedAccessException>(() => store.ActivateNew("AD changes", () => isScheduled = true));

        Assert.False(isScheduled);
        Assert.False(store.Exists("AD changes"));
    }

    [Fact]
    public void TheTaskRunsOnlyTheNamedReportOfTheModule() {
        ScheduledReportPlan plan = _fixture.Plan();
        plan.RunAs = @"CONTOSO\evx$";
        plan.Trigger = new ScheduledReportTrigger { At = TimeSpan.FromHours(7.5), Days = new[] { DayOfWeek.Friday, DayOfWeek.Monday } };
        // 4 March 2026 is a Wednesday.
        XElement task = XElement.Parse(ScheduledReportTask.CreateXml(plan, @"C:\Module's & more\PSEventViewer.psd1", testNew: false, new DateTime(2026, 3, 4, 8, 0, 0)));
        string Value(string name) => task.Descendants().Single(item => item.Name.LocalName == name).Value;

        Assert.Equal("2026-03-06T07:30:00", Value("StartBoundary"));
        Assert.Equal(new[] { "Monday", "Friday" }, task.Descendants().Single(static item => item.Name.LocalName == "DaysOfWeek").Elements().Select(static day => day.Name.LocalName));
        Assert.Equal((@"CONTOSO\evx$", "Password"), (Value("UserId"), Value("LogonType")));
        Assert.EndsWith(@"\System32\WindowsPowerShell\v1.0\powershell.exe", Value("Command"), StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"Import-Module -Name 'C:\Module''s & more\PSEventViewer.psd1' -ErrorAction Stop; Invoke-EVXReport -Name 'AD changes' -Scheduled -ErrorAction Stop", Value("Arguments"));
        Assert.Equal(("IgnoreNew", "true", "PT4H"), (Value("MultipleInstancesPolicy"), Value("StartWhenAvailable"), Value("ExecutionTimeLimit")));
    }

    [Theory]
    [InlineData("O:BAD:(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)(A;OICI;0x1200a9;;;BU)", null)]
    // Rules that apply only to what is created later say nothing about this folder.
    [InlineData("O:SYD:(A;OICI;FA;;;SY)(A;OICIIO;GA;;;CO)", null)]
    [InlineData("O:BAD:(A;OICI;FA;;;BA)(A;;0x100116;;;BU)", "can change")]
    [InlineData("O:BAD:(A;OICI;FA;;;BA)(A;;WD;;;AU)", "can change")]
    [InlineData("O:BUD:(A;OICI;FA;;;BA)", "is the owner of")]
    [InlineData("O:BAD:(A;OICI;FA;;;BA)(A;OICI;0x1301bf;;;S-1-5-21-1-2-3-1105)", "can change")]
    public void OnlyAdministratorsMayBeAbleToChangeAFolder(string sddl, string? weakness) {
        var security = new DirectorySecurity();
        security.SetSecurityDescriptorSddlForm(sddl);
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        string? found = AdministratorOnlyAccess.FindWeakness(security, null, identity);
        if (weakness == null) { Assert.Null(found); } else { Assert.EndsWith(weakness, found); }
    }

    [Fact]
    public void AFolderOfANormalUserIsRefusedForTheSetupAndTheModule() {
        // The account of the test owns its temporary folder, or can at least change it.
        var security = new DirectorySecurity();
        security.SetAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.Modify, AccessControlType.Allow));
        string root = Path.Combine(_fixture.Folder, "root");
        new DirectoryInfo(root).Create(security);
        File.WriteAllText(Path.Combine(root, "PSEventViewer.psd1"), "");

        Assert.Contains("aren't safe to use", Assert.Throws<UnauthorizedAccessException>(() => new ScheduledReportGuard().Verify(root, null)).Message);
        Assert.Contains("-Scope AllUsers", Assert.Throws<UnauthorizedAccessException>(() => ScheduledReportModule.RequireSafe(root)).Message);
    }

    private ScheduledReportManager Manager(FakeScheduler scheduler) {
        var manager = new ScheduledReportManager(_fixture.Store, scheduler, _fixture.Logs, static _ => { }, TimeSpan.FromSeconds(30), TimeSpan.FromMilliseconds(10));
        scheduler.Run = () => manager.RunNewSetupAsync("AD changes", CancellationToken.None).GetAwaiter().GetResult();
        return manager;
    }
}

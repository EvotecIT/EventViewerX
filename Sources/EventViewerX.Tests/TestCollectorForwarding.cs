using System.Security.Principal;
using System.Xml.Linq;
using Xunit;

namespace EventViewerX.Tests;

public class TestCollectorForwarding {
    private const string Collector = "wec01.contoso.com";
    private const string NoForwarder = "O:BAG:SYD:(A;;0xf0005;;;SY)(A;;0x5;;;BA)(A;;0x1;;;S-1-5-32-573)";
    private static readonly string Policy = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector);

    [Fact]
    public void DisablingRestoresWhatTheComputerHadBefore() {
        var host = new FakeHost { StartMode = "Manual", Running = false };
        host.Policy["1"] = "Server=http://other.contoso.com:5985/wsman/SubscriptionManager/WEC,Refresh=60";
        string access = host.Access["Security"];

        Enable(host).Apply();

        Assert.Equal(("Automatic", true), (host.StartMode, host.Running));
        Assert.Equal(Policy, host.Policy["2"]);
        Assert.True(EventForwardingSourceManager.CanForward(host.Access["Security"]));
        Assert.False(Enable(host).HasChanges);

        Disable(host, "WEC01").Apply();
        Assert.Equal(new[] { "1" }, host.Policy.Keys);
        Assert.True(host.Running);

        Disable(host, null).Apply();
        Assert.Empty(host.Policy);
        Assert.Empty(host.Record);
        Assert.Equal(("Manual", false), (host.StartMode, host.Running));
        Assert.Equal(access, host.Access["Security"]);
    }

    [Theory]
    [InlineData("https://wec01.contoso.com:5986", 5986, 60, "Server=https://wec01.contoso.com:5986/wsman/SubscriptionManager/WEC,Refresh=900,IssuerCA=AB12")]
    [InlineData("https://wec01.contoso.com:5986", 5986, 120, "Server=https://wec01.contoso.com:5986/wsman/SubscriptionManager/WEC,Refresh=120,IssuerCA=AB12")]
    [InlineData("https://wec01.contoso.com:7000", 5986, 60, "Server=https://wec01.contoso.com:5986/wsman/SubscriptionManager/WEC,Refresh=900,IssuerCA=AB12")]
    [InlineData("http://wec01.contoso.com:5985", 5986, 60, "Server=https://wec01.contoso.com:5986/wsman/SubscriptionManager/WEC,Refresh=60")]
    public void EnablingAgainKeepsTheOptionsOfTheEntry(string server, int port, int refresh, string expected) {
        var host = new FakeHost();
        host.Policy["1"] = $"Server={server}/wsman/SubscriptionManager/WEC,Refresh=900,IssuerCA=AB12";

        Enable(host, CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTPS", port, refresh)).Apply();

        Assert.Equal(expected, Assert.Single(host.Policy).Value);
    }

    [Fact]
    public void DisablingLeavesSettingsAloneThatWereNotMadeHere() {
        var host = new FakeHost();
        host.Access["Security"] = EventForwardingSourceManager.AddForwarder(NoForwarder);
        host.Policy["1"] = Policy;
        string access = host.Access["Security"];

        Assert.False(Enable(host).HasChanges);
        Disable(host, Collector).Apply();

        Assert.Equal(access, host.Access["Security"]);
        Assert.Equal(("Automatic", true), (host.StartMode, host.Running));
    }

    [Theory]
    [InlineData(5985)]
    [InlineData(80)]
    public void UninstallBringsBackTheEntryThatWasThere(int port) {
        var host = new FakeHost();
        string before = host.Policy["1"] = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTP", port);

        Enable(host).Apply();
        Assert.Equal(Policy, host.Policy["1"]);
        Undo(host).Apply();

        Assert.Equal(before, host.Policy["1"]);
        Assert.DoesNotContain(host.Record.Keys, static key => key.StartsWith("Policy:", StringComparison.Ordinal));
    }

    [Fact]
    public void UninstallChangesOnlyItsOwnEntryAndPutsTheServiceBack() {
        var host = new FakeHost { StartMode = "Manual", Running = false };
        host.Policy["1"] = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTP", 80);
        host.Policy["2"] = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTP", 1234);
        string[] before = host.Policy.Values.ToArray();
        string access = host.Access["Security"];

        Enable(host).Apply();
        Undo(host).Apply();

        Assert.Equal(before, host.Policy.Values);
        Assert.Equal(("Manual", false, access), (host.StartMode, host.Running, host.Access["Security"]));
        Assert.Empty(host.Record);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void UndoingOneCollectorKeepsWhatAnotherNeeds(bool existingFirst) {
        const string other = "wec02.contoso.com";
        string otherPolicy = CollectorSourcePolicy.BuildSubscriptionManagerValue(other);
        var host = new FakeHost { StartMode = "Manual", Running = false };
        host.Policy["1"] = otherPolicy;
        string access = host.Access["Security"];
        foreach (string policy in existingFirst ? new[] { otherPolicy, Policy } : new[] { Policy, otherPolicy }) { Enable(host, policy).Apply(); }

        Undo(host).Apply();
        Assert.Equal(new[] { otherPolicy }, host.Policy.Values);
        Assert.Equal(("Automatic", true), (host.StartMode, host.Running));
        Assert.True(EventForwardingSourceManager.CanForward(host.Access["Security"]));

        Undo(host, other).Apply();
        Assert.Equal(new[] { otherPolicy }, host.Policy.Values);
        Assert.Equal(("Manual", false, access), (host.StartMode, host.Running, host.Access["Security"]));
        Assert.Empty(host.Record);
    }

    [Theory]
    [InlineData("wec02.contoso.com")]
    [InlineData(Collector)]
    public void EntryThatSomeoneElseReplacedIsNotUndone(string collector) {
        var host = new FakeHost();
        Enable(host).Apply();
        string replaced = host.Policy["1"] = CollectorSourcePolicy.BuildSubscriptionManagerValue(collector, "HTTPS");

        Undo(host, collector).Apply();

        Assert.Equal(replaced, host.Policy["1"]);
        Assert.True(EventForwardingSourceManager.CanForward(host.Access["Security"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SubscriptionLeavesWhatWasSetUpWithoutIt(bool standaloneFirst) {
        var host = new FakeHost();
        Enable(host, standalone: standaloneFirst).Apply();
        Enable(host, standalone: !standaloneFirst).Apply();

        Undo(host).Apply();

        Assert.Equal(new[] { Policy }, host.Policy.Values);
        Assert.True(EventForwardingSourceManager.CanForward(host.Access["Security"]));

        Disable(host, Collector).Apply();
        Assert.Empty(host.Policy);
        Assert.Empty(host.Record);
        Assert.False(EventForwardingSourceManager.CanForward(host.Access["Security"]));
    }

    [Fact]
    public void EntryThatASubscriptionReplacedComesBackWithItsSettings() {
        var host = new FakeHost();
        Enable(host, standalone: true).Apply();
        Enable(host, CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTPS")).Apply();

        Undo(host).Apply();

        Assert.Equal(new[] { Policy }, host.Policy.Values);
        Assert.True(EventForwardingSourceManager.CanForward(host.Access["Security"]));
        Disable(host, Collector).Apply();
        Assert.Empty(host.Record);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FailedReplacementStillKnowsTheFirstValue(bool retry) {
        string first = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTP", 80), https = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTPS");
        var host = new FakeHost();
        host.Policy["1"] = first;
        Enable(host).Apply();
        host.FailPolicy = true;
        Assert.Throws<InvalidOperationException>(() => Enable(host, https).Apply());
        host.FailPolicy = false;
        if (retry) { Enable(host, https).Apply(); }

        Undo(host).Apply();

        Assert.Equal(first, host.Policy["1"]);
        Assert.Empty(host.Record);
    }

    [Fact]
    public void EntryTakenDuringAnEarlierStepIsNotOverwritten() {
        var host = new FakeHost();
        string other = CollectorSourcePolicy.BuildSubscriptionManagerValue("wec02.contoso.com");
        host.OnAccessWritten = () => host.Policy["1"] = other;

        Assert.Throws<InvalidOperationException>(() => Enable(host).Apply());

        Assert.Equal(new[] { other }, host.Policy.Values);
    }

    [Fact]
    public void ValueThatChangedAfterThePreviewIsNotReplaced() {
        var host = new FakeHost();
        host.Policy["1"] = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTP", 80);
        EventForwardingPlan plan = Enable(host);
        string later = host.Policy["1"] = CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, "HTTP", 1234);

        Assert.Throws<InvalidOperationException>(() => plan.Apply());

        Assert.Equal(later, host.Policy["1"]);
    }

    [Fact]
    public void SettingsThatAnExistingEntryNeedsWithoutASubscriptionStay() {
        var host = new FakeHost { StartMode = "Manual", Running = false };
        host.Policy["1"] = Policy;
        Enable(host, standalone: true).Apply();

        Undo(host).Apply();

        Assert.Equal(("Automatic", true), (host.StartMode, host.Running));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyCollectorsThatWereThereBeforeDoWithoutTheSettings(bool before) {
        var host = new FakeHost { StartMode = "Manual", Running = false };
        string other = CollectorSourcePolicy.BuildSubscriptionManagerValue("wec02.contoso.com");
        if (before) { host.Policy["9"] = other; }
        Enable(host).Apply();
        host.Policy["9"] = other;

        Undo(host).Apply();

        Assert.Equal(new[] { other }, host.Policy.Values);
        Assert.Equal(before ? ("Manual", false) : ("Automatic", true), (host.StartMode, host.Running));
        Assert.Equal(before, host.Record.Count == 0);
    }

    [Fact]
    public void StartThatSomeoneChoseLaterStays() {
        var host = new FakeHost { StartMode = "Manual" };
        Enable(host).Apply();
        host.StartMode = "Disabled";

        Undo(host).Apply();

        Assert.Equal("Disabled", host.StartMode);
        Assert.Empty(host.Record);
    }

    [Fact]
    public void AnotherSubscriptionWithTheSameNameIsNotOurs() {
        string ours = SourceInitiated("O:NSG:BAD:(A;;GA;;;S-1-5-21-1-2-3-515)S:");

        Assert.Equal(CollectorSubscriptionManager.ContentOf(ours), CollectorSubscriptionManager.ContentOf(SourceInitiated("O:NSG:BAD:(A;;GA;;;S-1-5-21-1-2-3-516)S:")));
        Assert.NotEqual(CollectorSubscriptionManager.ContentOf(ours), CollectorSubscriptionManager.ContentOf(ours.Replace("System", "Application")));
    }

    [Fact]
    public void CreatingNeverUpdatesASubscriptionThatAppearedMeanwhile() {
        var wec = new FakeCollector(SourceInitiated("O:NSG:BAD:(A;;GA;;;S-1-5-21-1-2-3-515)S:"));

        Assert.Throws<InvalidOperationException>(() => CollectorSubscriptionManager.ApplyCollectorSubscriptionXmlCore(
            "Lab", SourceInitiated("O:NSG:BAD:(A;;GA;;;S-1-5-21-1-2-3-516)S:"), static _ => new CollectorSubscriptionSnapshot(), wec.Run, default, createOnly: true));

        Assert.Empty(wec.Updates);
    }

    [Fact]
    public void EmptyCollectorNameDoesNotMeanAll() =>
        Assert.Throws<ArgumentException>(() => EventForwardingSourceManager.PlanDisable(null, "  "));

    [Fact]
    public void EntryThatIsNoTextKeepsItsNumber() {
        var host = new FakeHost();
        host.Policy["1"] = string.Empty;

        Enable(host).Apply();

        Assert.Equal(Policy, host.Policy["2"]);
    }

    [Fact]
    public void ServiceThatNeverStartedCanBeUndone() {
        var host = new FakeHost { StartMode = "Manual", Running = false, FailRestart = true };
        Assert.Throws<InvalidOperationException>(() => Enable(host).Apply());

        Undo(host).Apply();

        Assert.Equal(("Manual", false), (host.StartMode, host.Running));
        Assert.Empty(host.Record);
    }

    [Fact]
    public void OutdatedPlanDoesNotOverwriteAnotherCollector() {
        var host = new FakeHost();
        EventForwardingPlan first = Enable(host), second = Enable(host, CollectorSourcePolicy.BuildSubscriptionManagerValue("wec02.contoso.com"));
        first.Apply();

        // The log is readable by now, so this is not what was shown any more.
        Assert.Throws<InvalidOperationException>(() => second.Apply());
        Assert.Equal(new[] { Policy }, host.Policy.Values);
        Enable(host, CollectorSourcePolicy.BuildSubscriptionManagerValue("wec02.contoso.com")).Apply();
        Assert.Equal(Policy, host.Policy["1"]);

        // This plan would stop the service, which the new collector needs.
        EventForwardingPlan undo = Undo(host);
        Enable(host, CollectorSourcePolicy.BuildSubscriptionManagerValue("wec03.contoso.com")).Apply();
        host.Policy["1"] = CollectorSourcePolicy.BuildSubscriptionManagerValue("wec04.contoso.com");
        Assert.Contains("changed in the meantime", Assert.Throws<InvalidOperationException>(() => undo.Apply()).Message);
        Assert.Equal(3, host.Policy.Count);
    }

    [Fact]
    public void FailedRestartIsFinishedByTheNextAttempt() {
        var host = new FakeHost { FailRestart = true };
        Assert.Throws<InvalidOperationException>(() => Enable(host).Apply());
        Assert.False(host.Running);

        host.FailRestart = false;
        Enable(host).Apply();
        Assert.True(host.Running);
        Assert.False(Enable(host).HasChanges);

        // The service ran before all this, so it must run afterwards.
        host.FailRestart = true;
        Assert.Throws<InvalidOperationException>(() => Undo(host).Apply());
        host.FailRestart = false;
        Undo(host).Apply();
        Assert.True(host.Running);
        Assert.Empty(host.Record);
    }

    [Fact]
    public void ShortCollectorNameThatFitsTwoIsRefused() {
        var host = new FakeHost();
        host.Policy["1"] = Policy;
        host.Policy["2"] = CollectorSourcePolicy.BuildSubscriptionManagerValue("wec01.fabrikam.com");

        Assert.Contains("wec01.fabrikam.com", Assert.Throws<ArgumentException>(() => Disable(host, "WEC01")).Message);
        Disable(host, Collector).Apply();
        Assert.Equal(new[] { "2" }, host.Policy.Keys);
    }

    [Fact]
    public void LogThatDeniesTheForwarderIsReportedBeforeAnythingChanges() {
        var host = new FakeHost();
        host.Access["Security"] = "O:BAG:SYD:(D;;0x1;;;NS)(A;;0x1;;;AU)";

        Assert.Contains("Security", Assert.Throws<InvalidOperationException>(() => Enable(host)).Message);
    }

    [Fact]
    public void RunningForwarderReadsTheSettingAfterItIsWritten() {
        var host = new FakeHost();

        Enable(host).Apply();

        Assert.Equal(1, host.PoliciesAtRefresh);
    }

    [Fact]
    public void FailureNamesTheChangeAndWhatWasAlreadyDone() {
        var host = new FakeHost { FailPolicy = true };

        var exception = Assert.Throws<InvalidOperationException>(() => Enable(host).Apply());

        Assert.StartsWith($"Could not send events to {Collector}. No access. Already done: Let the forwarding service read the Security log.", exception.Message);
    }

    [Theory]
    [InlineData("O:BAG:SYD:(A;;0x1;;;NS)", true)]
    [InlineData("O:BAG:SYD:(A;;0x3;;;AU)", true)]
    [InlineData("O:BAG:SYD:(D;;0x1;;;NS)(A;;0x1;;;AU)", false)]
    [InlineData("O:BAG:SYD:(A;;0x2;;;NS)", false)]
    [InlineData(NoForwarder, false)]
    [InlineData(null, true)]
    public void ForwarderAccessFollowsTheLogRights(string? access, bool expected) =>
        Assert.Equal(expected, EventForwardingSourceManager.CanForward(access));

    [Fact]
    public void ComputersAreAddedAndRemovedWithoutTouchingTheOthers() {
        const string first = "S-1-5-21-1-2-3-1001", second = "S-1-5-21-1-2-3-1002";
        var wec = new FakeCollector(SourceInitiated(CollectorSourcePolicy.BuildAllowedSourceSddl(new[] { first })));

        wec.Change(add: "DC02", sid: second).Apply();
        Assert.Equal(new[] { first, second }, wec.Sids());
        Assert.False(wec.Change(add: "DC02", sid: second).HasChanges);

        // Another tool can list a computer twice. Every entry allows it, so all of them are removed.
        wec.Allow($"(A;;GR;;;{second})");
        Assert.Equal(new[] { first, second, second }, wec.Sids());
        // An earlier attempt removed only one of them.
        wec.Change(remove: "DC02", sid: second).Apply();
        wec.Change(remove: "DC01", sid: first).Apply();
        Assert.Empty(wec.Sids());

        // Windows refuses an update that names the type.
        Assert.All(wec.Updates, static xml => Assert.DoesNotContain("SubscriptionType", xml));
        var missing = Assert.Throws<InvalidOperationException>(() => wec.Change(remove: "DC02", sid: second));
        Assert.Contains("DC02 is not listed", missing.Message);
    }

    [Fact]
    public void ComputerCannotJoinASubscriptionThatDoesNotExist() {
        EventForwardingPlan Plan() => CollectorSubscriptionManager.PlanSourceChange("nope", new[] { "DC01" }, null, static _ => null,
            static (_, _) => throw new InvalidOperationException("Failed to open subscription. Error = 0x6ba. The RPC server is unavailable."), static _ => "S-1-5-21-1-2-3-1001", default);

        Assert.Contains("There is no subscription named 'nope'", Assert.ThrowsAny<Exception>(() => Plan()).Message);
    }

    [Fact]
    public void ShortNameNeverRemovesComputersOfSeveralDomains() {
        static string Listing(params string[] computers) => new CollectorSubscriptionDefinition {
            SubscriptionId = "Lab", SubscriptionType = CollectorSubscriptionType.CollectorInitiated, Sources = computers.Select(static computer => new CollectorSubscriptionSource(computer)).ToArray(),
            QueryXml = "<QueryList><Query Id=\"0\"><Select Path=\"System\">*</Select></Query></QueryList>"
        }.ToXml();
        var two = new FakeCollector(Listing("SRV01.a.example", "SRV01.b.example"));

        var exception = Assert.Throws<ArgumentException>(() => two.Change(remove: "SRV01", sid: string.Empty));
        Assert.Contains("SRV01.b.example", exception.Message);
        two.Change(remove: "srv01.a.example", sid: string.Empty).Apply();
        string left = Assert.Single(two.Updates);
        Assert.DoesNotContain("SRV01.a.example", left);
        Assert.Contains("SRV01.b.example", left);

        // An entry that is written exactly like that is the one meant. It couldn't be removed otherwise.
        var exact = new FakeCollector(Listing("SRV01", "SRV01.a.example", "SRV01.b.example"));
        exact.Change(remove: "SRV01", sid: string.Empty).Apply();
        Assert.Equal(new[] { "SRV01.a.example", "SRV01.b.example" }, XDocument.Parse(Assert.Single(exact.Updates)).Descendants()
            .Where(static item => item.Name.LocalName == "Address").Select(static item => item.Value));

        var one = new FakeCollector(Listing("SRV01.a.example", "SRV02.a.example"));
        one.Change(remove: "SRV01", sid: string.Empty).Apply();
        Assert.DoesNotContain("SRV01", Assert.Single(one.Updates));
    }

    [Fact]
    public void ComputersAddedMeanwhileStay() {
        const string first = "S-1-5-21-1-2-3-1001", second = "S-1-5-21-1-2-3-1002", third = "S-1-5-21-1-2-3-1003";
        var wec = new FakeCollector(SourceInitiated(CollectorSourcePolicy.BuildAllowedSourceSddl(new[] { first })));
        EventForwardingPlan one = wec.Change(add: "DC02", sid: second), two = wec.Change(add: "DC03", sid: third);

        one.Apply();
        two.Apply();

        Assert.Equal(new[] { first, second, third }, wec.Sids());
    }

    [Fact]
    public void LogsOfASubscriptionLeaveOutComments() {
        XDocument definition = XDocument.Parse(SourceInitiated(CollectorSourcePolicy.BuildAllowedSourceSddl(new[] { "S-1-5-21-1-2-3-1001" }))
            .Replace("<Select", "<!-- <Select Path=\"Security\">*</Select> --><Select"));

        Assert.Equal(new[] { "System" }, EventForwardingCheck.LogsOf(definition));
    }

    [Fact]
    public void ExistingSubscriptionKeepsItsType() {
        var wec = new FakeCollector(SourceInitiated(CollectorSourcePolicy.BuildAllowedSourceSddl(new[] { "S-1-5-21-1-2-3-1001" })));
        var pull = new CollectorSubscriptionDefinition {
            SubscriptionId = "Lab", SubscriptionType = CollectorSubscriptionType.CollectorInitiated,
            QueryXml = "<QueryList><Query Id=\"0\"><Select Path=\"System\">*</Select></Query></QueryList>", Sources = new[] { new CollectorSubscriptionSource("DC01") }
        };

        Assert.Throws<NotSupportedException>(() =>
            CollectorSubscriptionManager.ApplyCollectorSubscription(pull, static _ => new CollectorSubscriptionSnapshot(), wec.Run, default));
        Assert.Empty(wec.Updates);
    }

    [Theory]
    [InlineData("D:(A;;GX;;;S-1-5-80-569256582-2953403351-2909559716-1301513147-412116970)", false)]
    [InlineData("D:(A;;GX;;;S-1-5-80-4059739203-877974739-1245631912-527174227-2996563517)", true)]
    [InlineData("D:(D;;GX;;;S-1-5-80-4059739203-877974739-1245631912-527174227-2996563517)", false)]
    public void CollectorAddressIsBlockedUntilItsServiceIsAllowed(string access, bool allowed) {
        Assert.Equal(access, CollectorSubscriptionManager.AddressAccess($"  User: x\r\n      SDDL: {access}\r\n"));
        Assert.Equal(allowed, CollectorSubscriptionManager.AllowsCollector(access));
    }

    [Fact]
    public void AccessThatOthersGotLaterStaysWhenTheCollectorIsRemoved() {
        const string service = "(A;;GX;;;S-1-5-80-4059739203-877974739-1245631912-527174227-2996563517)", other = "(A;;GX;;;S-1-5-20)";

        string? left = CollectorSubscriptionManager.WithoutCollector("D:" + service + other);

        Assert.False(CollectorSubscriptionManager.AllowsCollector(left!));
        Assert.Contains("NS)", left);
        Assert.Null(CollectorSubscriptionManager.WithoutCollector("D:" + other));
        // Someone replaced it with more access.
        Assert.Null(CollectorSubscriptionManager.WithoutCollector("D:" + service.Replace("GX", "GA")));
    }

    [Fact]
    public void ServiceIsAskedOnlyOnceItHasSettled() {
        var states = new Queue<WindowsServiceState>(new[] {
            WindowsServiceState.StopPending, WindowsServiceState.Stopped, WindowsServiceState.StartPending, WindowsServiceState.Running
        });
        var asked = new List<WindowsServiceState>();
        WindowsServiceState current = 0;

        CollectorSubscriptionManager.Reach(WindowsServiceState.Running, WindowsServiceState.StartPending, "start",
            () => current = states.Dequeue(), () => asked.Add(current), "WinRM", TimeSpan.FromSeconds(10), default);
        Assert.Equal(new[] { WindowsServiceState.Stopped }, asked);

        // Windows refuses to stop a service that is stopped.
        CollectorSubscriptionManager.Reach(WindowsServiceState.Stopped, WindowsServiceState.StopPending, "stop",
            static () => WindowsServiceState.Stopped, static () => throw new InvalidOperationException(), "WinRM", TimeSpan.Zero, default);
    }

    [Fact]
    public void WindowsReportsItsServices() {
        Assert.Equal("Automatic", WindowsServiceControl.Read("EventLog", null)!.StartMode);
        Assert.Equal((true, true), CollectorSubscriptionManager.ReadServiceState("EventLog", default));
        Assert.Equal((false, false), CollectorSubscriptionManager.ReadServiceState("evx-no-such-service", default));
    }

    [Fact]
    public void ComputerIsRememberedUntilNobodyNeedsIt() {
        const string sid = "S-1-5-21-1-2-3-1001";
        var collector = new FakeHost();
        EventForwardingComputer.Remember(collector, "dc01.fabrikam.com", sid, Collector);
        EventForwardingComputer.Remember(collector, "dc01.fabrikam.com", sid, "events.contoso.com");

        EventForwardingComputer computer = Assert.Single(EventForwardingComputer.Read(collector.Record));
        Assert.Equal("dc01.fabrikam.com", computer.Name);
        Assert.Equal(new[] { Collector, "events.contoso.com" }, computer.Collectors);
        Assert.True(computer.IsNeeded(new[] { new CollectorSubscriptionSourceAccount("DC01", sid, false) }));
        Assert.True(computer.IsNeeded(new[] { new CollectorSubscriptionSourceAccount("Servers", "S-1-5-21-1-2-3-515", true) }));
        // A subscription that fetches events itself stores only names.
        Assert.True(computer.IsNeeded(new[] { new CollectorSubscriptionSourceAccount("dc01.fabrikam.com", null, false) }));
        // The same short name in another domain.
        Assert.False(computer.IsNeeded(new[] { new CollectorSubscriptionSourceAccount("DC01", "S-1-5-21-9-9-9-1001", false) }));

        EventForwardingComputer.Forget(collector, sid);
        Assert.Empty(collector.Record);
    }

    [Fact]
    public void GroupOfWhichNobodyReportsIsNotFine() {
        var group = new CollectorSubscriptionSourceAccount("Servers", "S-1-5-21-1-2-3-515", true);

        Assert.Equal(EventForwardingState.Waiting, EventForwardingCheck.NoGroupReports("Lab", new[] { group }, 0)!.State);
        Assert.Null(EventForwardingCheck.NoGroupReports("Lab", new[] { group }, 1));
    }

    [Fact]
    public void CheckExplainsWhyAComputerIsSilent() {
        var ready = new EventForwardingSourceStatus { Collectors = new[] { "WEC01" }, WinRmRunning = true };
        var active = new CollectorSubscriptionSourceRuntimeStatus { Address = "DC01", Status = "Active", LastErrorCode = 0 };

        Assert.Equal(EventForwardingState.Working, Check(active, ready).State);
        Assert.Equal(EventForwardingState.Waiting, Check(null, ready).State);
        Assert.Equal("The URL was not available", Check(null, ready, "The URL was not available").Problem);

        EventForwardingCheckResult notSet = Check(null, new EventForwardingSourceStatus { WinRmRunning = true });
        Assert.Contains("not set up", notSet.Problem);
        Assert.Equal($"Enable-EVXForwarding -ComputerName DC01 -Collector {Collector}", notSet.Fix);

        // The collector learns only later that the service has stopped.
        Assert.Equal(EventForwardingState.Problem, Check(active, new EventForwardingSourceStatus { Collectors = ready.Collectors }).State);

        // It reports, but the events of this log never arrive.
        ready.UnreadableLogs = new[] { "Security" };
        Assert.Equal(EventForwardingState.Problem, Check(active, ready).State);
        Assert.EndsWith("-LogName Security", Check(active, ready).Fix);

        // One log of several is often missing. A computer that has none of them sends nothing.
        ready.UnreadableLogs = Array.Empty<string>();
        ready.MissingLogs = new[] { "AD FS/Admin" };
        Assert.Equal(EventForwardingState.Problem, Check(active, ready).State);
        EventForwardingCheckResult some = EventForwardingCheck.Evaluate("Lab", "DC01", new[] { Collector }, string.Empty, listed: true, active, () => ready, static () => null, logCount: 2);
        Assert.Equal(EventForwardingState.Working, some.State);
        Assert.Contains("AD FS/Admin", some.Problem);

        EventForwardingCheckResult unreachable = EventForwardingCheck.Evaluate("Lab", "DC01", new[] { Collector }, string.Empty, listed: false, null, static () => throw new IOException("Not found."), static () => null);
        Assert.Equal(EventForwardingState.Unknown, unreachable.State);
        Assert.Contains("Not found.", unreachable.Problem);
    }

    [Fact]
    public void CheckForgetsRemovedComputersUnlessAGroupAllowsThem() {
        var dc = new CollectorSubscriptionSourceAccount("DC01", "S-1-5-21-1-2-3-1001", false);
        var group = new CollectorSubscriptionSourceAccount("Domain Controllers", "S-1-5-21-1-2-3-516", true);
        string[] reported = { "dc01.contoso.com", "old.contoso.com" };

        Assert.Equal(new[] { "dc01.contoso.com" }, EventForwardingCheck.ExpectedComputers(new[] { dc }, reported));
        Assert.Equal(reported, EventForwardingCheck.ExpectedComputers(new[] { dc, group }, reported));
    }

    private static EventForwardingCheckResult Check(CollectorSubscriptionSourceRuntimeStatus? seen, EventForwardingSourceStatus source, string? error = null) =>
        EventForwardingCheck.Evaluate("Lab", "DC01", new[] { Collector }, string.Empty, listed: false, seen, () => source, () => error);

    private static EventForwardingPlan Enable(FakeHost host, string? policy = null, bool standalone = false) => EventForwardingSourceManager.PlanEnable(host, "DC01", policy ?? Policy, new[] { "Security", "Missing" }, standalone, default);

    private static EventForwardingPlan Disable(FakeHost host, string? collector) => EventForwardingSourceManager.PlanDisable(
        host, "DC01", collector == null ? Array.Empty<string>() : new[] { collector }, restore: false, default);

    private static EventForwardingPlan Undo(FakeHost host, string collector = Collector) => EventForwardingSourceManager.PlanDisable(host, "DC01", new[] { collector }, restore: true, default);

    private static string SourceInitiated(string access) => new CollectorSubscriptionDefinition {
        SubscriptionId = "Lab", SubscriptionType = CollectorSubscriptionType.SourceInitiated, DeliveryMode = CollectorSubscriptionDeliveryMode.Push,
        CollectorHostName = Collector, AllowedSourceDomainComputersSddl = access,
        QueryXml = "<QueryList><Query Id=\"0\"><Select Path=\"System\">*</Select></Query></QueryList>"
    }.ToXml();

    private sealed class FakeCollector {
        private string _xml;
        internal FakeCollector(string xml) => _xml = xml;
        internal List<string> Updates { get; } = new();

        internal IEnumerable<string> Sids() => CollectorSubscriptionManager.ReadSources(XDocument.Parse(_xml)).Select(static source => source.Sid!);

        internal void Allow(string entry) => _xml = _xml.Replace("(A;;GA;;;NS)", entry + "(A;;GA;;;NS)");

        internal EventForwardingPlan Change(string sid, string? add = null, string? remove = null) => CollectorSubscriptionManager.PlanSourceChange(
            "Lab", add == null ? null : new[] { add }, remove == null ? null : new[] { remove }, static _ => new CollectorSubscriptionSnapshot(), Run, _ => sid, default);

        internal string Run(IReadOnlyList<string> arguments, CancellationToken cancellationToken) {
            if (arguments[0] == "ss") {
                string update = File.ReadAllText(arguments[1].Substring(3));
                Updates.Add(update);
                XDocument document = XDocument.Parse(update);
                XElement id = document.Root!.Elements().First(static item => item.Name.LocalName == "SubscriptionId");
                string type = XDocument.Parse(_xml).Root!.Elements().First(static item => item.Name.LocalName == "SubscriptionType").Value;
                id.AddAfterSelf(new XElement(id.Name.Namespace + "SubscriptionType", type));
                _xml = document.ToString();
            }
            return _xml;
        }
    }

    private sealed class FakeHost : IEventForwardingSourceHost {
        internal SortedDictionary<string, string> Policy { get; } = new();
        internal Dictionary<string, string> Record { get; } = new();
        internal Dictionary<string, string> Access { get; } = new() { ["Security"] = new System.Security.AccessControl.RawSecurityDescriptor(NoForwarder).GetSddlForm(System.Security.AccessControl.AccessControlSections.All) };
        internal string StartMode { get; set; } = "Automatic";
        internal bool Running { get; set; } = true;
        internal bool FailPolicy { get; set; }
        internal Action? OnAccessWritten { get; set; }
        internal bool FailRestart { get; set; }
        internal int PoliciesAtRefresh { get; private set; } = -1;

        public string RefreshText => "Refresh";
        public void RefreshForwarder(CancellationToken cancellationToken) {
            PoliciesAtRefresh = Policy.Count;
            Running = !FailRestart;
            if (FailRestart) { throw new TimeoutException("The service did not start."); }
        }
        public IReadOnlyDictionary<string, string> ReadPolicy() => new Dictionary<string, string>(Policy);
        public IReadOnlyDictionary<string, string> ReadRecord() => new Dictionary<string, string>(Record);
        public void WritePolicy(string name, string? value) {
            if (FailPolicy) { throw new UnauthorizedAccessException("No access."); }
            Write(Policy, name, value);
        }
        public void WriteRecord(string name, string? value) => Write(Record, name, value);
        public (string StartMode, bool Running) ReadWinRm() => (StartMode, Running);
        public void SetWinRmStartMode(string startMode, CancellationToken cancellationToken) => StartMode = startMode;
        public void StartWinRm(CancellationToken cancellationToken) {
            if (FailRestart) { throw new TimeoutException("The service did not start."); }
            Running = true;
        }
        public void StopWinRm(CancellationToken cancellationToken) => Running = false;
        public string? ReadAccess(string logName) => Access.TryGetValue(logName, out string? access) ? access : null;
        public void WriteAccess(string logName, string securityDescriptor) {
            Access[logName] = securityDescriptor;
            OnAccessWritten?.Invoke();
        }

        private static void Write(IDictionary<string, string> values, string name, string? value) {
            if (value == null) { values.Remove(name); } else { values[name] = value; }
        }
    }
}

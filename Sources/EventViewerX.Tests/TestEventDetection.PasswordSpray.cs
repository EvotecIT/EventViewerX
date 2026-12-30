using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestEventDetection {
    [Theory]
    [InlineData("10.20.4.17", "", "10.20.4.17")]
    [InlineData("::ffff:10.20.4.17", "PC022", "10.20.4.17")]
    [InlineData("-", "PC022", "PC022")]
    [InlineData("127.0.0.1", "PC022", "PC022")]
    public void BuiltInPasswordSprayRule_ReportsALongSprayOnceAndNamesTheSource(string address, string workstation, string source) {
        // Four rounds over 16 accounts in 10 minutes stay below the limit for one account.
        EventObject[] attempts = Enumerable.Range(0, 64)
            .Select(index => FailedSignIn(index, Utc(10, 0).AddSeconds(index * 9), "user" + index % 16, address, workstation)).ToArray();

        EventDetectionFinding finding = Assert.Single(EvaluateBuiltIn(attempts));

        Assert.Equal("EVX-AUTH-0011", finding.RuleId);
        Assert.Equal(source, finding.Entities["SignInSource"]);
        Assert.Equal(10, finding.Evidence.Count);
    }

    [Theory]
    [InlineData(4771, "0x18")]
    [InlineData(4768, "0x6")] // Windows refuses a ticket for an account that doesn't exist with 4768.
    [InlineData(4771, "0x00000006")]
    [InlineData(4771, "KdcErrCPrincipalUnknown")]
    public void BuiltInPasswordSprayRule_CountsAnAccountOnceAcrossNtlmAndKerberos(int kerberosEvent, string kerberosCode) {
        // Kerberos failures have no domain and write the address as IPv6.
        EventObject[] Attempts(int accounts) => Enumerable.Range(0, accounts).SelectMany(index => new[] {
            FailedSignIn(index * 2, Utc(10, 0).AddSeconds(index), "user" + index, "10.20.4.17"),
            KerberosFailure(index * 2 + 1, Utc(10, 0).AddSeconds(index), "user" + index, "::ffff:10.20.4.17")
        }).ToArray();

        Assert.Empty(EvaluateBuiltIn(Attempts(9)));
        Assert.Equal("EVX-AUTH-0011", Assert.Single(EvaluateBuiltIn(Attempts(10))).RuleId);

        Assert.Single(EvaluateBuiltIn(Enumerable.Range(0, 10)
            .Select(index => KerberosFailure(index, Utc(10, 0).AddSeconds(index), "user" + index, "10.20.4.17")).ToArray()));

        EventObject KerberosFailure(int index, DateTime time, string account, string address) {
            EventObject source = CreateEvent(kerberosEvent, time, index + 1, "Security", "Microsoft-Windows-Security-Auditing");
            source.Data["TargetUserName"] = account;
            source.Data["Status"] = kerberosCode;
            source.Data["IpAddress"] = address;
            return source;
        }
    }

    [Theory]
    [InlineData("own addresses")]
    [InlineData("spread over hours")]
    [InlineData("expired passwords")]
    [InlineData("computer accounts")]
    [InlineData("no source")]
    public void BuiltInPasswordSprayRule_IgnoresOrdinaryFailures(string kind) {
        EventObject[] failures = Enumerable.Range(0, 16).Select(index => FailedSignIn(index,
            Utc(10, 0).AddMinutes(kind == "spread over hours" ? index * 5 : index * 0.5),
            "user" + index + (kind == "computer accounts" ? "$" : string.Empty),
            kind switch { "own addresses" => "10.20.4." + index, "no source" => "-", _ => "10.20.4.17" },
            subStatus: kind == "expired passwords" ? "0xc0000071" : "0xc000006a")).ToArray();

        // A failure without a source must not make the result incomplete either.
        Assert.Empty(EvaluateBuiltIn(failures));
    }

    [Theory]
    [InlineData("0xc0000071", false)]
    [InlineData("0xc0000133", false)]
    [InlineData("0xc000015b", false)]
    [InlineData("0xc0000413", false)]
    [InlineData("StatusPasswordExpired", false)]
    [InlineData("StatusLogonFailure", true)]
    [InlineData("3221225581", true)] // The general status, as version 5.0.0 saved it.
    [InlineData("0x0", true)]
    [InlineData("0x00000000", true)]
    [InlineData("-", true)]
    [InlineData(null, true)]
    public void BuiltInPasswordSprayRule_UsesTheGeneralStatusOnlyWithoutASpecificOne(string? subStatus, bool isSpray) {
        EventObject[] failures = Enumerable.Range(0, 10).Select(index => {
            EventObject failure = FailedSignIn(index, Utc(10, 0).AddSeconds(index), "user" + index, "10.20.4.17");
            failure.Data["Status"] = "0xc000006d";
            if (subStatus == null) {
                failure.Data.Remove("SubStatus");
            } else {
                failure.Data["SubStatus"] = subStatus;
            }
            return failure;
        }).ToArray();

        Assert.Equal(isSpray ? 1 : 0, EvaluateBuiltIn(failures).Count);
    }

    [Fact]
    public void BuiltInPasswordSprayRule_ReadsTheAddressFromSourceNetworkAddress() {
        EventObject[] failures = Enumerable.Range(0, 10).Select(index => {
            EventObject failure = FailedSignIn(index, Utc(10, 0).AddSeconds(index), "user" + index, string.Empty, "PC" + index);
            failure.Data["SourceNetworkAddress"] = "10.20.4.17";
            return failure;
        }).ToArray();

        Assert.Equal("10.20.4.17", Assert.Single(EvaluateBuiltIn(failures)).Entities["SignInSource"]);
        // A store keeps the columns of the type, so the address has to be one of them.
        Assert.Equal("10.20.4.17", new Rules.ActiveDirectory.ADUserLogonFailed(failures[0]).IpAddress);
    }

    [Fact]
    public void DistinctCooldown_SurvivesARestartAndThenReportsAgain() {
        EventDetectionPlan plan = EventDetectionPlan.FromJson(EventDetectionPlan.Compile(new[] {
            new EventDetectionRule(new EventDetectionRuleDefinition {
                RuleId = "cooldown", Title = "Cooldown", Kind = EventDetectionRuleKind.DistinctValue, Threshold = 2,
                Window = TimeSpan.FromMinutes(5), Cooldown = TimeSpan.FromMinutes(30), GroupBy = "Account", DistinctBy = "SourceAddress"
            })
        }).ToJson());
        var session = new EventDetectionReplaySession(plan, "query", "generation");
        Assert.Empty(Process(0, "alice"));
        Assert.Single(Process(1, "alice"));

        session = EventDetectionReplaySession.Restore(session.ExportCheckpoint(), plan, "query", "generation");

        Assert.Empty(Process(2, "alice"));
        Assert.Empty(Process(3, "bob"));
        Assert.Single(Process(4, "bob"));
        Assert.Empty(Process(31, "alice"));
        Assert.Empty(Process(32, "alice"));
        Assert.Single(Process(33, "alice"));

        IReadOnlyList<EventDetectionFinding> Process(int minute, string account) =>
            session.Process(WithField(Observe(1001, Utc(10, minute), minute + 1, account), "SourceAddress", "address" + minute)).ToArray();
    }

    [Theory]
    [InlineData("S-1-5-21-1000-2000-3000-512", "Domänen-Admins", true)]
    [InlineData("S-1-5-21-1000-2000-3000-527", "Enterprise Key Admins", true)]
    [InlineData("S-1-5-32-551", "Sicherungsoperatoren", true)]
    [InlineData("S-1-5-32-545", "Administrators", false)]
    [InlineData("S-1-5-21-1000-2000-3000-1512", "Domain Admins", false)]
    [InlineData("", "Domain Admins", true)]
    [InlineData("", "Print Operators", true)]
    [InlineData("-", "Enterprise Key Admins", true)]
    [InlineData("", "Helpdesk", false)]
    public void PrivilegedGroups_AreRecognizedBySidInEveryLanguage(string sid, string name, bool expected) {
        EventObservation observation = SecurityObservation(4728, 0, EventType.ADGroupMembershipChange,
            ("TargetSid", sid), ("TargetUserName", name), ("TargetDomainName", "CONTOSO"));

        Assert.Equal(expected, EvaluateBuiltIn(observation).Any(static finding => finding.RuleId == "EVX-IDENTITY-0001"));
        Assert.Equal(expected, EventPrivilegedGroups.Contains(sid, @"CONTOSO\" + name));
    }

    [Theory]
    [InlineData("Domain Admins", true)]
    [InlineData("Helpdesk", false)]
    public void StoredGroupChangesWithoutASidAreRecognizedByName(string group, bool expected) {
        EventObservation stored = Stored(EventType.ADGroupMembershipChange, 4728, 0, ("GroupName", @"CONTOSO\" + group));

        Assert.Equal(expected, EvaluateBuiltIn(stored).Any(static finding => finding.RuleId == "EVX-IDENTITY-0001"));
    }

    [Fact]
    public void StoredGroupPolicyLinksWithoutAnOperationAreStillReported() {
        EventDetectionFinding[] findings = EvaluateBuiltIn(
            Stored(EventType.ADGroupPolicyLinks, 5136, 0, ("LinkedTo", "OU=PCs,DC=contoso,DC=com")),
            Stored(EventType.ADGroupPolicyLinks, 5136, 1, ("LinkedTo", "OU=PCs,DC=contoso,DC=com"))).ToArray();

        Assert.Equal(2, findings.Length);
        Assert.All(findings, static finding => Assert.Equal(EventDetectionFindingStatus.Matched, finding.Status));
    }

    [Fact]
    public void LinkChangesWithoutAnOperationIdAreNotTakenForOne() {
        EventObservation Change(int second, string unit) => SecurityObservation(5136, second, EventType.ADGroupPolicyLinks,
            ("ObjectClass", "organizationalUnit"), ("AttributeLDAPDisplayName", "gpLink"), ("ObjectDN", $"OU={unit},DC=contoso,DC=com"));

        Assert.Equal(2, EvaluateBuiltIn(Change(0, "PCs"), Change(1, "Servers")).Count(static finding => finding.RuleId == "EVX-GOVERNANCE-0002"));
    }

    [Fact]
    public void OnlySnapshotsOfABuiltInTypeGetItsCurrentName() {
        EventObservation builtIn = SecurityObservation(4738, 0, EventType.ADUserCreateChange, ("TargetUserName", "alex"));
        EventObservationSnapshot old = EventObservationSnapshot.Capture(builtIn);
        old.TypeName = "ADUserChange";
        EventObservation custom = EventObservation.Restore(
            CreateEvent(1, Utc(10, 0), 1, "Security", "Contoso"), "id", "ADUserChange", new Dictionary<string, object?>(), Utc(10, 0), Utc(10, 0));

        Assert.Equal("ADUserCreateChange", old.Restore().TypeName);
        Assert.Equal("ADUserChange", custom.TypeName);
        Assert.Equal("ADUserChange", EventObservationSnapshot.Capture(custom).Restore().TypeName);
    }

    [Theory]
    [InlineData("-", "-")]
    [InlineData("-", "")]
    [InlineData("CORP", "-")]
    public void EventsWithoutAnAccountAreNotCountedAsOne(string domain, string account) {
        IEnumerable<EventObservation> events = Enumerable.Range(0, 12).SelectMany(index => new[] {
            Event(4625, EventType.ADUserLogonFailed, index * 3), Event(4740, EventType.ADUserLockouts, index * 3 + 1),
            Event(4624, EventType.ADUserLogon, index * 3 + 2)
        });

        Assert.DoesNotContain(EvaluateBuiltIn(events.ToArray()), static finding => finding.Entities.ContainsKey("ObjectAffected"));

        EventObservation Event(int id, EventType type, int second) => SecurityObservation(id, second, type,
            ("TargetUserName", account), ("TargetDomainName", domain), ("SubjectDomainName", domain), ("LogonType", "3"));
    }

    [Fact]
    public async Task SeveralFilesAreReadInTheOrderOfTimeAndADamagedOneIsReported() {
        var failures = new List<string>();
        var order = new List<string>();

        await foreach (EventTypeRecord record in EventViewerX.Cli.Program.MergeByTimeAsync(
                           ["late", "damaged", "early"], Read, (path, _) => failures.Add(path), CancellationToken.None)) {
            order.Add(record.SourceEvent.Data["TargetUserName"]);
        }

        Assert.Equal(["damaged0", "early1", "late2", "early3", "late4"], order);
        Assert.Equal(["damaged"], failures);

        static async IAsyncEnumerable<EventTypeRecord> Read(string path) {
            await Task.Yield();
            foreach (int second in path switch { "late" => new[] { 2, 4 }, "early" => [1, 3], _ => [0] }) {
                EventObject source = FailedSignIn(second, Utc(10, 0).AddSeconds(second), path + second, "10.20.4.17");
                yield return EventTypeCatalog.CreateEventRule(source, new[] { EventType.ADUserLogonFailed })!;
            }
            if (path == "damaged") {
                throw new InvalidDataException("The file is damaged.");
            }
        }
    }

    // What version 5.0.0 kept: the typed fields, without the data of the event.
    private static EventObservation Stored(EventType type, int eventId, int second, params (string Name, string Value)[] fields) {
        DateTime time = Utc(10, 0).AddSeconds(second);
        EventObject source = CreateEvent(eventId, time, second + 1, "Security", "Microsoft-Windows-Security-Auditing");
        source.Data.Clear();
        return EventObservation.Restore(source, "stored-" + second, type.ToString(),
            fields.ToDictionary(static field => field.Name, static field => (object?)field.Value), time, time);
    }

    [Theory]
    [InlineData("%{S-1-5-21-1-2-3-1000}", true)]
    [InlineData("-", false)]
    [InlineData("%%1793", false)]
    public void SidHistory_IsReportedOnlyWhenTheChangeHoldsOne(string sidHistory, bool expected) {
        EventObservation observation = SecurityObservation(4738, 0, EventType.ADUserCreateChange,
            ("TargetUserName", "alex"), ("TargetDomainName", "CONTOSO"), ("SidHistory", sidHistory));

        Assert.Equal(expected, EvaluateBuiltIn(observation).Any(static finding => finding.RuleId == "EVX-IDENTITY-0002"));
    }

    [Fact]
    public void Lockouts_OfOneAccountFromSeveralComputersAreCountedTogether() {
        EventObservation[] lockouts = Enumerable.Range(0, 5).Select(static index => SecurityObservation(
            4740, index, EventType.ADUserLockouts,
            ("TargetUserName", "alex"), ("TargetDomainName", "PC" + index), ("SubjectDomainName", "CONTOSO"))).ToArray();

        EventDetectionFinding finding = Assert.Single(EvaluateBuiltIn(lockouts));

        Assert.Equal(@"CONTOSO\alex", finding.Entities["ObjectAffected"]);
    }

    [Fact]
    public void GroupPolicyLink_OldAndNewValueOfOneChangeAreOneFinding() {
        EventObservation[] events = new[] { ("%%14675", "{A}"), ("%%14674", "{A}"), ("%%14674", "{B}") }.Select(static (change, index) =>
            SecurityObservation(5136, index, EventType.ADGroupPolicyLinks,
                ("ObjectClass", "organizationalUnit"), ("ObjectDN", "OU=PCs,DC=contoso,DC=com"), ("AttributeLDAPDisplayName", "gPLink"),
                ("OperationType", change.Item1), ("OpCorrelationID", change.Item2))).ToArray();

        Assert.Equal(2, EvaluateBuiltIn(events).Count);
    }

    [Theory]
    [InlineData("S-1-5-7", "ANONYMOUS LOGON", 0)]
    [InlineData("S-1-5-7", "ANONYMOUS-ANMELDUNG", 0)]
    [InlineData("S-1-5-21-1000-2000-3000-1105", "alice", 1)]
    public void AnonymousNtlmVersion1ConnectionsAreNoFinding(string sid, string account, int expected) {
        EventObject source = CreateEvent(4624, Utc(10, 0), 1, "Security", "Microsoft-Windows-Security-Auditing");
        foreach ((string name, string value) in new[] { ("LmPackageName", "NTLM V1"), ("TargetUserSid", sid), ("TargetUserName", account), ("LogonType", "3") }) {
            source.Data[name] = value;
        }

        Assert.Equal(expected, EvaluateBuiltIn(new[] { source }).Count(static finding => finding.RuleId == "EVX-AUTH-0001"));
    }

    // 7045 of a packet capture driver is a service installation and a packet monitor event at the same time.
    [Theory]
    [InlineData("System", "Service Control Manager", 7045, "npcap", @"powershell.exe -enc AAAA", "EVX-ENDPOINT-0010,EVX-ENDPOINT-0014")]
    [InlineData("System", "Service Control Manager", 7045, "agent", @"cmd.exe /c whoami", "EVX-ENDPOINT-0014")]
    [InlineData("Security", "Microsoft-Windows-Security-Auditing", 4697, "agent", @"cmd.exe /c whoami", "EVX-ENDPOINT-0014")]
    [InlineData("System", "Service Control Manager", 7045, "agent", @"C:\Program Files\Agent\agent.exe", "")]
    public void AnInstalledServiceIsCheckedAsEveryTypeItBelongsTo(string log, string provider, int eventId, string service, string program, string expected) {
        EventObject source = CreateEvent(eventId, Utc(10, 0), 1, log, provider);
        source.Data["ServiceName"] = service;
        source.Data[eventId == 4697 ? "ServiceFileName" : "ImagePath"] = program;

        Assert.Equal(expected, string.Join(",", EvaluateBuiltIn(new[] { source }).Select(static finding => finding.RuleId).OrderBy(static id => id, StringComparer.Ordinal)));
    }

    [Theory]
    [InlineData("ServiceAccount", EventType.ServiceInstalled, EventType.NetworkMonitorDriverLoaded)]
    [InlineData("ServiceAccount", EventType.NetworkMonitorDriverLoaded, EventType.ServiceInstalled)]
    [InlineData("DriverName", EventType.ServiceInstalled, EventType.NetworkMonitorDriverLoaded)]
    [InlineData("DriverName", EventType.NetworkMonitorDriverLoaded, EventType.ServiceInstalled)]
    public void TheOrderOfEventTypesDoesNotDecideWhetherARuleMatches(string field, EventType first, EventType second) {
        EventObject source = CreateEvent(7045, Utc(10, 0), 1, "System", "Service Control Manager");
        source.Data["ServiceName"] = "npcap";
        source.Data["ImagePath"] = @"\SystemRoot\system32\DRIVERS\npcap.sys";
        source.Data["AccountName"] = "LocalSystem";

        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { new EventDetectionRule(TypedRule("TEST-ORDER", field, first, second)) });
        EventDetectionExecutionResult result = EventDetectionEngine.Evaluate(new[] { source }, plan);

        Assert.Single(result.Findings);
        // The trace and a saved investigation look at the same types as the rule did.
        Assert.True(Assert.Single(EventDetectionEngine.Explain(Assert.Single(result.Observations), plan)).Accepted);
        EventObservationSnapshot snapshot = EventObservationSnapshot.Capture(result.Observations[0], includeOtherTypes: true);
        EventObservation restored = EventJson.Deserialize<EventObservationSnapshot>(EventJson.Serialize(snapshot, EventAnalysisJson.CreateSerializerOptions()), EventAnalysisJson.CreateSerializerOptions())!.Restore();
        Assert.Single(EventDetectionEngine.Evaluate(new[] { restored }, plan).Findings);
    }

    [Fact]
    public void EventsAreOrderedByTheMomentTheyHappenedNotByTheClock() {
        // Whichever side of UTC this computer is on, the clock puts one of the two pairs in the wrong order.
        AssertOrder(Utc(10, 5).ToLocalTime(), Utc(10, 10));
        AssertOrder(Utc(10, 5), Utc(10, 10).ToLocalTime());
    }

    private static void AssertOrder(DateTime first, DateTime second) {
        EventObject later = CreateEvent(4625, second, 2, "Security", "Microsoft-Windows-Security-Auditing");
        EventObject earlier = CreateEvent(4625, first, 1, "Security", "Microsoft-Windows-Security-Auditing");
        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] { new EventDetectionRule(TypedRule("TEST-TIME", null)) });

        Assert.Equal(new long?[] { 1, 2 }, EventDetectionEngine.Evaluate(new[] { later, earlier }, plan).Observations.Select(static item => item.RecordId));
    }

    [Fact]
    public void ARuleSeesAnEventOnceWhateverOtherRulesAskFor() {
        EventObject source = CreateEvent(5136, Utc(10, 0), 1, "Security", "Microsoft-Windows-Security-Auditing");
        source.Data["ObjectClass"] = "groupPolicyContainer";
        source.Data["ObjectDN"] = "CN={31B2F340-016D-11D2-945F-00C04FB984F9},CN=Policies,CN=System,DC=corp,DC=example,DC=com";
        source.Data["AttributeLDAPDisplayName"] = "versionNumber";
        EventDetectionRuleDefinition rule = TypedRule("TEST-ONCE", null, EventType.ADGroupPolicyChanges, EventType.GpoModified);

        Assert.Single(Evaluate(source, rule, TypedRule("TEST-OTHER", null, EventType.ADGroupPolicyEdits)), static finding => finding.RuleId == "TEST-ONCE");
    }

    private static EventDetectionRuleDefinition TypedRule(string id, string? field, params EventType[] types) => new() {
        RuleId = id, Title = id, Description = id, EventTypes = types,
        Predicate = field == null ? null : EventPredicate.Compare(field, EventPredicateOperator.IsNotNull)
    };

    private static IReadOnlyList<EventDetectionFinding> Evaluate(EventObject source, params EventDetectionRuleDefinition[] rules) =>
        EventDetectionEngine.Evaluate(new[] { source }, EventDetectionPlan.Compile(rules.Select(static rule => new EventDetectionRule(rule)))).Findings;

    private static EventObservation SecurityObservation(int eventId, int second, EventType type, params (string Name, string Value)[] data) {
        DateTime time = Utc(10, 0).AddSeconds(second);
        EventObject source = CreateEvent(eventId, time, second + 1, "Security", "Microsoft-Windows-Security-Auditing");
        foreach ((string name, string value) in data) {
            source.Data[name] = value;
        }
        return EventObservation.Create(source, EventTypeCatalog.CreateEventRule(source, new[] { type }), time, time);
    }

    private static IReadOnlyList<EventDetectionFinding> EvaluateBuiltIn(params EventObservation[] observations) =>
        EventDetectionEngine.Evaluate(observations, EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules())).Findings;

    private static IReadOnlyList<EventDetectionFinding> EvaluateBuiltIn(EventObject[] events) =>
        EventDetectionEngine.Evaluate(events, EventDetectionPlan.Compile(EventDetectionCatalog.GetBuiltInRules())).Findings;

    private static EventObject FailedSignIn(int index, DateTime time, string account, string address, string workstation = "", string subStatus = "0xc000006a") {
        EventObject source = CreateEvent(4625, time, index + 1, "Security", "Microsoft-Windows-Security-Auditing");
        source.Data["TargetUserName"] = account;
        source.Data["TargetDomainName"] = "CORP";
        source.Data["Status"] = subStatus == "0xc000006a" ? "0xc000006d" : "0xc000006e";
        source.Data["SubStatus"] = subStatus;
        source.Data["IpAddress"] = address;
        source.Data["WorkstationName"] = workstation;
        return source;
    }
}

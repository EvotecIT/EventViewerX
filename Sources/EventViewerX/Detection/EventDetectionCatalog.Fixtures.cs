using EventViewerX.Native;

namespace EventViewerX;

public static partial class EventDetectionCatalog {
    private static IEnumerable<EventDetectionFixture> CreateFixtures(EventDetectionPack pack) {
        foreach (EventDetectionRuleDefinition rule in pack.Rules) {
            yield return Fixture(pack, rule, EventDetectionFixtureKind.Positive, CreateMatchingObservations(rule),
                new[] { rule.RuleId }, "Representative activity must match.");
            yield return Fixture(pack, rule, EventDetectionFixtureKind.Negative, CreateNegativeObservations(rule),
                Array.Empty<string>(), "Insufficient or unrelated activity must not match.");
            yield return Fixture(pack, rule, EventDetectionFixtureKind.Boundary, CreateBoundaryObservations(rule),
                new[] { rule.RuleId }, "The exact declared count or time boundary must match deterministically.");
            yield return Fixture(pack, rule, EventDetectionFixtureKind.KnownFalsePositive, CreateMatchingObservations(rule),
                new[] { rule.RuleId }, rule.FalsePositives.FirstOrDefault() ??
                "An approved administrative action can be benign even though the rule correctly matches it.");
        }
    }

    private static EventDetectionFixture Fixture(
        EventDetectionPack pack,
        EventDetectionRuleDefinition rule,
        EventDetectionFixtureKind kind,
        IReadOnlyList<EventObservation> observations,
        IReadOnlyList<string> expected,
        string description) => new() {
            Name = $"{rule.RuleId} {kind}",
            PackId = pack.PackId,
            RuleId = rule.RuleId,
            Kind = kind,
            Description = description,
            Observations = observations,
            ExpectedRuleIds = expected
        };

    private static IReadOnlyList<EventObservation> CreateMatchingObservations(
        EventDetectionRuleDefinition rule) {

        DateTime start = new(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc);
        if (rule.Kind == EventDetectionRuleKind.Stateless) {
            return new[] { CreateObservation(rule, null, start, 1) };
        }
        if (rule.Kind is EventDetectionRuleKind.Threshold or EventDetectionRuleKind.DistinctValue) {
            return Enumerable.Range(0, rule.Threshold)
                .Select(index => CreateObservation(rule, null, start.AddTicks(index), index + 1, index))
                .ToArray();
        }
        return rule.Steps.Select((step, index) =>
            CreateObservation(rule, step, start.AddTicks(index), index + 1, index)).ToArray();
    }

    private static IReadOnlyList<EventObservation> CreateNegativeObservations(
        EventDetectionRuleDefinition rule) {

        DateTime start = new(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc);
        if (rule.Steps.Count == 0 && rule.Threshold == 1) {
            return new[] { CreateObservation(rule, null, start, 1, matches: false) };
        }
        if (rule.Kind is EventDetectionRuleKind.Threshold or EventDetectionRuleKind.DistinctValue) {
            return Enumerable.Range(0, rule.Threshold - 1)
                .Select(index => CreateObservation(rule, null, start.AddTicks(index), index + 1, index))
                .ToArray();
        }
        return rule.Steps.Take(rule.Steps.Count - 1)
            .Select((step, index) => CreateObservation(rule, step, start.AddTicks(index), index + 1, index))
            .ToArray();
    }

    private static IReadOnlyList<EventObservation> CreateBoundaryObservations(
        EventDetectionRuleDefinition rule) {

        DateTime start = new(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc);
        if (rule.Kind == EventDetectionRuleKind.Stateless) {
            return new[] { CreateObservation(rule, null, start, 1) };
        }
        if (rule.Kind is EventDetectionRuleKind.Threshold or EventDetectionRuleKind.DistinctValue) {
            return Enumerable.Range(0, rule.Threshold)
                .Select(index => CreateObservation(
                    rule,
                    null,
                    index == rule.Threshold - 1 ? start.Add(rule.Window) : start,
                    index + 1,
                    index))
                .ToArray();
        }
        return rule.Steps.Select((step, index) => CreateObservation(
            rule,
            step,
            index == rule.Steps.Count - 1 ? start.Add(rule.Window) : start,
            index + 1,
            index)).ToArray();
    }

    private static EventObservation CreateObservation(
        EventDetectionRuleDefinition rule,
        EventDetectionStepDefinition? step,
        DateTime time,
        long recordId,
        int distinctIndex = 0,
        bool matches = true) {

        EventType eventType = (step?.EventTypes ?? rule.EventTypes).First();
        EventSourceDefinition sourceDefinition = EventTypeCatalog.GetSources(new[] { eventType }).First();
        string channel = sourceDefinition.LogName;
        var metadata = new NativeEventMetadata(
            // SQL Server instances have their own provider names, so its types name none.
            sourceDefinition.ProviderNames.FirstOrDefault() ?? (eventType.ToString().StartsWith("Sql", StringComparison.Ordinal) ? "MSSQLSERVER" : "EventViewerX-Fixture"),
            providerId: null,
            GetEventId(eventType, matches) ?? sourceDefinition.EventIds.First(),
            qualifiers: null,
            level: 0,
            task: 0,
            opcode: 0,
            keywords: 0,
            time,
            recordId,
            activityId: null,
            relatedActivityId: null,
            processId: 1,
            threadId: 2,
            channel,
            machineName: "fixture-host",
            userId: null,
            version: 1);
        var source = new EventObject(metadata, queriedMachine: "fixture-collector", containerLog: channel);
        source.Data["SubjectUserName"] = "fixture-admin";
        source.Data["SubjectDomainName"] = "CONTOSO";
        source.Data["TargetUserName"] = rule.DistinctBy == "TargetUserName" ? "fixture-user-" + distinctIndex : "fixture-user";
        source.Data["TargetDomainName"] = "CONTOSO";
        foreach (KeyValuePair<string, string> item in CreateEventData(eventType, matches, distinctIndex)) {
            source.Data[item.Key] = item.Value;
        }
        // A rule without a predicate matches every event of its type, so only another kind of event doesn't match it.
        EventTypeRecord? record = matches || rule.Predicate != null
            ? EventTypeCatalog.CreateEventRule(source, new[] { eventType })
            : null;
        return EventObservation.Create(source, record, time, time);
    }

    /// <summary>The event for rules that tell the events of one type apart. Null for the first event of the type.</summary>
    private static int? GetEventId(EventType eventType, bool matches) => eventType switch {
        EventType.TrustChanged => matches ? 4706 : 4716,
        EventType.SidHistoryChanged => matches ? 4765 : 4766,
        EventType.ManagedServiceAccountPasswordRead => matches ? 2947 : 2946,
        EventType.DefenderProtectionChanged => matches ? 5001 : 5013,
        EventType.SqlDatabaseProblem => matches ? 823 : 9002,
        EventType.SqlBackup => matches ? 3041 : 18264,
        EventType.SqlLoginFailed => 18456,
        EventType.ADReplicationProblem => matches ? 2042 : 1925,
        EventType.SysvolReplicationState => matches ? 2213 : 4604,
        EventType.ClusterNodeLost => matches ? 1177 : 1135,
        EventType.HyperVVirtualMachineLifecycle => matches ? 13003 : 13002,
        EventType.HyperVOperationFailed => matches ? 16060 : 16050,
        _ => null
    };

    /// <summary>The data that makes the event one of its type and that the built-in rules read.</summary>
    private static Dictionary<string, string> CreateEventData(EventType eventType, bool matches, int index) => eventType switch {
        EventType.ADGroupMembershipChange => new() {
            ["TargetUserName"] = matches ? "Domain Admins" : "Service Desk",
            ["TargetSid"] = "S-1-5-21-1000-2000-3000-" + (matches ? "512" : "1105"),
            ["MemberName"] = "CN=fixture-user,CN=Users,DC=contoso,DC=com"
        },
        EventType.ADUserCreateChange => new() { ["SidHistory"] = matches ? "%{S-1-5-21-1-2-3-1000}" : "-" },
        // A lockout names the calling computer here.
        EventType.ADUserLockouts => new() { ["TargetDomainName"] = "FIXTURE-PC" + index },
        EventType.ADUserLogonNTLMv1 => new() { ["LmPackageName"] = "NTLM V1", ["TargetUserSid"] = matches ? "S-1-5-21-1000-2000-3000-1105" : "S-1-5-7" },
        EventType.ADUserLogonFailed => new() { ["SubStatus"] = "0xc000006a", ["IpAddress"] = "192.0.2.10" },
        EventType.KerberosTGTRequest or EventType.KerberosServiceTicket => new() { ["TicketEncryptionType"] = matches ? "0x17" : "0x12" },
        EventType.KerberosTicketFailure => new() { ["Status"] = "0x18" },
        EventType.GpoCreated or EventType.GpoModified or EventType.GpoDeleted or EventType.ADGroupPolicyChangesDetailed => new() {
            ["ObjectClass"] = "groupPolicyContainer",
            ["AttributeLDAPDisplayName"] = "versionNumber",
            ["OperationType"] = "%%14674"
        },
        EventType.ADGroupPolicyLinks => new() {
            ["ObjectClass"] = "organizationalUnit",
            ["ObjectDN"] = "OU=Fixture,DC=contoso,DC=com",
            ["AttributeLDAPDisplayName"] = "gPLink",
            ["OperationType"] = "%%14674",
            ["OpCorrelationID"] = "{00000000-0000-0000-0000-000000000001}"
        },
        EventType.DsrmPasswordChanged => new() { ["Status"] = matches ? "0x0" : "0xc0000022" },
        EventType.NtlmUsage => new() { ["Username"] = "fixture-user", ["DomainName"] = "CONTOSO", ["NtlmVersion"] = matches ? "NTLMv1" : "NTLMv2" },
        EventType.ServiceInstalled => new() { ["ServiceName"] = "Fixture", ["ImagePath"] = matches ? "%COMSPEC% /c whoami" : @"C:\Program Files\Fixture\agent.exe" },
        EventType.SqlLoginFailed => new() { ["NoNameA0"] = "fixture-user", ["NoNameA1"] = "Reason: Password did not match.", ["NoNameA2"] = " [CLIENT: 192.0.2.10]" },
        EventType.NetworkMonitorDriverLoaded => new() { ["ServiceName"] = "npcap" },
        _ => new()
    };
}

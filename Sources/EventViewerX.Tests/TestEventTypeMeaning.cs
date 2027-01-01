using EventViewerX.Rules.ActiveDirectory;
using EventViewerX.Rules.Windows;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>An event type returns what its description promises, and says no more than the event does.</summary>
public sealed class TestEventTypeMeaning {
    private const string Audit = "Microsoft-Windows-Security-Auditing";
    private const string ServiceControl = "Service Control Manager";
    private const string First = "11111111-2222-3333-4444-555555555555";
    private const string Second = "22222222-3333-4444-5555-666666666666";

    [Theory]
    [InlineData(4768, "0x6", true)]
    [InlineData(4769, "0xD", true)]
    [InlineData(4768, "0x0", false)]
    [InlineData(4769, "0x0", false)]
    [InlineData(4769, "", false)]
    public void KerberosRequestsAreFailuresOnlyWithAnError(int eventId, string status, bool expected) =>
        Assert.Equal(expected, Project(EventType.KerberosTicketFailure, Audit, eventId, ("Status", status)) != null);

    [Theory]
    [InlineData(4768, true)]
    [InlineData(4771, true)]
    [InlineData(4769, false)]
    public void OnlyFailedKerberosSignInsBelongToLockouts(int eventId, bool expected) {
        EventTypeRecord failure = Project(EventType.KerberosTicketFailure, Audit, eventId,
            ("Status", "0x20"), ("TargetUserName", "alex"), ("TargetDomainName", "CONTOSO"))!;

        Assert.Equal(expected, EventPredicateEvaluator.Matches(EventMonitoringPresetCatalog.Get(EventMonitoringPreset.AccountLockouts).Predicate!, failure));
    }

    [Fact]
    public void AGroupPolicyLinkEventShowsACompleteListAndNotWhatChanged() {
        string both = Link(First) + Link(Second);
        var before = Assert.IsType<ADGroupPolicyLinks>(LinkChange("%%14675", Link(First)));
        var after = Assert.IsType<ADGroupPolicyLinks>(LinkChange("%%14674", both));

        Assert.Equal(new[] { "{" + First + "}" }, before.GroupPolicyNames);
        Assert.Equal(new[] { "{" + First + "}", "{" + Second + "}" }, after.GroupPolicyNames);
        // The first policy was linked all the time.
        Assert.DoesNotContain("unlinked", before.Action, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith("before the change", before.Action, StringComparison.Ordinal);
        Assert.EndsWith("after the change", after.Action, StringComparison.Ordinal);
        Assert.Single(before.GroupPolicyUnlink);
        Assert.Empty(before.GroupPolicyLink);

        static string Link(string id) => $"[LDAP://cn={{{id}}},cn=policies,cn=system,DC=contoso,DC=com;0]";
        static EventTypeRecord? LinkChange(string operation, string links) => Project(EventType.ADGroupPolicyLinks, Audit, 5136,
            ("ObjectClass", "organizationalUnit"), ("AttributeLDAPDisplayName", "gPLink"), ("AttributeValue", links), ("OperationType", operation));
    }

    [Theory]
    [InlineData("%%14674", "Value Added")]
    [InlineData("%%14675", "Value Deleted")]
    public void AGroupPolicyChangeSaysWhetherItsValueIsOldOrNew(string operation, string expected) {
        var change = Assert.IsType<ADGroupPolicyChanges>(Project(EventType.ADGroupPolicyChanges, Audit, 5136,
            ("ObjectClass", "groupPolicyContainer"), ("AttributeLDAPDisplayName", "displayName"), ("AttributeValue", "Servers"), ("OperationType", operation)));

        Assert.Equal(expected, change.OperationType);
    }

    [Theory]
    [InlineData(EventType.ActiveDirectoryAccountLifecycle, Audit, 4740, EventType.ADUserLockouts)]
    [InlineData(EventType.ActiveDirectoryAccountLifecycle, Audit, 4767, EventType.ADUserUnlocked)]
    [InlineData(EventType.GroupPolicyActivity, "Microsoft-Windows-GroupPolicy", 1058, EventType.GroupPolicyFailed)]
    public void ACombinedTypeIncludesWhatItsDescriptionNames(EventType combined, string provider, int eventId, EventType expected) {
        EventObject source = Create(provider, eventId, EventTypeCatalog.GetSources(new[] { expected }).Single().LogName);

        Assert.Equal(expected.ToString(), EventTypeCatalog.CreateEventRule(source, new[] { combined })?.TypeName);
    }

    [Theory]
    [InlineData(4783)]
    [InlineData(4789)]
    [InlineData(4790)]
    [InlineData(4792)]
    public void ApplicationGroupsAreGroupsToo(int eventId) {
        var change = Assert.IsType<ADGroupCreateDelete>(Project(EventType.ADGroupCreateDelete, Audit, eventId, ("TargetUserName", "Readers"), ("TargetDomainName", "CONTOSO")));

        Assert.Equal(@"CONTOSO\Readers", change.GroupName);
    }

    [Theory]
    [InlineData(4728, "MemberAdded")]
    [InlineData(4733, "MemberRemoved")]
    [InlineData(4747, "MemberRemoved")]
    [InlineData(4761, "MemberAdded")]
    [InlineData(4786, "MemberRemoved")]
    [InlineData(4787, "NonMemberAdded")]
    [InlineData(4788, "NonMemberRemoved")]
    public void AnExcludedAccountIsNoMember(int eventId, string expected) =>
        Assert.Equal(expected, Assert.IsType<ADGroupMembershipChange>(Project(EventType.ADGroupMembershipChange, Audit, eventId)).Change);

    [Theory]
    [InlineData(0x0020000000000000, true)]
    [InlineData(0x0010000000000000, false)]
    [InlineData(0, null)]
    public void APasswordChangeThatFailedIsNoSuccess(long keywords, bool? expected) {
        EventObject source = Create(Audit, 4723, "Security", keywords);

        Assert.Equal(expected, Assert.IsType<ADUserStatus>(EventTypeCatalog.CreateEventRule(source, new[] { EventType.ADUserStatus })).Succeeded);
    }

    [Theory]
    [InlineData("1", "NonzeroExitCode")]
    [InlineData("4294967295", "NonzeroExitCode")]
    [InlineData("2147942402", "ErrorCode")]
    [InlineData("3221225477", "ErrorCode")]
    public void AnExitCodeIsAnErrorOnlyWhenWindowsUsesItForOne(string code, string expected) =>
        Assert.Equal(expected, Assert.IsType<ScheduledTaskFailed>(Project(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 201, ("ResultCode", code))).FailureKind);

    [Theory]
    [InlineData(7045, "ServiceName", "OpenPFService", false)]
    [InlineData(7045, "ServiceName", "npcap_wifi", true)]
    [InlineData(7045, "ServiceName", "NetGroup Packet Filter Driver", true)]
    [InlineData(7035, "param1", "Microsoft Network Monitor 3 Driver", true)]
    public void OnlyPacketCaptureDriversCount(int eventId, string field, string service, bool expected) =>
        Assert.Equal(expected, Project(EventType.NetworkMonitorDriverLoaded, ServiceControl, eventId, (field, service)) != null);

    [Fact]
    public void AStoppedDriverServiceIsNotAStartedOne() =>
        Assert.Equal("stop", Assert.IsType<NetworkMonitorDriverLoaded>(Project(EventType.NetworkMonitorDriverLoaded, ServiceControl, 7035, ("param1", "npcap"), ("param2", "stop"))).Control);

    [Theory]
    [InlineData(1, "Sleep Transition Failed")]
    [InlineData(2, "System Dirty Reboot")]
    [InlineData(9, "System Dirty Reboot")]
    public void AFailedSleepIsNoDirtyReboot(byte version, string expected) {
        EventObject source = Create("Microsoft-Windows-Kernel-Power", 41, "System", version: version);

        Assert.Equal(expected, Assert.IsType<OSUncleanShutdown>(EventTypeCatalog.CreateEventRule(source, new[] { EventType.OSUncleanShutdown })).Action);
    }

    private static EventTypeRecord? Project(EventType type, string provider, int eventId, params (string Name, string Value)[] data) =>
        EventTypeCatalog.CreateEventRule(Create(provider, eventId, EventTypeCatalog.GetSources(new[] { type }).Single().LogName, data: data), new[] { type });

    private static EventObject Create(string provider, int eventId, string channel, long keywords = 0, byte version = 0, params (string Name, string Value)[] data) =>
        new SavedEventRecord {
            ProviderName = provider, Channel = channel, EventId = eventId, Keywords = keywords, Version = version,
            Computer = "dc01.contoso.com", TimeCreatedUtc = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
            Data = data.ToDictionary(static item => item.Name, static item => item.Value)
        }.ToEventObject("type-meaning-fixture", EventReadMode.StructuredData);
}

using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestTypedEventFields {
    [Theory]
    [InlineData(EventType.KerberosTicketFailure, 4772, "FailureCode", "0x25", "FailureCode", "0x25")]
    [InlineData(EventType.KerberosTicketFailure, 4771, "Status", "0x18", "FailureCode", "0x18")]
    [InlineData(EventType.KerberosTicketFailure, 4771, "IpAddress", "::ffff:10.0.0.5", "IpAddress", "10.0.0.5")]
    [InlineData(EventType.KerberosTicketFailure, 4771, "Status", "0x18", "StatusText", "KdcErrPreauthFailed (0x00000018)")]
    [InlineData(EventType.KerberosTicketFailure, 4773, "FailureCode", "0x25", "StatusText", "KrbApErrSkew (0x00000025)")]
    [InlineData(EventType.KerberosTicketFailure, 4773, "TargetUserName", "alex@CONTOSO.COM", "AccountName", "alex@CONTOSO.COM")]
    [InlineData(EventType.KerberosTicketFailure, 4771, "TargetUserName", "alex", "FailedStep", "PreAuthentication")]
    [InlineData(EventType.KerberosTicketFailure, 4773, "TargetUserName", "alex", "FailedStep", "ServiceTicket")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "TargetUserName", "alex@CONTOSO.COM", "AccountName", "alex@CONTOSO.COM")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "TicketOptions", "0x40810000", "UnusualTicketOptions", "False")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "TicketOptions", "0x40810010", "UnusualTicketOptions", "False")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "TicketOptions", "0x60810010", "UnusualTicketOptions", "True")]
    [InlineData(EventType.KerberosServiceTicket, 4770, "TicketOptions", "0x00010002", "UnusualTicketOptions", "False")]
    [InlineData(EventType.KerberosServiceTicket, 4770, "TicketOptions", "0x10010002", "UnusualTicketOptions", "True")]
    [InlineData(EventType.KerberosTGTRequest, 4768, "PreAuthType", "0x10", "PreAuthType", "PublicKeyRequest")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "ServiceName", "krbtgt", "UnusualTicketOptions", "False")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "Status", "0x1B", "StatusText", "KdcErrMustUseUser2User (0x0000001B)")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "Status", "0x1F", "StatusText", "KrbApErrBadIntegrity (0x0000001F)")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "Status", "0x20", "StatusText", "KrbApErrTktExpired (0x00000020)")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "Status", "0x25", "StatusText", "KrbApErrSkew (0x00000025)")]
    [InlineData(EventType.KerberosServiceTicket, 4769, "TicketEncryptionType", "0x14", "EncryptionType", "AES256_CTS_HMAC_SHA384_192")]
    [InlineData(EventType.ADUserLogonFailed, 4625, "SubStatus", "0xc000006d", "SubStatus", "StatusLogonFailure")]
    [InlineData(EventType.ADUserLogonFailed, 4625, "Status", "0xc0000999", "Status", "0xC0000999")]
    [InlineData(EventType.ADUserLogon, 4624, "VirtualAccount", "%%1842", "VirtualAccount", "Yes")]
    [InlineData(EventType.ADUserLogon, 4624, "VirtualAccount", "%%1843", "VirtualAccount", "No")]
    [InlineData(EventType.ADGroupEnumeration, 4798, "TargetUserName", "alex", "UserAffected", @"CONTOSO\alex")]
    [InlineData(EventType.ADGroupEnumeration, 4798, "TargetUserName", "alex", "GroupName", "")]
    [InlineData(EventType.ADGroupEnumeration, 4798, "TargetSid", "S-1-5-21-1000-2000-3000-1105", "GroupSid", "")]
    [InlineData(EventType.ADGroupEnumeration, 4799, "TargetSid", "S-1-5-32-544", "GroupSid", "S-1-5-32-544")]
    [InlineData(EventType.ScheduledTaskCreated, 4698, "SubjectUserName", "alex", "Who", @"CONTOSO\alex")]
    [InlineData(EventType.ADGroupEnumeration, 4799, "TargetUserName", "Administrators", "GroupName", @"CONTOSO\Administrators")]
    [InlineData(EventType.ObjectDeletion, 4660, "HandleId", "0x1a4", "HandleId", "0x1a4")]
    public void TypedRecordsShowWhatWindowsRecorded(EventType type, int eventId, string dataName, string data, string field, string expected) {
        EventObject source = CreateEvent(eventId, "Microsoft-Windows-Security-Auditing", "Security");
        source.Data["TargetDomainName"] = "CONTOSO";
        source.Data["SubjectDomainName"] = "CONTOSO";
        source.Data[dataName] = data;

        EventObservation observation = EventObservation.Create(source, EventTypeCatalog.CreateEventRule(source, new[] { type }));

        Assert.Equal(type.ToString(), observation.TypeName);
        Assert.Equal(expected, observation.Fields[field]?.ToString());
    }

    [Fact]
    public void ShutdownTimeComesFromTheEventData() {
        EventObject source = CreateEvent(13, "Microsoft-Windows-Kernel-General", "System");
        source.Data["StopTime"] = "2026-08-28T09:59:30.0000000Z";

        var shutdown = new Rules.Windows.OSShutdown(source);

        Assert.Equal(new DateTime(2026, 8, 28, 9, 59, 30, DateTimeKind.Utc), shutdown.ActionTimestampUtc);
    }

    [Theory]
    [InlineData("MSExchangeIS", true)]
    [InlineData("MSExchangeIS Mailbox Store", true)]
    [InlineData("Contoso Backup", false)]
    public void ExchangeDatabaseEventsComeFromTheInformationStore(string provider, bool expected) {
        EventObject source = CreateEvent(9526, provider, "Application");

        Assert.Equal(expected, EventTypeCatalog.CreateEventRule(source, new[] { EventType.ExchangeDatabaseMounted }) != null);
    }

    [Fact]
    public void EveryAssignedUserRightIsListed() {
        EventObject source = CreateEvent(4704, "Microsoft-Windows-Security-Auditing", "Security");
        source.Data["PrivilegeList"] = "SeBackupPrivilege\r\n\t\t\tSeRestorePrivilege";

        var change = new Rules.ActiveDirectory.ADUserRightsAssignment(source);

        Assert.Equal(new[] { "SeBackupPrivilege", "SeRestorePrivilege" }, change.Rights);
    }

    [Theory]
    [InlineData("container", "CN=Machine,CN={11111111-2222-3333-4444-555555555555},CN=Policies,CN=System,DC=contoso,DC=com", true)]
    [InlineData("container", "CN=Printers,DC=contoso,DC=com", false)]
    [InlineData("groupPolicyContainer", "CN={11111111-2222-3333-4444-555555555555},CN=Policies,CN=System,DC=contoso,DC=com", true)]
    public void OnlyContainersOfPoliciesAreGroupPolicyChanges(string objectClass, string objectDn, bool expected) {
        EventObject source = CreateEvent(5136, "Microsoft-Windows-Security-Auditing", "Security");
        source.Data["ObjectClass"] = objectClass;
        source.Data["ObjectDN"] = objectDn;

        Assert.Equal(expected, EventTypeCatalog.CreateEventRule(source, new[] { EventType.ADGroupPolicyChanges }) != null);
    }

    [Theory]
    [InlineData(@"\alex", "", "alex")]
    [InlineData("alex", "", "alex")]
    [InlineData(@"CONTOSO\alex", "CONTOSO", "alex")]
    [InlineData(@"\", "", "")]
    public void AnAccountWithoutADomainHasOnlyItsName(string account, string domain, string user) =>
        Assert.Equal((domain, user), Reports.Security.SecurityEventText.SplitAccount(account));

    private static EventObject CreateEvent(int eventId, string provider, string channel) {
        var metadata = new NativeEventMetadata(
            provider, providerId: null, eventId, qualifiers: null, level: 0, task: 0, opcode: 0, keywords: 0,
            new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc), recordId: 1, activityId: null, relatedActivityId: null,
            processId: 1, threadId: 2, channel, machineName: "dc01.contoso.com", userId: null, version: 1);
        return new EventObject(metadata, queriedMachine: "dc01.contoso.com", containerLog: channel);
    }
}

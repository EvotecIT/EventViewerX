using System;
using System.Collections.Generic;
using System.Diagnostics.Eventing.Reader;
using System.Reflection;
using System.Runtime.Serialization;
using System.Security.Principal;
using EventViewerX.Rules.ActiveDirectory;
using EventViewerX.Rules.DHCP;
using EventViewerX.Rules.Logging;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventObjectTypedAccessors
{
    [Fact]
    public void TryGetDataValue_KnownField_IsCaseInsensitive()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ipaddress"] = "10.20.30.40"
        });

        Assert.True(eo.TryGetDataValue(KnownEventField.IpAddress, out var ipAddress));
        Assert.Equal("10.20.30.40", ipAddress);
    }

    [Fact]
    public void TryGetDataValue_KnownField_CustomMapping_IsCaseInsensitive()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["clientip"] = "172.16.10.25",
            ["hwaddress"] = "AA-BB-CC-DD-EE-11",
            ["privilegelist"] = "SeBackupPrivilege SeRestorePrivilege"
        });

        Assert.True(eo.TryGetDataValue(KnownEventField.ClientIp, out var clientIp));
        Assert.Equal("172.16.10.25", clientIp);

        Assert.True(eo.TryGetDataValue(KnownEventField.HwAddress, out var hwAddress));
        Assert.Equal("AA-BB-CC-DD-EE-11", hwAddress);

        Assert.True(eo.TryGetDataValue(KnownEventField.PrivilegeList, out var privilegeList));
        Assert.Equal("SeBackupPrivilege SeRestorePrivilege", privilegeList);
    }

    [Fact]
    public void TryGetDataEnum_ParsesHexAndPrefixedValues()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>
        {
            ["Status"] = "0xC000006D",
            ["SubStatus"] = "0xC0000072",
            ["FailureReason"] = "%%2313",
            ["LogonType"] = "3"
        });

        Assert.True(eo.TryGetDataEnum(KnownEventField.Status, out StatusCode status, EventFieldNumericBase.Hexadecimal));
        Assert.Equal(StatusCode.StatusLogonFailure, status);

        Assert.True(eo.TryGetDataEnum(KnownEventField.SubStatus, out SubStatusCode subStatus, EventFieldNumericBase.Hexadecimal));
        Assert.Equal(SubStatusCode.StatusAccountDisabled, subStatus);

        Assert.True(eo.TryGetDataEnum(KnownEventField.FailureReason, out FailureReason failureReason, EventFieldNumericBase.Decimal, "%%"));
        Assert.Equal(FailureReason.UnknownUserNameOrBadPassword, failureReason);

        Assert.True(eo.TryGetDataEnum(KnownEventField.LogonType, out LogonType logonType, EventFieldNumericBase.Decimal));
        Assert.Equal(LogonType.Network, logonType);
    }

    [Fact]
    public void TryGetMessageValue_TextPayload_UsesSpecialKeyMapping()
    {
        var eo = BuildEventObject(messageData: new Dictionary<string, string>
        {
            ["#text"] = "payload from xml text node"
        });

        Assert.True(eo.TryGetMessageValue(KnownEventField.TextPayload, out var payload));
        Assert.Equal("payload from xml text node", payload);
    }

    [Fact]
    public void ADUserLogonFailed_ParsesTypedEnumFields()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>
        {
            ["WorkstationName"] = "CLIENT01",
            ["TargetUserName"] = "john.smith",
            ["TargetDomainName"] = "contoso",
            ["IpAddress"] = "192.168.0.11",
            ["IpPort"] = "50001",
            ["LogonProcessName"] = "NtLmSsp",
            ["LogonType"] = "3",
            ["Status"] = "0xC000006D",
            ["SubStatus"] = "0xC0000072",
            ["FailureReason"] = "%%2313",
            ["LmPackageName"] = "NTLM V2",
            ["KeyLength"] = "128",
            ["ProcessId"] = "0x3e7",
            ["ProcessName"] = "C:\\Windows\\System32\\lsass.exe",
            ["TransmittedServices"] = "-",
            ["AuthenticationPackageName"] = "NTLM"
        });

        var rule = new ADUserLogonFailed(eo);

        Assert.Equal(LogonType.Network, rule.LogonType);
        Assert.Equal(StatusCode.StatusLogonFailure, rule.Status);
        Assert.Equal(SubStatusCode.StatusAccountDisabled, rule.SubStatus);
        Assert.Equal(FailureReason.UnknownUserNameOrBadPassword, rule.FailureReason);
        Assert.Equal("NTLM", rule.PackageName);
        Assert.Equal("CLIENT01", rule.Who);
    }

    [Fact]
    public void ADUserLogon_ParsesTypedLogonType()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["logontype"] = "3",
            ["subjectusername"] = "svc.account",
            ["subjectdomainname"] = "contoso"
        });

        var rule = new ADUserLogon(eo);

        Assert.Equal(LogonType.Network, rule.LogonType);
        Assert.Equal("contoso\\svc.account", rule.Who);
    }

    [Fact]
    public void ADUserLogonNTLMv1_ParsesKnownFieldsCaseInsensitive()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["lmPackageName"] = "NTLM V1",
            ["ipaddress"] = "10.10.10.50",
            ["ipport"] = "61542",
            ["logonprocessname"] = "NtLmSsp",
            ["logontype"] = "3",
            ["targetusername"] = "john.smith",
            ["targetdomainname"] = "contoso",
            ["subjectusername"] = "svc.account",
            ["subjectdomainname"] = "contoso",
            ["authenticationpackagename"] = "NTLM",
            ["keylength"] = "128",
            ["processid"] = "0x3e7",
            ["processname"] = "C:\\Windows\\System32\\lsass.exe"
        });

        var rule = new ADUserLogonNTLMv1(eo);

        Assert.Equal("10.10.10.50", rule.IpAddress);
        Assert.Equal("61542", rule.IpPort);
        Assert.Equal(LogonType.Network, rule.LogonType);
        Assert.Equal("contoso\\john.smith", rule.ObjectAffected);
        Assert.Equal("contoso\\svc.account", rule.Who);
        Assert.Equal("NTLM V1", rule.LmPackageName);
        Assert.Equal("NTLM", rule.PackageName);
    }

    [Fact]
    public void ADUserLockouts_ReadsTheCallingComputerThatWindowsStoresAsTargetDomain()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["TargetUserName"] = "john.smith",
            ["TargetDomainName"] = "CLIENT01",
            ["SubjectUserName"] = "DC01$",
            ["SubjectDomainName"] = "CONTOSO"
        });

        var rule = new ADUserLockouts(eo);

        Assert.Equal("CLIENT01", rule.CallerComputerName);
        Assert.Equal("CONTOSO\\john.smith", rule.UserAffected);
    }

    [Theory]
    [InlineData("CN=John Smith,OU=Users,DC=contoso,DC=com", "CN=John Smith,OU=Users,DC=contoso,DC=com")]
    [InlineData("-", "S-1-5-21-1-2-3-1105")]
    public void ADGroupMembershipChange_NamesTheMember(string recordedName, string expected)
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["MemberName"] = recordedName,
            ["MemberSid"] = "S-1-5-21-1-2-3-1105",
            ["TargetUserName"] = "Domain Admins",
            ["TargetDomainName"] = "CONTOSO"
        });

        Assert.Equal(expected, new ADGroupMembershipChange(eo).MemberName);
    }

    [Fact]
    public void ADUserUnlocked_NamesTheAccountWithItsDomain()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["targetdomainname"] = "contoso",
            ["targetusername"] = "john.smith",
            ["subjectusername"] = "admin",
            ["subjectdomainname"] = "contoso"
        });

        var rule = new ADUserUnlocked(eo);

        Assert.Equal("contoso\\john.smith", rule.UserAffected);
        Assert.Equal("contoso\\admin", rule.Who);
    }

    [Fact]
    public void GetValueFromDataDictionary_IsCaseInsensitive_AndSupportsReverseOrder()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["subjectusername"] = "svc.account",
            ["subjectdomainname"] = "contoso"
        });

        var combined = eo.GetValueFromDataDictionary("SubjectUserName", "SubjectDomainName", "\\", reverseOrder: true);

        Assert.Equal("contoso\\svc.account", combined);
    }

    [Fact]
    public void GetValueFromDataDictionary_KnownFieldOverload_UsesCanonicalKeys()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["targetusername"] = "john.smith",
            ["targetdomainname"] = "contoso"
        });

        var combined = eo.GetValueFromDataDictionary(KnownEventField.TargetUserName, KnownEventField.TargetDomainName, "\\", reverseOrder: true);

        Assert.Equal("contoso\\john.smith", combined);
    }

    [Fact]
    public void GetValueFromDataDictionary_MixedKnownFieldString_UsesFallbackKey()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["clientip"] = "172.16.1.15"
        });

        var value = eo.GetValueFromDataDictionary(KnownEventField.IpAddress, "ClientIP");

        Assert.Equal("172.16.1.15", value);
    }

    [Fact]
    public void GetSubjectAccountOrEmpty_UsesKnownSubjectFieldsCaseInsensitive()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["subjectusername"] = "svc.account",
            ["subjectdomainname"] = "contoso"
        });

        var value = eo.GetSubjectAccountOrEmpty();

        Assert.Equal("contoso\\svc.account", value);
    }

    [Fact]
    public void GetTargetAccountOrEmpty_UsesKnownTargetFieldsCaseInsensitive()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["targetusername"] = "john.smith",
            ["targetdomainname"] = "contoso"
        });

        var value = eo.GetTargetAccountOrEmpty();

        Assert.Equal("contoso\\john.smith", value);
    }

    [Fact]
    public void ADComputerChangeDetailed_CanHandle_IsCaseInsensitiveForObjectClass()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["objectclass"] = "COMPUTER"
        });

        var rule = new ADComputerChangeDetailed(eo);

        Assert.True(rule.CanHandle(eo));
    }

    [Theory]
    [InlineData("computer")]
    [InlineData("group")]
    [InlineData("user")]
    [InlineData("organizationalUnit")]
    [InlineData("printQueue")]
    public void DirectoryMove_WhenMessageIsNotEnglish_ReadsOldAndNewLocation(string objectClass)
    {
        const string oldLocation = "CN=Example,OU=Old,DC=example,DC=test";
        const string newLocation = "CN=Example,OU=New,DC=example,DC=test";
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ObjectClass"] = objectClass,
            ["OldObjectDN"] = oldLocation,
            ["NewObjectDN"] = newLocation
        }, id: 5139, messageSubject: "Ein Verzeichnisdienstobjekt wurde verschoben.");

        (string From, string To) moved = objectClass switch
        {
            "computer" => Locations(new ADComputerChangeDetailed(eo), static rule => rule.ComputerObject, static rule => rule.FieldValue),
            "group" => Locations(new ADGroupChangeDetailed(eo), static rule => rule.Group, static rule => rule.FieldValue),
            "user" => Locations(new ADUserChangeDetailed(eo), static rule => rule.User, static rule => rule.FieldValue),
            "organizationalUnit" => Locations(new ADOrganizationalUnitChangeDetailed(eo), static rule => rule.OrganizationalUnit, static rule => rule.FieldValue),
            _ => Locations(new ADOtherChangeDetailed(eo), static rule => rule.User, static rule => rule.FieldValue)
        };

        Assert.Equal((oldLocation, newLocation), moved);
    }

    private static (string, string) Locations<T>(T rule, Func<T, string> from, Func<T, string> to) => (from(rule), to(rule));

    [Theory]
    [InlineData(5137, "Organizational Unit Created")]
    [InlineData(5139, "Organizational Unit Moved")]
    [InlineData(5141, "Organizational Unit Deleted")]
    public void OrganizationalUnitChange_WhenMessageIsNotEnglish_NamesTheOperation(int id, string expected)
    {
        var eo = BuildEventObject(new Dictionary<string, string> { ["ObjectClass"] = "organizationalUnit" }, id: id, messageSubject: string.Empty);

        Assert.Equal(expected, new ADOrganizationalUnitChangeDetailed(eo).OperationType);
    }

    [Fact]
    public void ADGroupChange_SelectsUniversalSecurityGroupChanges()
    {
        Assert.Contains(4755, Assert.Single(EventTypeCatalog.GetDefinition(EventType.ADGroupChange).Sources).EventIds);
    }

    [Fact]
    public void DhcpLeaseCreated_UsesKnownFieldOrFallbackClientIp()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["clientip"] = "10.20.30.40",
            ["macaddress"] = "AA-BB-CC-DD-EE-FF"
        });

        var rule = new DhcpLeaseCreated(eo);

        Assert.Equal("10.20.30.40", rule.IPAddress);
        Assert.Equal("AA-BB-CC-DD-EE-FF", rule.MacAddress);
    }

    [Fact]
    public void DhcpLeaseCreated_WhenHwAndMacPresent_UsesCombinedValue()
    {
        var eo = BuildEventObject(data: new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["ipaddress"] = "10.20.30.41",
            ["hwaddress"] = "AA-BB-CC-DD-EE-01",
            ["macaddress"] = "AA-BB-CC-DD-EE-FF"
        });

        var rule = new DhcpLeaseCreated(eo);

        Assert.Equal("10.20.30.41", rule.IPAddress);
        Assert.Equal("AA-BB-CC-DD-EE-01\\AA-BB-CC-DD-EE-FF", rule.MacAddress);
    }

    private static EventObject BuildEventObject(
        Dictionary<string, string>? data = null,
        Dictionary<string, string>? messageData = null,
        int id = 4625,
        string messageSubject = "An account failed to log on.")
    {
        var record = (FakeEventRecord)FormatterServices.GetUninitializedObject(typeof(FakeEventRecord));
        SetField(record, "_provider", "Microsoft-Windows-Security-Auditing");
        SetField(record, "_log", "Security");
        SetField(record, "_id", id);

        var eo = new EventObject(record, "testhost", EventReadMode.Metadata);
        eo.MessageSubject = messageSubject;
        eo.ContainerLog = "Security";
        eo.XMLData = "<Event></Event>";
        eo.GatheredFrom = "testhost";
        eo.GatheredLogName = "Security";
        SetProperty(eo, nameof(EventObject.MessageLines), Array.Empty<string>());
        SetProperty(eo, nameof(EventObject.Data), data ?? new Dictionary<string, string>());
        SetProperty(eo, nameof(EventObject.MessageData), messageData ?? new Dictionary<string, string>());
        SetProperty(eo, nameof(EventObject.Attachments), Array.Empty<byte[]>());
        SetProperty(eo, nameof(EventObject.NicIdentifiers), new List<string>());
        return eo;
    }

    private static void SetField(object target, string name, object value)
    {
        var f = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        f!.SetValue(target, value);
    }

    private static void SetProperty(object target, string name, object value)
    {
        var p = target.GetType().GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
        p!.SetValue(target, value);
    }

    private sealed class FakeEventRecord : EventRecord
    {
        private readonly int _id;
        private readonly string _log;
        private readonly string _provider;

        public FakeEventRecord(int id, string log, string provider)
        {
            _id = id;
            _log = log;
            _provider = provider;
        }

        public override string ProviderName => _provider;
        public override string LogName => _log;
        public override string MachineName => Environment.MachineName;
        public override int Id => _id;
        public override byte? Level => 4;
        public override int? Task => null;
        public override long? Keywords => null;
        public override IEnumerable<string> KeywordsDisplayNames => Array.Empty<string>();
        public override short? Opcode => 0;
        public override string OpcodeDisplayName => string.Empty;
        public override string TaskDisplayName => string.Empty;
        public override Guid? ProviderId => null;
        public override Guid? ActivityId => null;
        public override Guid? RelatedActivityId => null;
        public override int? ProcessId => 0;
        public override int? ThreadId => 0;
        public override string LevelDisplayName => "Information";
        public override string FormatDescription() => string.Empty;
        public override string FormatDescription(IEnumerable<object> values) => string.Empty;
        public override IList<EventProperty> Properties => Array.Empty<EventProperty>();
        public override DateTime? TimeCreated => DateTime.UtcNow;
        public override int? Qualifiers => null;
        public override long? RecordId => 1;
        public override byte? Version => 2;
        public override SecurityIdentifier UserId => null!;
        public override EventBookmark Bookmark => null!;

        protected override void Dispose(bool disposing)
        {
        }

        public override string ToXml() => "<Event></Event>";
    }
}

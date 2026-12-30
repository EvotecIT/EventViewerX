using System.Reflection;
using EventViewerX.Reporting;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Classic events have numbered values, so every type has to know what each number means for each event.</summary>
public class TestServerEventTypes {
    private const string Directory = "Microsoft-Windows-ActiveDirectory_DomainService";
    private const string Dns = "Microsoft-Windows-DNSServer";
    private const string Ntlm = "Microsoft-Windows-NTLM";
    private const string Cluster = "Microsoft-Windows-FailoverClustering";
    private const string HyperV = "Microsoft-Windows-Hyper-V-VMMS";

    [Theory]
    [InlineData(EventType.ADReplicationProblem, Directory, 2042, "2026-11-01 10:00|a|DC02|60", "Problem=OfflineTooLong|LastSuccess=2026-11-01 10:00|Partner=DC02|TombstoneLifetimeDays=60")]
    [InlineData(EventType.ADReplicationProblem, "NTDS KCC", 1925, "DC=corp|x|Access is denied.|CN=NTDS Settings,CN=DC03|y|5", "Problem=LinkFailed|Partition=DC=corp|Partner=CN=NTDS Settings,CN=DC03|ErrorCode=5|Error=Access is denied.")]
    [InlineData(EventType.ADReplicationProblem, Directory, 2087, "DC02|guid._msdcs.corp|11004|No data", "Problem=NameNotResolved|Partner=DC02|PartnerDnsName=guid._msdcs.corp|ErrorCode=11004")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 5014, "g|DC02|Domain System Volume|9036|Paused", "State=PartnerUnavailable|Healthy=False|Partner=DC02|ReplicationGroup=Domain System Volume|ErrorCode=9036")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 4604, @"g|C:\SYSVOL|SYSVOL Share|Domain System Volume|i|m|0", @"State=Ready|Healthy=True|Folder=C:\SYSVOL|Partner=")]
    [InlineData(EventType.ManagedServiceAccountPasswordRead, Directory, 2947, "CN=gmsa,DC=corp|S-1-5-21-1000-2000-3000-1105|192.0.2.10:49152|8995", "Succeeded=False|CallerSid=S-1-5-21-1000-2000-3000-1105|ClientAddress=192.0.2.10|ErrorCode=8995")]
    [InlineData(EventType.NetlogonWeakConnection, "NETLOGON", 5828, "client|CORP2$|CORP2|192.0.2.10", "Denied=True|AccountName=CORP2$|Domain=CORP2|ClientAddress=192.0.2.10")]
    [InlineData(EventType.SqlBackup, "MSSQLSERVER", 3041, "BACKUP DATABASE [Sales]]EU] TO DISK = 'x'", "Succeeded=False|Database=Sales]EU|Instance=MSSQLSERVER")]
    [InlineData(EventType.SqlBackup, "MSSQLSERVER", 3041, "BACKUP DATABASE \"Sales \"\"EU\"\"\" TO DISK = 'x'", "Database=Sales \"EU\"")]
    [InlineData(EventType.SqlDatabaseProblem, "MSSQL$PROD", 9002, "Sales|LOG_BACKUP", "Problem=LogFull|Database=Sales|Reason=LOG_BACKUP|Instance=PROD")]
    [InlineData(EventType.SqlLoginFailed, "MSSQL$PROD", 18456, "app| Reason: Password did not match.| [CLIENT: 192.0.2.10]", "Reason=Refused|AccountName=app|ClientAddress=192.0.2.10|Detail=Reason: Password did not match.")]
    public void NumberedValuesGetTheirMeaning(EventType type, string provider, int eventId, string values, string expected) =>
        AssertFields(type, provider, eventId, values.Split('|').Select(static (value, index) => ("NoNameA" + index, value)), expected);

    [Theory]
    [InlineData(EventType.TrustChanged, "Microsoft-Windows-Security-Auditing", 4706, "SubjectUserName=admin|SubjectDomainName=CORP|DomainName=PARTNER|TdoDirection=3|TdoType=2|SidFilteringEnabled=%%1796", @"Who=CORP\admin|Action=TrustCreated|TrustedDomain=PARTNER|Direction=Bidirectional|TrustType=ActiveDirectory")]
    [InlineData(EventType.DnsRecordChanged, Dns, 515, "Type=1|NAME=web|RDATA=C000020A|Zone=corp.example.com", "Action=RecordCreated|RecordType=A|Data=192.0.2.10")]
    [InlineData(EventType.DnsRecordChanged, Dns, 516, "Type=5|NAME=www|RDATA=0A03|Zone=corp.example.com", "Data=0A03")]
    [InlineData(EventType.DnsRecordChanged, Dns, 516, "Type=5|NAME=www|RDATA=0A020377656204636F727000|Zone=corp.example.com", "Data=web.corp")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7038, @"param1=Agent|param2=CORP\svc|param3=%%1326", @"ServiceName=Agent|FailureKind=SignInFailure|ServiceAccount=CORP\svc|Error=%%1326")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7011, "param1=30000|param2=Agent", "ServiceName=Agent|FailureKind=NotResponding|TimeoutMilliseconds=30000")]
    [InlineData(EventType.HyperVMigration, HyperV, 20415, "Parameter0=APP01|Parameter1=id|Parameter2=0.4", "VmName=APP01|Result=Sent|BlackoutSeconds=0.4|PartnerHost=")]
    [InlineData(EventType.HyperVMigration, HyperV, 21024, "VmName=APP01|VmId=id|Parameter0=HOST1", "VmName=APP01|Result=Failed|PartnerHost=HOST1|BlackoutSeconds=")]
    [InlineData(EventType.HyperVVirtualMachineShutdown, "Microsoft-Windows-Hyper-V-Worker", 18504, "VmName=APP01|VmId=id|Force=false|Reason=Host update", "VmName=APP01|Action=ShutDownFromHost|Reason=Host update")]
    [InlineData(EventType.ClusterResourceFailed, Cluster, 1230, "ResourceName=Disk 1|ResourceType=Physical Disk|ResTypeDll=clusres.dll", "Problem=TimedOut|Resource=Disk 1|ResourceType=Physical Disk")]
    [InlineData(EventType.ClusterResourceFailed, Cluster, 1069, "ResourceName=SQL|ResourceGroup=SQL role|ResTypeDll=SQL Server|ApplicationErrorCode=5|ErrorCause=Denied", "Problem=ResourceFailed|Role=SQL role|ResourceType=SQL Server|ErrorCode=5")]
    public void NamedValuesGetTheirMeaning(EventType type, string provider, int eventId, string values, string expected) =>
        AssertFields(type, provider, eventId, values.Split('|').Select(static item => (item.Substring(0, item.IndexOf('=')), item.Substring(item.IndexOf('=') + 1))), expected);

    // Sign 0x10, always sign 0x8000 and key exchange 0x40000000 decide whether a session was protected.
    [Theory]
    [InlineData(4022, "0x60088215", "0x0", "Present", "Signed")]
    [InlineData(4022, "0x60088215", "0x0", "Missing", "Incomplete")]
    [InlineData(4022, "0x20088215", "0x0", "Present", "Incomplete")]
    [InlineData(4022, "0x60088205", "0x0", "Present", "SignPlaceholder")]
    [InlineData(4022, "0x60080205", "0x0", "Present", "SignMissing")]
    [InlineData(4022, "0x60088215", "0x80090302", "Present", "UnsupportedFunction")]
    [InlineData(4022, "0x60088215", "0xc000006d", "Present", "AuthenticationFailed")]
    [InlineData(4022, "0x60088215", "", "Present", "Unknown")]
    [InlineData(4020, "0x60088215", "", "Present", "Signed")]
    [InlineData(4020, "", "", "Present", "Unknown")]
    public void NtlmSessionsSayWhetherTheyWereSigned(int eventId, string flags, string status, string key, string expected) =>
        AssertFields(EventType.NtlmUsage, Ntlm, eventId, new[] {
            ("Username", "alice"), ("DomainName", "CORP"), ("NegotiatedFlags", flags), ("Status", status), ("SessionKeyStatus", key), ("TargetMachine", "Not Found"), ("NtlmUsageId", "2")
        }, @"Signing=" + expected + @"|AccountName=CORP\alice|Peer=");

    [Fact]
    public void ANullSessionIsAnonymousWhateverItNegotiated() =>
        AssertFields(EventType.NtlmUsage, Ntlm, 4021, new[] { ("NtlmUsageId", "11"), ("NegotiatedFlags", "0x60088215"), ("SessionKeyStatus", "Present") }, "Signing=Anonymous");

    [Theory]
    [InlineData("DC02", true)]
    [InlineData("dc02.corp.example.com", true)]
    [InlineData("DC0", false)]
    [InlineData("", false)]
    [InlineData("DC03", true, "CN=NTDS Settings,CN=DC03,CN=Servers,CN=DC01,CN=Sites,CN=Configuration,DC=corp")]
    [InlineData("DC01", false, "CN=NTDS Settings,CN=DC03,CN=Servers,CN=DC01,CN=Sites,CN=Configuration,DC=corp")]
    public void AReplicationProblemConcernsOnlyTheControllerItNames(string controller, bool expected, string partner = "DC02") {
        EventObject source = Create(EventType.ADReplicationProblem, Directory, 2087, new[] { ("NoNameA0", partner), ("NoNameA1", "guid._msdcs.corp.example.com") });
        Assert.Equal(expected, new Rules.ActiveDirectory.ADReplicationProblem(source).Concerns(controller));
    }

    [Fact]
    public void AReportNamesTheSameReplicationPartnerForRawAndTypedRecords() {
        foreach ((string field, string value) in new[] { ("NoNameA0", "DC02"), ("Partner", "DC02") }) {
            EventReportIssue issue = Assert.Single(EventReportAnalyzer.Analyze(EventReportEngine.CreateStored(new[] {
                new EventReportRow {
                    Type = "Generic", Provider = Directory, EventId = 2087, TimeCreated = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc), RecordId = 1,
                    SourceComputer = "DC01", SourceLog = "Directory Service", Message = "Synthetic event", Values = new Dictionary<string, object?> { [field] = value }
                }
            }, new[] { EventReportSectionSchema.CreateGeneric() }, "Synthetic report")).Problems);
            Assert.Contains(issue.Evidence, static fact => fact.Label == "Partner" && fact.Value == "DC02");
        }
    }

    [Fact]
    public void EveryPresetReadsAvailableEventsAndItsFilterKnowsTheirFields() {
        foreach (EventMonitoringPreset preset in Enum.GetValues<EventMonitoringPreset>()) {
            EventMonitoringPresetDefinition definition = EventMonitoringPresetCatalog.Get(preset);
            Assert.NotEmpty(EventTypeCatalog.GetSources(definition.Types));
            Assert.NotNull(new EventTypeQuery(definition.Types) { Predicate = definition.Predicate });
        }
    }

    [Fact]
    public void ExhaustedMemoryNamesTheLargestProgram() {
        // Windows nests these values and gives every program the same names.
        const string xml = """
            <Event xmlns="http://schemas.microsoft.com/win/2004/08/events/event"><System><Provider Name="Microsoft-Windows-Resource-Exhaustion-Detector" /><EventID>2004</EventID><Channel>System</Channel><Computer>server-fixture</Computer><TimeCreated SystemTime="2026-12-01T08:00:00Z" /></System>
            <UserData><MemoryExhaustionInfo xmlns="urn:example"><SystemInfo><SystemCommitLimit>1000</SystemCommitLimit><SystemCommitCharge>990</SystemCommitCharge></SystemInfo><ProcessInfo>
            <Process_1><Name>first.exe</Name><ID>10</ID><CommitCharge>500</CommitCharge></Process_1><Process_2><Name>second.exe</Name><ID>20</ID><CommitCharge>300</CommitCharge></Process_2></ProcessInfo></MemoryExhaustionInfo></UserData></Event>
            """;
        Dictionary<string, string> live = TestParseXml.Parse(xml);
        foreach (IEnumerable<KeyValuePair<string, string>> data in new IEnumerable<KeyValuePair<string, string>>[] { live, SavedEventXmlProjector.Create(xml).Data }) {
            AssertFields(EventType.MemoryExhausted, "Microsoft-Windows-Resource-Exhaustion-Detector", 2004, data.Select(static item => (item.Key, item.Value)),
                "CommitLimitBytes=1000|CommitChargeBytes=990|LargestProcess=first.exe|LargestProcessId=10|LargestProcessBytes=500");
        }
    }

    private static void AssertFields(EventType type, string provider, int eventId, IEnumerable<(string Name, string Value)> data, string expected) {
        EventTypeRecord record = Assert.IsAssignableFrom<EventTypeRecord>(EventTypeCatalog.CreateEventRule(Create(type, provider, eventId, data), new[] { type }));
        Assert.Equal(type.ToString(), record.TypeName);
        foreach (string item in expected.Split('|')) {
            string name = item.Substring(0, item.IndexOf('='));
            FieldInfo field = Assert.IsAssignableFrom<FieldInfo>(record.GetType().GetField(name));
            Assert.Equal(item.Substring(name.Length + 1), field.GetValue(record)?.ToString() ?? string.Empty);
        }
    }

    private static EventObject Create(EventType type, string provider, int eventId, IEnumerable<(string Name, string Value)> data) => new SavedEventRecord {
        ProviderName = provider, Channel = EventTypeCatalog.GetSources(new[] { type }).First().LogName, EventId = eventId,
        Computer = "server-fixture", TimeCreatedUtc = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
        Data = data.ToDictionary(static item => item.Name, static item => item.Value)
    }.ToEventObject("server-types-fixture", EventReadMode.StructuredData);
}

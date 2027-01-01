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
    private const string HyperVWorker = "Microsoft-Windows-Hyper-V-Worker";
    private const string Audit = "Microsoft-Windows-Security-Auditing";
    private const string Laps = "Microsoft-Windows-LAPS";
    private const string Authority = "Microsoft-Windows-CertificationAuthority";
    private const string Defender = "Microsoft-Windows-Windows Defender";
    private const string NetlogonSecurity = "Microsoft-Windows-Security-Netlogon";
    private const string RemoteDesktop = "Microsoft-Windows-TerminalServices-LocalSessionManager";

    [Theory]
    [InlineData(EventType.ADReplicationProblem, Directory, 2042, "2026-11-01 10:00|a|DC02|60", "Problem=OfflineTooLong|LastSuccess=2026-11-01 10:00|Partner=DC02|TombstoneLifetimeDays=60")]
    [InlineData(EventType.ADReplicationProblem, "NTDS KCC", 1925, "DC=corp|x|Access is denied.|CN=NTDS Settings,CN=DC03|y|5", "Problem=LinkFailed|Partition=DC=corp|Partner=CN=NTDS Settings,CN=DC03|ErrorCode=5|Error=Access is denied.")]
    [InlineData(EventType.ADReplicationProblem, Directory, 2087, "DC02|guid._msdcs.corp|11004|No data", "Problem=NameNotResolved|Partner=DC02|PartnerDnsName=guid._msdcs.corp|ErrorCode=11004")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 5014, "g|DC02|Domain System Volume|9036|Paused", "State=PartnerUnavailable|Healthy=False|Partner=DC02|ReplicationGroup=Domain System Volume|ErrorCode=9036")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 5002, "g|DC02|Files|dc02.corp|DC02|192.0.2.10|1753|No endpoints", "State=PartnerUnavailable|Partner=DC02|ReplicationGroup=Files|ErrorCode=1753|Error=No endpoints")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 5004, "g|DC02|Files|dc02.corp|h", "State=PartnerReady|Healthy=True|Partner=DC02|ReplicationGroup=Files|ErrorCode=")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 2106, "g|C:|x", "State=Recovered|Healthy=True|Volume=C:")]
    [InlineData(EventType.SysvolReplicationState, "DFSR", 4604, @"g|C:\SYSVOL|SYSVOL Share|Domain System Volume|i|m|0", @"State=Ready|Healthy=True|Folder=C:\SYSVOL|Partner=")]
    [InlineData(EventType.ManagedServiceAccountPasswordRead, Directory, 2947, "CN=gmsa,DC=corp|S-1-5-21-1000-2000-3000-1105|192.0.2.10:49152|8995", "Succeeded=False|CallerSid=S-1-5-21-1000-2000-3000-1105|ClientAddress=192.0.2.10|ErrorCode=8995")]
    [InlineData(EventType.NetlogonWeakConnection, "NETLOGON", 5828, "client|CORP2$|CORP2|192.0.2.10", "Denied=True|AccountName=CORP2$|Domain=CORP2|ClientAddress=192.0.2.10")]
    [InlineData(EventType.SqlBackup, "MSSQLSERVER", 3041, "BACKUP DATABASE [Sales]]EU] TO DISK = 'x'", "Succeeded=False|Database=Sales]EU|Instance=MSSQLSERVER")]
    [InlineData(EventType.SqlBackup, "MSSQLSERVER", 3041, "BACKUP DATABASE \"Sales \"\"EU\"\"\" TO DISK = 'x'", "Database=Sales \"EU\"")]
    [InlineData(EventType.SqlBackup, "MSSQLSERVER", 18266, "Sales|2026/01/01|10:00:00|FILE=1|500|1|FILE=1, TYPE=DISK: {'x'}", "Kind=File|Succeeded=True|Database=Sales|Device=FILE=1, TYPE=DISK: {'x'}")]
    [InlineData(EventType.SqlBackup, "MSSQLSERVER", 18276, "Sales|2026/01/01|10:00:00|FILE=1|500|1|disk", "Kind=FileDifferential|Succeeded=True|Database=Sales|Device=disk")]
    [InlineData(EventType.SqlRestore, "MSSQLSERVER", 18269, "Sales|2026/01/01|10:00:00|FILE=1|1|disk", "Kind=File|Database=Sales|Device=disk")]
    [InlineData(EventType.SqlRestore, "MSSQLSERVER", 18271, "Sales|2026/01/01|10:00:00|1:1|1:2|1|disk", "Kind=Differential|Database=Sales|Device=disk")]
    [InlineData(EventType.SqlRestore, "MSSQLSERVER", 18277, "Sales|2026/01/01|10:00:00|FILE=1|1|disk", "Kind=FileDifferential|Database=Sales|Device=disk")]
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
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7001, "param1=Agent|param2=Queue|param3=%%1053", "ServiceName=Agent|FailureKind=DependencyFailed|Dependency=Queue|Error=%%1053")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7002, "param1=Agent|param2=Network", "FailureKind=DependencyFailed|Dependency=Network|Error=")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7003, "param1=Agent|param2=queue", "FailureKind=DependencyMissing|Dependency=queue|Error=")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7021, "param1=Agent", "ServiceName=Agent|FailureKind=StartFailure")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7041, @"param1=Agent|param2=CONTOSO\svc", @"ServiceName=Agent|FailureKind=SignInFailure|ServiceAccount=CONTOSO\svc|Error=")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7044, "param1=Agent|param2=16", "ServiceName=Agent|FailureKind=StartSlow")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7046, "param1=Agent", "ServiceName=Agent|FailureKind=NotResponding")]
    [InlineData(EventType.ServiceFailure, "Service Control Manager", 7011, "param1=30000|param2=Agent", "ServiceName=Agent|FailureKind=NotResponding|TimeoutMilliseconds=30000")]
    [InlineData(EventType.HyperVMigration, HyperV, 20415, "Parameter0=APP01|Parameter1=id|Parameter2=0.4", "VmName=APP01|Result=Sent|BlackoutSeconds=0.4|PartnerHost=")]
    [InlineData(EventType.HyperVMigration, HyperV, 21024, "VmName=APP01|VmId=id|Parameter0=HOST1", "VmName=APP01|Result=Failed|PartnerHost=HOST1|BlackoutSeconds=")]
    [InlineData(EventType.HyperVVirtualMachineShutdown, "Microsoft-Windows-Hyper-V-Worker", 18504, "VmName=APP01|VmId=id|Force=false|Reason=Host update", "VmName=APP01|Action=ShutDownFromHost|Reason=Host update")]
    [InlineData(EventType.ClusterResourceFailed, Cluster, 1230, "ResourceName=Disk 1|ResourceType=Physical Disk|ResTypeDll=clusres.dll", "Problem=TimedOut|Resource=Disk 1|ResourceType=Physical Disk")]
    [InlineData(EventType.ClusterResourceFailed, Cluster, 1069, "ResourceName=SQL|ResourceGroup=SQL role|ResTypeDll=SQL Server|ApplicationErrorCode=5|ErrorCause=Denied", "Problem=ResourceFailed|Role=SQL role|ResourceType=SQL Server|ErrorCode=5")]
    [InlineData(EventType.ADDatabaseNotBackedUp, Directory, 2089, "NoNameA0=DC=corp|NoNameA1=30", "Partition=DC=corp|LimitDays=30")]
    [InlineData(EventType.LdapChannelBindingFailed, Directory, 3039, @"NoNameA0=192.0.2.10:49152|NoNameA1=CORP\alice", @"Rejected=True|AccountName=CORP\alice|RemoteIp=192.0.2.10")]
    [InlineData(EventType.LdapChannelBindingSummary, Directory, 3040, "NoNameA0=360|NoNameA1=2|NoNameA2=1", "UnprotectedBinds=360|FailedValidations=2|UnsupportedClients=1")]
    [InlineData(EventType.ServiceInstalled, "Service Control Manager", 7045, @"ServiceName=Agent|ImagePath=C:\agent.exe|ServiceType=user mode service|StartType=auto start|AccountName=LocalSystem", @"ServiceName=Agent|ImagePath=C:\agent.exe|ServiceAccount=LocalSystem")]
    [InlineData(EventType.ServiceStartTypeChanged, "Service Control Manager", 7040, "param1=Remote agent|param2=auto start|param3=disabled|param4=agent", "ServiceName=Remote agent|InternalName=agent|OldStartType=auto start|NewStartType=disabled")]
    [InlineData(EventType.SqlRestore, "MSSQLSERVER", 18267, "NoNameA0=Sales", "Kind=Database|Database=Sales")]
    [InlineData(EventType.TemporaryProfileUsed, "Microsoft-Windows-User Profiles Service", 1515, "", "Reason=ProfileBackedUp")]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 201, @"TaskName=\Backup|ActionName=backup.exe|ResultCode=2147942402", @"TaskName=\Backup|FailureKind=ErrorCode|ResultCode=2147942402")]
    [InlineData(EventType.SqlDatabaseProblem, "MSSQLSERVER", 8957, "NoNameA2=Sales|NoNameA7=3", "Problem=CheckFoundErrors|Database=Sales|ErrorsFound=3")]
    [InlineData(EventType.LapsPasswordUpdated, Laps, 10045, "Data1=Data1|Data2=Data2", "Target=AfterUse|AccountName=Data1|FollowUpFailed=True")]
    [InlineData(EventType.DefenderThreatDetected, Defender, 1006, "Domain=Domain|User=User|Threat Name=Threat Name|Path Found=Path Found", @"User=Domain\User|ThreatName=Threat Name|Path=Path Found")]
    [InlineData(EventType.DefenderThreatAction, Defender, 1007, "Domain=Domain|User=User|Threat Name=Threat Name|Path=Path|Cleaning Action=Cleaning Action", @"User=Domain\User|Path=Path|ActionTaken=Cleaning Action")]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 133, "TaskName=TaskName|TaskEngineName=TaskEngineName|UserName=UserName", "FailureKind=TooManyRunning|RunAs=UserName")]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 151, "TaskName=TaskName|LogPoint=LogPoint|ResultCode=ResultCode", "FailureKind=StartFailed|ResultCode=ResultCode")]
    public void NamedValuesGetTheirMeaning(EventType type, string provider, int eventId, string values, string expected) =>
        AssertFields(type, provider, eventId, values.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries).Select(static item => (item.Substring(0, item.IndexOf('=')), item.Substring(item.IndexOf('=') + 1))), expected);

    // The value names of each event as its provider declares them. Every value carries its own name, so a mix-up shows.
    [Theory]
    [InlineData(EventType.DomainPolicyChanged, Audit, 4739, "DomainPolicyChanged|DomainName|SubjectUserName|SubjectDomainName|MinPasswordAge|MaxPasswordAge|LockoutThreshold|LockoutObservationWindow|LockoutDuration|PasswordProperties|MinPasswordLength|PasswordHistoryLength|MachineAccountQuota|DomainBehaviorVersion", @"Who=SubjectDomainName\SubjectUserName|Domain=DomainName|Policy=DomainPolicyChanged|FunctionalLevel=DomainBehaviorVersion")]
    [InlineData(EventType.DsrmPasswordChanged, Audit, 4794, "SubjectUserName|SubjectDomainName|Workstation|Status", @"Who=SubjectDomainName\SubjectUserName")]
    [InlineData(EventType.SamRequestBlocked, "Microsoft-Windows-Directory-Services-SAM", 16965, "Client SID:|Client Network Address:", "Reason=RemoteCallDenied|CallerSid=Client SID:|ClientAddress=Client Network Address:")]
    [InlineData(EventType.SamRequestBlocked, "Microsoft-Windows-Directory-Services-SAM", 16990, "Account name|Caller address|Caller SID", "Reason=WrongAccountType|AccountName=Account name|CallerSid=Caller SID|ClientAddress=Caller address")]
    [InlineData(EventType.SamRequestBlocked, "Microsoft-Windows-Directory-Services-SAM", 16998, "Computer Account SID:|Client User Account SID:", "Reason=ComputerAccountReuse|AccountName=Computer Account SID:|CallerSid=Client User Account SID:")]
    [InlineData(EventType.SidHistoryChanged, Audit, 4765, "SourceUserName|SourceSid|TargetUserName|TargetDomainName|SubjectUserName|SubjectDomainName", @"Who=SubjectDomainName\SubjectUserName|Succeeded=True|AccountAffected=TargetDomainName\TargetUserName|SourceAccountName=SourceUserName")]
    [InlineData(EventType.SmbClientNotProtected, "Microsoft-Windows-SMBServer", 3021, "ClientName|UserName", "Missing=Signing|ClientAddress=ClientName|Who=UserName")]
    [InlineData(EventType.CertificateAuthorityChanged, Audit, 4882, "SecuritySettings|SubjectUserName|SubjectDomainName", @"Who=SubjectDomainName\SubjectUserName|Change=Permissions|NewValue=SecuritySettings")]
    [InlineData(EventType.CertificateAuthorityChanged, Audit, 4891, "Node|Entry|Value|SubjectUserName|SubjectDomainName", @"Who=SubjectDomainName\SubjectUserName|Change=Setting|Setting=Node\Entry|NewValue=Value")]
    [InlineData(EventType.CertificateAuthorityChanged, Audit, 4892, "PropertyName|PropertyValue|SubjectUserName|SubjectDomainName", @"Who=SubjectDomainName\SubjectUserName|Change=Property|Setting=PropertyName|NewValue=PropertyValue")]
    [InlineData(EventType.CertificateAuthorityChanged, Audit, 4896, "TableId|SubjectUserName|SubjectDomainName", @"Who=SubjectDomainName\SubjectUserName|Change=RecordsDeleted|Setting=TableId")]
    [InlineData(EventType.CertificateAuthorityProblem, Authority, 58, "CACommonName|ErrorCode", "Problem=CertificateExpired|AuthorityName=CACommonName|Error=ErrorCode")]
    [InlineData(EventType.CertificateAuthorityProblem, Authority, 65, "URL|ErrorMessageText", "Problem=RevocationListNotPublished|Location=URL|Error=ErrorMessageText")]
    [InlineData(EventType.CertificateAuthorityProblem, Authority, 100, "CACommonName|ErrorCode", "Problem=NotStarted|AuthorityName=CACommonName|Error=ErrorCode")]
    [InlineData(EventType.CertificateRequested, Audit, 4886, "RequestId|Requester|Subject|SubjectAlternativeName|CertificateTemplate", "Action=Requested")]
    [InlineData(EventType.CertificateRequested, Audit, 4888, "RequestId|Requester|Disposition|Subject", "Action=Denied")]
    [InlineData(EventType.CertificateRevoked, Audit, 4870, "CertificateSerialNumber|RevocationReason|SubjectUserName|SubjectDomainName", @"Who=SubjectDomainName\SubjectUserName|SerialNumber=CertificateSerialNumber|Reason=RevocationReason")]
    [InlineData(EventType.CertificateTemplateChanged, Audit, 4900, "TemplateInternalName|TemplateVersion|TemplateDSObjectFQDN|DCDNSName|NewTemplateContent|NewSecurityDescriptor|OldTemplateContent|OldSecurityDescriptor", "Change=Permissions|Template=TemplateInternalName|TemplatePath=TemplateDSObjectFQDN|DomainController=DCDNSName|OldSettings=OldTemplateContent|NewSettings=NewTemplateContent|OldPermissions=OldSecurityDescriptor|NewPermissions=NewSecurityDescriptor")]
    [InlineData(EventType.ClusterNetworkProblem, Cluster, 1126, "InterfaceName|NodeName|NetworkName", "Problem=Unreachable|Network=NetworkName|Node=NodeName|Interface=InterfaceName")]
    [InlineData(EventType.ClusterNodeLost, Cluster, 1564, "ShareName", "Problem=WitnessUnavailable|Witness=ShareName")]
    [InlineData(EventType.ClusterNodeLost, Cluster, 1672, "NodeName|QuarantineExpiryTime", "Problem=Quarantined|Node=NodeName|QuarantinedUntil=QuarantineExpiryTime")]
    [InlineData(EventType.ClusterRoleMoved, Cluster, 1641, "GroupName|PreviousNodeName|DestinationNodeName|MoveReason", "Role=GroupName|FromNode=PreviousNodeName|ToNode=DestinationNodeName|Reason=MoveReason")]
    [InlineData(EventType.ClusterStorageProblem, Cluster, 1792, "ResourceName|ErrorCode|ReasonMessage", "Problem=DiskFailed|Resource=ResourceName|Error=ReasonMessage")]
    [InlineData(EventType.ClusterStorageProblem, Cluster, 5142, "VolumeName|ResourceName|ErrorCode", "Problem=VolumeUnavailable|Volume=VolumeName|Resource=ResourceName")]
    [InlineData(EventType.DnsDynamicUpdate, Dns, 519, "Type|NAME|RDATA|Zone|Source", "Action=RecordCreated|Name=NAME|RecordType=Type|ClientAddress=Source|Data=RDATA")]
    [InlineData(EventType.DnsServerSettingChanged, Dns, 537, "Forwarders", "Setting=Forwarders|NewValue=Forwarders")]
    [InlineData(EventType.DnsServerSettingChanged, Dns, 541, "Setting|NewValue", "")]
    [InlineData(EventType.DnsZoneChanged, Dns, 512, "Name", "Action=ZoneCreated|Zone=Name")]
    [InlineData(EventType.DnsZoneChanged, Dns, 514, "Zone|PropertyKey|NewValue", "Action=ZoneChanged|Setting=PropertyKey")]
    [InlineData(EventType.DnsZoneChanged, Dns, 573, "ChildZone|Zone|NameServer", "Action=DelegationAdded|NewValue=NameServer")]
    [InlineData(EventType.HyperVOperationFailed, HyperV, 16060, "VmName|VmId|Parameter0", "VirtualMachineId=VmId|Problem=PausedDiskFull|Volume=Parameter0")]
    [InlineData(EventType.HyperVOperationFailed, HyperV, 19100, "VmName|VmId|ErrorMessage|ErrorCode", "VirtualMachineId=VmId|Problem=DiskMergeFailed|Error=ErrorMessage")]
    [InlineData(EventType.HyperVReplicationProblem, HyperV, 33676, "VmName|VmId|ErrorMessage|ErrorCode|Parameter0|Parameter1", "VirtualMachineId=VmId|Problem=Failed|PrimaryServer=Parameter0|ReplicaServer=Parameter1|Error=ErrorMessage")]
    [InlineData(EventType.HyperVVirtualMachineFailure, HyperVWorker, 3450, "VmName|VmId|ErrorCodeString|ErrorCode", "VirtualMachineId=VmId|Failure=StartFailed|Error=ErrorCodeString")]
    [InlineData(EventType.HyperVVirtualMachineFailure, HyperVWorker, 18590, "VmName|VmId|VmErrorCode0|VmErrorMessage", "VirtualMachineId=VmId|Failure=GuestCrashed|ErrorCode=VmErrorCode0|Error=VmErrorMessage")]
    [InlineData(EventType.HyperVVirtualMachineFailure, HyperVWorker, 18602, "VmName|VmId|VmErrorCode", "VirtualMachineId=VmId|Failure=GuestCrashed|ErrorCode=VmErrorCode")]
    [InlineData(EventType.HyperVVirtualMachineLifecycle, HyperV, 13003, "VmName|VmId", "VirtualMachineId=VmId|Action=Deleted")]
    [InlineData(EventType.HyperVVirtualMachineStateChanged, HyperVWorker, 18512, "VmName|VmId", "VirtualMachineId=VmId|State=Reset")]
    [InlineData(EventType.AuthenticationPolicyFailure, Audit, 4820, "TargetUserName|TargetDomainName|DeviceName|ServiceName|Status|IpAddress|SiloName|PolicyName", @"Reason=DeviceNotAllowed|AccountAffected=TargetDomainName\TargetUserName|Device=DeviceName")]
    [InlineData(EventType.AuthenticationPolicyFailure, Audit, 4822, "AccountName|DeviceName|Status", "Reason=ProtectedUserNtlm|AccountAffected=AccountName|Device=DeviceName")]
    [InlineData(EventType.AuthenticationPolicyFailure, Audit, 4824, "TargetUserName|ServiceName|Status|IpAddress", "Reason=ProtectedUserKerberos|AccountAffected=TargetUserName")]
    [InlineData(EventType.LapsFailure, Laps, 10011, "Data1", "Reason=DirectoryQueryFailed|ErrorCode=Data1")]
    [InlineData(EventType.LapsFailure, Laps, 10013, "Data1|Data2", "Reason=AccountNotFound|AccountName=Data1|ErrorCode=Data2")]
    [InlineData(EventType.LapsFailure, Laps, 10019, "Data1|Data3", "Reason=PasswordNotSet|AccountName=Data1|ErrorCode=Data3")]
    [InlineData(EventType.LapsFailure, Laps, 10032, "Data3", "Reason=EntraSignInFailed|ErrorCode=Data3")]
    [InlineData(EventType.LapsFailure, Laps, 10043, "Data1|Data4", "Reason=PasswordNotSet|AccountName=Data1|ErrorCode=Data4")]
    [InlineData(EventType.LapsFailure, Laps, 10057, "Data1|Data2", "Reason=DomainControllerUnavailable|DomainController=Data1|ErrorCode=Data2")]
    [InlineData(EventType.LapsFailure, Laps, 10066, "Data1", "Reason=NoPermission|Container=Data1")]
    [InlineData(EventType.LapsFailure, Laps, 10025, "Data1", "Reason=EntraNotFound|ErrorCode=Data1")]
    [InlineData(EventType.LapsFailure, Laps, 10048, "", "Reason=RetriesExhausted")]
    [InlineData(EventType.LapsFailure, Laps, 10060, "", "Reason=WrongBackupDirectory")]
    [InlineData(EventType.LapsFailure, Laps, 10063, "", "Reason=WorkplaceJoined")]
    [InlineData(EventType.LapsFailure, Laps, 10064, "", "Reason=EncryptionDisabled")]
    [InlineData(EventType.LapsPasswordUpdated, Laps, 10020, "Data1", "Target=LocalAccount|AccountName=Data1|FollowUpFailed=False")]
    [InlineData(EventType.NtlmCredentialValidation, Audit, 4776, "TargetUserName|Workstation|Status", "AccountName=TargetUserName|Client=Workstation")]
    [InlineData(EventType.NtlmDomainUsage, NetlogonSecurity, 4030, "AccountName|AccountDomain|AccountMachine|ServerName|ForwarderName|ForwarderIP|NtlmVersion|ServiceBinding|Mic Status|AvFlagsStr|Status", @"AccountName=AccountDomain\AccountName|Client=AccountMachine|Server=ServerName|Forwarder=ForwarderName|ForwarderAddress=ForwarderIP|MicStatus=Mic Status|Flags=AvFlagsStr")]
    [InlineData(EventType.NtlmDomainUsage, NetlogonSecurity, 4032, "AccountName|AccountDomain|AccountMachine|ServerName|ServerIP|ServerOS|NtlmVersion|ServiceBinding|Mic Status|AvFlagsStr|Status", @"AccountName=AccountDomain\AccountName|Client=AccountMachine|Server=ServerName|ServerAddress=ServerIP|ServerOperatingSystem=ServerOS|MicStatus=Mic Status|Flags=AvFlagsStr")]
    [InlineData(EventType.NtlmRestriction, Ntlm, 8001, "TargetName|UserName|DomainName|ProcessName|ClientUserName|ClientDomainName", @"Blocked=False|Scope=Outgoing|AccountName=DomainName\UserName|Client=server-fixture|Server=TargetName|ProcessAccount=ClientDomainName\ClientUserName")]
    [InlineData(EventType.NtlmRestriction, Ntlm, 8002, "ProcessName|ClientUserName|ClientDomainName", @"Blocked=False|Scope=Incoming|Server=server-fixture|ProcessAccount=ClientDomainName\ClientUserName|AccountName=")]
    [InlineData(EventType.NtlmRestriction, Ntlm, 8003, "UserName|DomainName|Workstation|ProcessName", @"Blocked=False|Scope=Incoming|AccountName=DomainName\UserName|Client=Workstation|Server=server-fixture")]
    [InlineData(EventType.NtlmRestriction, NetlogonSecurity, 8004, "SChannelName|UserName|DomainName|WorkstationName", @"Blocked=False|Scope=Domain|AccountName=DomainName\UserName|Client=WorkstationName|Server=SChannelName")]
    [InlineData(EventType.DefenderProtectionChanged, Defender, 5001, "", "Protection=RealTimeProtection|Action=Disabled")]
    [InlineData(EventType.DefenderProtectionChanged, Defender, 5013, "Changed Type|Value", "Protection=TamperProtection|Action=Changed Type|Setting=Value")]
    [InlineData(EventType.DefenderRuleTriggered, Defender, 1121, "ID|User|Path|Process Name", "Protection=AttackSurfaceReduction|Blocked=True|Who=User|ProcessName=Process Name|Target=Path|RuleId=ID")]
    [InlineData(EventType.DefenderRuleTriggered, Defender, 1126, "ID|User|Destination|Process Name", "Protection=NetworkProtection|Blocked=True|Who=User|ProcessName=Process Name|Target=Destination|RuleId=ID")]
    [InlineData(EventType.GroupPolicyFailed, "Microsoft-Windows-GroupPolicy", 1101, "ErrorCode|ErrorDescription|DCName|DSObjectName", "FailureKind=DirectoryObject|DirectoryObject=DSObjectName|DomainController=DCName")]
    [InlineData(EventType.GroupPolicyFailed, "Microsoft-Windows-GroupPolicy", 1058, "ErrorCode|ErrorDescription|DCName|GPOCNName|FilePath", "FailureKind=PolicyFile|Error=ErrorDescription|DomainController=DCName|Policy=GPOCNName")]
    [InlineData(EventType.RemoteDesktopConnection, "Microsoft-Windows-TerminalServices-RemoteConnectionManager", 1149, "Param1|Param2|Param3", @"Who=Param2\Param1|ClientAddress=Param3")]
    [InlineData(EventType.RemoteDesktopSession, RemoteDesktop, 24, "User|Address", "Action=Disconnected|Who=User|ClientAddress=Address")]
    [InlineData(EventType.RemoteDesktopSession, RemoteDesktop, 39, "Source", "Action=DisconnectedBySession|Reason=Source")]
    [InlineData(EventType.RemoteDesktopSession, RemoteDesktop, 40, "Reason", "Action=DisconnectReason")]
    [InlineData(EventType.RemoteDesktopSignInFailed, "Microsoft-Windows-RemoteDesktopServices-RdpCoreTS", 140, "IPString", "ClientAddress=IPString")]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 101, "TaskName|UserContext|ResultCode", "FailureKind=StartFailed|RunAs=UserContext")]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 126, "TaskName|ResultCode", "TaskName=TaskName|FailureKind=ExecutionFailed|ResultCode=ResultCode")]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 202, "TaskName|ActionName|ResultCode", "FailureKind=ActionFailed")]
    [InlineData(EventType.ServiceInstalledSecurity, Audit, 4697, "SubjectUserName|SubjectDomainName|ServiceName|ServiceFileName|ServiceType|ServiceStartType|ServiceAccount", @"Who=SubjectDomainName\SubjectUserName|ImagePath=ServiceFileName|StartType=ServiceStartType")]
    [InlineData(EventType.WindowsUpdateInstalled, "Microsoft-Windows-WindowsUpdateClient", 19, "updateTitle", "UpdateTitle=updateTitle")]
    public void DeclaredValuesReachTheirFields(EventType type, string provider, int eventId, string names, string renamed) {
        string[] values = names.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries);
        EventTypeRecord record = AssertFields(type, provider, eventId, values.Select(static name => (name, name)), renamed);
        string[] shown = record.GetType().GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(field => field.GetValue(record)?.ToString() ?? string.Empty).ToArray();
        Assert.All(values, value => Assert.Contains(shown, text => text.Contains(value)));
    }

    [Theory]
    [InlineData(EventType.ScheduledTaskFailed, "Microsoft-Windows-TaskScheduler", 201, "ResultCode")]
    [InlineData(EventType.SqlDatabaseProblem, "MSSQLSERVER", 8957, "NoNameA7")]
    public void AResultWithoutErrorsIsNoFailure(EventType type, string provider, int eventId, string field) =>
        Assert.Null(EventTypeCatalog.CreateEventRule(Create(type, provider, eventId, new[] { (field, "0") }), new[] { type }));

    [Fact]
    public void ACheckWithoutItsCountIsNoDamage() =>
        Assert.Null(EventTypeCatalog.CreateEventRule(Create(EventType.SqlDatabaseProblem, "MSSQLSERVER", 8957, new[] { ("NoNameA2", "Sales") }), new[] { EventType.SqlDatabaseProblem }));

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

    [Theory]
    [InlineData(4021, "Not Found", "CORP", @"Workstation=PC01|TargetNameMissing=True|Peer=")]
    [InlineData(4021, "SRV01", "CORP", @"Workstation=PC01|TargetNameMissing=False|Peer=SRV01")]
    [InlineData(4023, "Not Found", "CORP", @"Workstation=PC02|TargetNameMissing=False|Peer=PC02")]
    public void NtlmSessionsNameTheComputerThatStartedThem(int eventId, string machine, string domain, string expected) =>
        AssertFields(EventType.NtlmUsage, Ntlm, eventId, new[] {
            ("Hostname", "PC01"), ("RemoteClientMachine", "PC02"), ("TargetMachine", machine), ("TargetDomain", domain)
        }, expected);

    [Fact]
    public void ANullSessionIsAnonymousWhateverItNegotiated() =>
        AssertFields(EventType.NtlmUsage, Ntlm, 4021, new[] { ("NtlmUsageId", "11"), ("NegotiatedFlags", "0x60088215"), ("SessionKeyStatus", "Present") }, "Signing=Anonymous|Workstation=server-fixture");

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

    // Registration repeats the sources of each type so that reading them needs no instance.
    [Fact]
    public void TheCatalogReadsTheEventsThatEachTypeDeclares() {
        foreach (EventType type in EventEnum.GetValues<EventType>()) {
            if (EventTypeCatalog.GetDefinition(type).RecordType is not { } record || EventTypeCatalog.GetUnavailableSourceReason(type) != null) { continue; }
            var rule = (EventRuleBase)System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(record);
            Assert.Equal(rule.EventIds.Distinct().OrderBy(static id => id), EventTypeCatalog.GetSources(new[] { type }).SelectMany(static source => source.EventIds).Distinct().OrderBy(static id => id));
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

    private static EventTypeRecord AssertFields(EventType type, string provider, int eventId, IEnumerable<(string Name, string Value)> data, string expected) {
        EventTypeRecord record = Assert.IsAssignableFrom<EventTypeRecord>(EventTypeCatalog.CreateEventRule(Create(type, provider, eventId, data), new[] { type }));
        Assert.Equal(type.ToString(), record.TypeName);
        foreach (string item in expected.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) {
            string name = item.Substring(0, item.IndexOf('='));
            FieldInfo field = Assert.IsAssignableFrom<FieldInfo>(record.GetType().GetField(name));
            Assert.Equal(item.Substring(name.Length + 1), field.GetValue(record)?.ToString() ?? string.Empty);
        }
        return record;
    }

    private static EventObject Create(EventType type, string provider, int eventId, IEnumerable<(string Name, string Value)> data) => new SavedEventRecord {
        ProviderName = provider, Channel = EventTypeCatalog.GetSources(new[] { type }).First().LogName, EventId = eventId,
        Computer = "server-fixture", TimeCreatedUtc = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
        Data = data.ToDictionary(static item => item.Name, static item => item.Value)
    }.ToEventObject("server-types-fixture", EventReadMode.StructuredData);
}

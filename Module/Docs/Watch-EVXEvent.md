---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Watch-EVXEvent
## SYNOPSIS
Shows events while they happen, until you press Ctrl+C.

## SYNTAX
### TypedFilter (Default)
```powershell
Watch-EVXEvent -Filter <Object> [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Channel
```powershell
Watch-EVXEvent [-LogName] <string[]> [[-EventId] <int[]>] [-ProviderName <string[]>] [-Keywords <long[]>] [-Level <Level[]>] [-UserId <string[]>] [-NamedDataFilter <hashtable>] [-NamedDataExcludeFilter <hashtable>] [-FilterXPath <string>] [-Filter <Object>] [-MachineName <List[string]>] [-StartTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Provider
```powershell
Watch-EVXEvent [[-EventId] <int[]>] -ProviderName <string[]> [-Keywords <long[]>] [-Level <Level[]>] [-UserId <string[]>] [-NamedDataFilter <hashtable>] [-NamedDataExcludeFilter <hashtable>] [-Filter <Object>] [-MachineName <List[string]>] [-StartTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Hashtable
```powershell
Watch-EVXEvent [-FilterHashtable] <hashtable[]> [-MachineName <List[string]>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Xml
```powershell
Watch-EVXEvent [-FilterXml] <xml> [-MachineName <List[string]>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Type
```powershell
Watch-EVXEvent [-Type] <EventType[]> [-Where <Object>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Preset
```powershell
Watch-EVXEvent [-Preset] <EventMonitoringPreset> [-Where <Object>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

### Definition
```powershell
Watch-EVXEvent -Definition <Object> [-Where <Object>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxEvents <long>] [-TimeOut <TimeSpan>] [-ExpandData] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-SessionTimeoutMs <int>] [-RemoteMessageText] [-MaxConcurrency <int>] [<CommonParameters>]
```

## DESCRIPTION
Takes the logs, event types, presets, definitions and filters of Get-EVXEvent, but no saved files and no end time. At the prompt it fills the screen with a live view: how many events arrive, the newest ones, and who and what appears most. Ctrl+C closes the view and leaves a summary.

In a pipeline, a variable or a script it returns the same objects as Get-EVXEvent, one by one as they arrive. Use MaxEvents or TimeOut to end it there.

Every log of every computer is watched on its own. One that can't be opened or stops answering is reported, and the others go on.

## EXAMPLES

### EXAMPLE 1
```powershell
Watch-EVXEvent -Type ADUserLogonFailed -MachineName DC01, DC02
```

Fills the screen with the failed sign-ins of both servers until Ctrl+C.

### EXAMPLE 2
```powershell
Watch-EVXEvent -LogName System, Application -Level Error, Warning
```

Shows new errors and warnings of this computer.

### EXAMPLE 3
```powershell
Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 -TimePeriod Last1Hour
```

Shows the lockouts of the last hour first and then every new one.

### EXAMPLE 4
```powershell
Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 | ForEach-Object { "$($_.UserAffected) was locked out" }
```

Runs the script block as soon as an account is locked out.

### EXAMPLE 5
```powershell
$shutdown = Watch-EVXEvent -LogName System -EventId 1074 -MaxEvents 1 -TimeOut 01:00:00
```

Waits up to an hour for a planned restart or shutdown and returns its event.

## PARAMETERS

### -Authentication
How to sign in to the other computers.

```yaml
Type: EventLogAuthentication
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values: Default, Negotiate, Kerberos, Ntlm

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Collector
Windows Event Collector computers whose ForwardedEvents log holds the events of other computers.

```yaml
Type: List`1
Parameter Sets: TypedFilter, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential
Account for the other computers.

```yaml
Type: PSCredential
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Definition
Custom EventViewerX definition or the path of its JSON file.

```yaml
Type: Object
Parameter Sets: Definition
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventId
Event identifiers to watch.

```yaml
Type: Int32[]
Parameter Sets: Channel, Provider
Aliases: Id
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ExpandData
Adds the event data as separate properties to the returned objects.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: Expand
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FallbackMessageCulture
Language of messages that don't exist in MessageCulture.

```yaml
Type: CultureInfo
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Filter
A filter from New-EVXFilter.

```yaml
Type: Object
Parameter Sets: TypedFilter, Channel, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FilterHashtable
Hashtables as Get-WinEvent takes them, with LogName or ProviderName and values to match.

```yaml
Type: Hashtable[]
Parameter Sets: Hashtable
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FilterXml
A complete Windows Event Log QueryList document.

```yaml
Type: XmlDocument
Parameter Sets: Xml
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FilterXPath
A Windows Event Log XPath expression for every LogName. It can't be combined with the other filters.

```yaml
Type: String
Parameter Sets: Channel
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Keywords
Event keywords to watch.

```yaml
Type: Int64[]
Parameter Sets: Channel, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Level
Event levels to watch, such as Error and Warning.

```yaml
Type: Level[]
Parameter Sets: Channel, Provider
Aliases: None
Possible values: LogAlways, Critical, Error, Warning, Informational, Verbose

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LogName
Logs to watch. Wildcards select several.

```yaml
Type: String[]
Parameter Sets: Channel
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Computers to watch. Without it this computer is watched.

```yaml
Type: List`1
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxConcurrency
How many logs and computers are opened at the same time, and how many threads write the messages of one log.

```yaml
Type: Int32
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: NumberOfThreads
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxEvents
Ends after this many events. Zero has no limit.

```yaml
Type: Int64
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MessageCulture
Language of the messages. The default is en-US.

```yaml
Type: CultureInfo
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MessageRegex
Shows only events whose message matches this regular expression.

```yaml
Type: Regex
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NamedDataExcludeFilter
Values that named EventData fields must not have.

```yaml
Type: Hashtable
Parameter Sets: Channel, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NamedDataFilter
Values that named EventData fields must have.

```yaml
Type: Hashtable
Parameter Sets: Channel, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
Built-in preset that combines event types with a filter.

```yaml
Type: EventMonitoringPreset
Parameter Sets: Preset
Aliases: None
Possible values: AuthenticationHealth, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AccountLockouts, RestartHistory, NtlmRetirement, TierZeroChanges, DirectoryHealth, CertificateAuthority, RemoteAccess, SqlServerHealth, HyperVHealth, ClusterHealth

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProviderName
Event providers to watch, in every log they write to or only in those of LogName. Wildcards select several.

```yaml
Type: String[]
Parameter Sets: Channel, Provider
Aliases: Source, Provider
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReadMode
What is read of every event. Types, presets and definitions default to StructuredDataAndMessage, the others to Message.

```yaml
Type: EventReadMode
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values: Metadata, Message, StructuredData, RawXml, Full, StructuredDataAndMessage

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RemoteMessageText
Always asks the other computer to write the messages. By default this computer writes them itself, once a comparison
has shown that both write the same text for that kind of event.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SessionTimeoutMs
How long to wait for a computer that doesn't answer, in milliseconds. Zero takes the module's setting.

```yaml
Type: Int32
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: TimeoutMs
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StartTime
Also shows the events since this time that are already in the logs.

```yaml
Type: DateTime
Parameter Sets: TypedFilter, Channel, Provider, Type, Preset, Definition
Aliases: DateFrom
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimeOut
Ends after this time, such as 30s, 15m or 01:30:00.

```yaml
Type: TimeSpan
Parameter Sets: TypedFilter, Channel, Provider, Hashtable, Xml, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimePeriod
Also shows the events since the start of this period that are already in the logs.

```yaml
Type: TimePeriod
Parameter Sets: TypedFilter, Channel, Provider, Type, Preset, Definition
Aliases: None
Possible values: PastHour, CurrentHour, PastDay, CurrentDay, PastMonth, CurrentMonth, PastQuarter, CurrentQuarter, Last3Days, Last7Days, Last14Days, Last1Hour, Last2Hours, Last3Hours, Last6Hours, Last12Hours, Last16Hours, Last24Hours, Today, Yesterday, Everything, TillLastMonday, TillLastTuesday, TillLastWednesday, TillLastThursday, TillLastFriday, TillLastSaturday, TillLastSunday, Last15Minutes, Last30Minutes, Last30Days

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
Built-in event types to watch. Each type knows its logs and event identifiers.

```yaml
Type: EventType[]
Parameter Sets: Type
Aliases: NamedEvent, NamedEvents
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -UserId
User identifiers to watch.

```yaml
Type: String[]
Parameter Sets: Channel, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Where
An EventPredicate, its JSON, or the path of its JSON file.

```yaml
Type: Object
Parameter Sets: Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.EventObject`
- `EventViewerX.EventTypeRecord`
- `EventViewerX.CustomEventRecord`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md)
- [Get-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md)
- [Show-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md)
- [Export-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md)
- [Measure-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXStoredEvent
## SYNOPSIS
Reads events from an event store.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXStoredEvent [-Path] <string> [-Type <EventType[]>] [-DefinitionName <string[]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-EventId <int[]>] [-EventRecordId <long[]>] [-ProviderName <string[]>] [-SourceComputer <string[]>] [-LogName <string[]>] [-Where <Object>] [-MaxEvents <long>] [-MaxCandidates <long>] [-Oldest] [<CommonParameters>]
```

## DESCRIPTION
Filters by type, computer, time and more, and returns each row as it is read, so a large history needs little memory. When MaxEvents or MaxCandidates ends the search early, the command says so.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXStoredEvent -Path C:\Data\events.db -Type ActiveDirectoryAuthentication -StartTime (Get-Date).AddDays(-1) -MaxEvents 1000
```

Returns at most 1000 events of the last day.

## PARAMETERS

### -DefinitionName
Stable built-in or custom definition names.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EndTime
Inclusive upper event-time boundary.

```yaml
Type: DateTime
Parameter Sets: __AllParameterSets
Aliases: DateTo
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventId
Exact event identifiers.

```yaml
Type: Int32[]
Parameter Sets: __AllParameterSets
Aliases: Id
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventRecordId
Record identifiers on the source computer.

```yaml
Type: Int64[]
Parameter Sets: __AllParameterSets
Aliases: RecordId
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LogName
Original source channels. * and ? stand for any text.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxCandidates
Maximum candidate rows evaluated when managed filtering is needed.

```yaml
Type: Int64
Parameter Sets: __AllParameterSets
Aliases: MaxEventsScanned
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxEvents
Maximum rows emitted; zero streams every match.

```yaml
Type: Int64
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Oldest
Emit oldest rows first.

```yaml
Type: SwitchParameter
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
EventStore SQLite database path.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: FromStore
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProviderName
Provider names.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: Source, Provider
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SourceComputer
Computers that wrote the events.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StartTime
Inclusive lower event-time boundary.

```yaml
Type: DateTime
Parameter Sets: __AllParameterSets
Aliases: DateFrom
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimePeriod
Named relative time range, such as Last24Hours.

```yaml
Type: TimePeriod
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: PastHour, CurrentHour, PastDay, CurrentDay, PastMonth, CurrentMonth, PastQuarter, CurrentQuarter, Last3Days, Last7Days, Last14Days, Last1Hour, Last2Hours, Last3Hours, Last6Hours, Last12Hours, Last16Hours, Last24Hours, Today, Yesterday, Everything, TillLastMonday, TillLastTuesday, TillLastWednesday, TillLastThursday, TillLastFriday, TillLastSaturday, TillLastSunday, Last15Minutes, Last30Minutes, Last30Days

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
Built-in event definitions to select.

```yaml
Type: EventType[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Where
Filter on the fields of the events: a simple script block, an EventPredicate, or JSON.

```yaml
Type: Object
Parameter Sets: __AllParameterSets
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

- `EventViewerX.Reporting.EventReportRow`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md)
- [Test-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md)
- [Backup-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md)
- [Restore-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md)
- [Invoke-EVXStoreRetention](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

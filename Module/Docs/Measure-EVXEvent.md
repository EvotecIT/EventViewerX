---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Measure-EVXEvent
## SYNOPSIS
Counts events: how many, how often, by whom and when.

## SYNTAX
### Input (Default)
```powershell
Measure-EVXEvent -InputObject <Object> [-GroupBy <string[]>] [-Bucket <EventAggregationBucket>] [-TimeZoneId <string>] [-Measure <Object[]>] [-Top <int>] [-TopScope <EventAggregationTopScope>] [-RankingMeasure <string>] [-WindowStart <DateTime>] [-WindowEnd <DateTime>] [-MaximumGroups <int>] [-MaximumDistinctValues <int>] [-MaximumStateBytes <long>] [<CommonParameters>]
```

### Store
```powershell
Measure-EVXEvent -FromStore <string> [-Type <EventType[]>] [-Preset <EventMonitoringPreset>] [-DefinitionName <string[]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-SourceComputer <string[]>] [-GroupBy <string[]>] [-Bucket <EventAggregationBucket>] [-TimeZoneId <string>] [-Measure <Object[]>] [-Top <int>] [-TopScope <EventAggregationTopScope>] [-RankingMeasure <string>] [-WindowStart <DateTime>] [-WindowEnd <DateTime>] [-MaximumGroups <int>] [-MaximumDistinctValues <int>] [-MaximumStateBytes <long>] [-Explain] [<CommonParameters>]
```

## DESCRIPTION
Returns totals, groups, distinct values, the first and last time, rates and trends over time, for events from the pipeline or from an event store. A store does the counting itself, so large histories stay fast.

For a report object, the result also says whether all sources were read. For single events from a pipeline that is unknown, because nobody can tell whether some are missing.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXEvent -Type ADUserLogonFailed -TimePeriod Last24Hours | Measure-EVXEvent -GroupBy ObjectAffected
```

Returns a row for each account with its number of failed sign-ins.

### EXAMPLE 2
```powershell
Measure-EVXEvent -FromStore C:\EventViewerX\events.db -Preset AuthenticationHealth -Bucket Hour -GroupBy Type
```

Counts the events of the preset for every hour, from an event store.

### EXAMPLE 3
```powershell
Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last7Days | Measure-EVXEvent -GroupBy Type -Measure 'Count', 'DistinctCount:SourceComputer:Sources'
```

A measure is written as Operation:Field:OutputName:RateUnit. Hashtables work too.

## PARAMETERS

### -Bucket
Calendar trend bucket.

```yaml
Type: EventAggregationBucket
Parameter Sets: Input, Store
Aliases: None
Possible values: None, Hour, Day, Week, Month

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DefinitionName
Stored definition names to include.

```yaml
Type: String[]
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EndTime
Stored event upper time boundary.

```yaml
Type: DateTime
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Explain
Returns the selected stored execution owner without aggregating.

```yaml
Type: SwitchParameter
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FromStore
SQLite EventStore path.

```yaml
Type: String
Parameter Sets: Store
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -GroupBy
Fields to group by, such as Who or Computer.

```yaml
Type: String[]
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -InputObject
Events to count, or one report. Only a report can say whether all sources were read.

```yaml
Type: Object
Parameter Sets: Input
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -MaximumDistinctValues
Maximum distinct values retained per measure.

```yaml
Type: Int32
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumGroups
Maximum aggregation groups retained.

```yaml
Type: Int32
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumStateBytes
Maximum approximate managed aggregation-state bytes.

```yaml
Type: Int64
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Measure
What to calculate, as Operation:Field:OutputName:RateUnit or a hashtable. Without it, the number of events.

```yaml
Type: Object[]
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
Preset whose events to count in the store.

```yaml
Type: EventMonitoringPreset
Parameter Sets: Store
Aliases: None
Possible values: AuthenticationHealth, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AccountLockouts, RestartHistory, NtlmRetirement, TierZeroChanges, DirectoryHealth, CertificateAuthority, RemoteAccess, SqlServerHealth, HyperVHealth, ClusterHealth

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RankingMeasure
Measure output used for top-N ranking.

```yaml
Type: String
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SourceComputer
Stored source computers to include.

```yaml
Type: String[]
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StartTime
Stored event lower time boundary.

```yaml
Type: DateTime
Parameter Sets: Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimeZoneId
Time zone for hours and days. UTC is the fastest for a store.

```yaml
Type: String
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Top
Maximum ranked groups returned. Zero returns every group.

```yaml
Type: Int32
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TopScope
Global or per-bucket top-N scope.

```yaml
Type: EventAggregationTopScope
Parameter Sets: Input, Store
Aliases: None
Possible values: GlobalGroup, PerBucket

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
Stored built-in event types to include.

```yaml
Type: EventType[]
Parameter Sets: Store
Aliases: None
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -WindowEnd
End of the time range for a rate without buckets.

```yaml
Type: DateTime
Parameter Sets: Input, Store
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -WindowStart
Start of the time range for a rate without buckets.

```yaml
Type: DateTime
Parameter Sets: Input, Store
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

- `System.Object`

## OUTPUTS

- `EventViewerX.Reporting.EventAggregationResult`
- `EventViewerX.Storage.EventStoreAggregationPlan`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md)
- [Get-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md)
- [Show-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md)
- [Watch-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md)
- [Export-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

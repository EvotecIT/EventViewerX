---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Test-EVXReadiness
## SYNOPSIS
Checks whether computers are set up to log and deliver the events you need.

## SYNTAX
### Type (Default)
```powershell
Test-EVXReadiness [-Type] <EventType[]> [-ActiveDirectory <EventTargetDiscoveryScope>] [-Name <string>] [-IncludeTrustedForests] [-Collector <string>] [-SubscriptionName <string>] [-ExpectedSource <string[]>] [-DirectoryCredential <pscredential>] [-EventLogCredential <pscredential>] [-Authentication <EventLogAuthentication>] [-DiscoveryTimeoutMs <int>] [-MaximumDomainCount <int>] [-MaximumTargetCount <int>] [-ProbeTimeoutMs <int>] [-MaxEventsToScan <int>] [-MaximumHeartbeatAgeMinutes <int>] [<CommonParameters>]
```

### Scenario
```powershell
Test-EVXReadiness [-Scenario] <EventReadinessScenario> [-ActiveDirectory <EventTargetDiscoveryScope>] [-Name <string>] [-IncludeTrustedForests] [-Collector <string>] [-SubscriptionName <string>] [-ExpectedSource <string[]>] [-DirectoryCredential <pscredential>] [-EventLogCredential <pscredential>] [-Authentication <EventLogAuthentication>] [-DiscoveryTimeoutMs <int>] [-MaximumDomainCount <int>] [-MaximumTargetCount <int>] [-ProbeTimeoutMs <int>] [-MaxEventsToScan <int>] [-MaximumHeartbeatAgeMinutes <int>] [<CommonParameters>]
```

## DESCRIPTION
Looks at the logs, the audit policy, events that were really written and the settings of providers, and changes nothing. What can not be read for lack of permission is reported as Unknown.

## EXAMPLES

### EXAMPLE 1
```powershell
Test-EVXReadiness -Type ADUserLogonNTLMv1, KerberosServiceTicket
```

No Active Directory discovery occurs when a target is omitted.

### EXAMPLE 2
```powershell
Test-EVXReadiness -Scenario DailyActiveDirectoryReport -ActiveDirectory CurrentForest
```

Returns a result for each domain and each domain controller.

### EXAMPLE 3
```powershell
Test-EVXReadiness -Scenario AuthenticationMonitoring -Collector WEC01 -SubscriptionName EventViewerX-Authentication -ActiveDirectory CurrentForest
```

Reads the Forwarded Events log. On the collector itself, it also shows which domain controllers do not take part in the subscriptions.

## PARAMETERS

### -ActiveDirectory
Where to look for computers. Without it, only this computer.

```yaml
Type: EventTargetDiscoveryScope
Parameter Sets: Type, Scenario
Aliases: None
Possible values: LocalMachine, CurrentDomain, CurrentForest, Domain, Forest

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Authentication
Authentication package for remote Event Log probes.

```yaml
Type: EventLogAuthentication
Parameter Sets: Type, Scenario
Aliases: None
Possible values: Default, Negotiate, Kerberos, Ntlm

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Collector
Windows Event Collector assessed instead of direct source computers.

```yaml
Type: String
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DirectoryCredential
Credential used only for named directory discovery.

```yaml
Type: PSCredential
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DiscoveryTimeoutMs
Total directory discovery budget in milliseconds.

```yaml
Type: Int32
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventLogCredential
Credential used only for remote Event Log probes.

```yaml
Type: PSCredential
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ExpectedSource
Additional expected source computers for WEC runtime coverage.

```yaml
Type: String[]
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeTrustedForests
Traverses forest trusts only when forest discovery was explicitly selected.

```yaml
Type: SwitchParameter
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxEventsToScan
Maximum records inspected by each probe.

```yaml
Type: Int32
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumDomainCount
Most domains to look at.

```yaml
Type: Int32
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumHeartbeatAgeMinutes
Optional maximum accepted age, in minutes, for each WEC source heartbeat.
Requires Collector and SubscriptionName. Omit this parameter when the organization
has not selected a heartbeat-lag policy.

```yaml
Type: Int32
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaximumTargetCount
Most computers to return.

```yaml
Type: Int32
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Name
DNS name required by Domain or Forest scope.

```yaml
Type: String
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProbeTimeoutMs
Budget for each native Event Log probe in milliseconds.

```yaml
Type: Int32
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Scenario
Built-in workflow scenario to assess.

```yaml
Type: EventReadinessScenario
Parameter Sets: Scenario
Aliases: None
Possible values: None, DailyActiveDirectoryReport, AccountLockoutMonitoring, GroupPolicyMonitoring, AuthenticationMonitoring, SecurityMonitoring

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SubscriptionName
WEC subscription inspected for configuration and runtime source coverage.

```yaml
Type: String
Parameter Sets: Type, Scenario
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
Event types that you want to collect.

```yaml
Type: EventType[]
Parameter Sets: Type
Aliases: None
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.EventReadinessReport`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXReadiness.md)
- [Get-EVXRequirement](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXRequirement.md)
- [Get-EVXTarget](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXTarget.md)
- [Get-EVXKerberosImpact](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

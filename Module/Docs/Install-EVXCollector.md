---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Install-EVXCollector
## SYNOPSIS
Collects events of other computers in the Forwarded Events log of this one.

## SYNTAX
### Type (Default)
```powershell
Install-EVXCollector [-Name] <string> [-Type] <EventType[]> [-SourceComputer <string[]>] [-SourceGroup <string[]>] [-CollectorHostName <string>] [-ReadExistingEvents] [-Description <string>] [-TimeoutSeconds <int>] [-Force] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### Log
```powershell
Install-EVXCollector [-Name] <string> -LogName <string[]> [-EventId <int[]>] [-SourceComputer <string[]>] [-SourceGroup <string[]>] [-CollectorHostName <string>] [-ReadExistingEvents] [-Description <string>] [-TimeoutSeconds <int>] [-Force] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Sets this computer up as a Windows Event Collector, creates a subscription, sets up the computers that send the events, and waits until they report. Run it as administrator on the collector. The other computers need nothing installed, only an account with administrator rights, a running Remote Registry service, and a firewall that lets the collector manage their services and event logs remotely. Windows Remote Management restarts on them, which closes open remote sessions.

What was changed is remembered, so Uninstall-EVXCollector undoes these changes and leaves everything else alone. Two things stay: Windows Remote Management keeps accepting connections on the collector, and a subscription that -Force replaced does not come back.

## EXAMPLES

### EXAMPLE 1
```powershell
Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02 -WhatIf
```

Lists the planned changes on the collector and on the computers. Nothing is changed.

### EXAMPLE 2
```powershell
Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02
```

Returns one row for each computer that says whether it reports, and if not, what to do.

### EXAMPLE 3
```powershell
Install-EVXCollector -Name Servers -LogName System -EventId 41,6008 -SourceGroup 'Member Servers'
```

Allows the group and shows the group policy setting that its computers need.

## PARAMETERS

### -CollectorHostName
Name under which the computers reach this collector. Without it, the full name of this computer.

```yaml
Type: String
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Description
Description of the subscription.

```yaml
Type: String
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventId
Event IDs to collect from LogName. Without them, all events are collected.

```yaml
Type: Int32[]
Parameter Sets: Log
Aliases: Id
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Force
Replaces an existing subscription of this name. The replaced one can not be brought back, so save it first if you still need it.

```yaml
Type: SwitchParameter
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LogName
Logs to collect.

```yaml
Type: String[]
Parameter Sets: Log
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Name
Name of the subscription.

```yaml
Type: String
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReadExistingEvents
Collects events that are already in the logs too.

```yaml
Type: SwitchParameter
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SourceComputer
Computers that send their events.

```yaml
Type: String[]
Parameter Sets: Type, Log
Aliases: ComputerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SourceGroup
Groups of computers that may send events. Their computers are set up with a group policy.

```yaml
Type: String[]
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimeoutSeconds
Longest time to wait until the computers report. 0 does not wait.

```yaml
Type: Int32
Parameter Sets: Type, Log
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
Event types to collect.

```yaml
Type: EventType[]
Parameter Sets: Type
Aliases: None
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.EventForwardingCheckResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md)
- [Uninstall-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md)
- [Test-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md)
- [Add-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md)
- [Remove-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

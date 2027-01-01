---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Register-EVXReport
## SYNOPSIS
Creates an event report every day or every week, and sends it by email, saves it, or both.

## SYNTAX
### TypeDaily (Default)
```powershell
Register-EVXReport [-Name] <string> [-Type] <EventType[]> -Daily <datetime> [-MachineName <string[]>] [-Collector <string[]>] [-MailTo <string[]>] [-MailFrom <string>] [-SmtpServer <string>] [-SmtpPort <int>] [-NoTls] [-MailCredential <pscredential>] [-Mailozaurr <hashtable>] [-SaveTo <string>] [-Format <ScheduledReportFormat[]>] [-KeepDays <int>] [-ReportUrl <string>] [-Attach <ScheduledReportFormat[]>] [-Title <string>] [-Intro <string>] [-Logo <string>] [-RunAs <string>] [-NoTest] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### TypeWeekly
```powershell
Register-EVXReport [-Name] <string> [-Type] <EventType[]> -Weekly <DayOfWeek[]> [-MachineName <string[]>] [-Collector <string[]>] [-At <datetime>] [-MailTo <string[]>] [-MailFrom <string>] [-SmtpServer <string>] [-SmtpPort <int>] [-NoTls] [-MailCredential <pscredential>] [-Mailozaurr <hashtable>] [-SaveTo <string>] [-Format <ScheduledReportFormat[]>] [-KeepDays <int>] [-ReportUrl <string>] [-Attach <ScheduledReportFormat[]>] [-Title <string>] [-Intro <string>] [-Logo <string>] [-RunAs <string>] [-NoTest] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### PresetDaily
```powershell
Register-EVXReport [-Name] <string> -Preset <EventMonitoringPreset[]> -Daily <datetime> [-MachineName <string[]>] [-Collector <string[]>] [-MailTo <string[]>] [-MailFrom <string>] [-SmtpServer <string>] [-SmtpPort <int>] [-NoTls] [-MailCredential <pscredential>] [-Mailozaurr <hashtable>] [-SaveTo <string>] [-Format <ScheduledReportFormat[]>] [-KeepDays <int>] [-ReportUrl <string>] [-Attach <ScheduledReportFormat[]>] [-Title <string>] [-Intro <string>] [-Logo <string>] [-RunAs <string>] [-NoTest] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### PresetWeekly
```powershell
Register-EVXReport [-Name] <string> -Preset <EventMonitoringPreset[]> -Weekly <DayOfWeek[]> [-MachineName <string[]>] [-Collector <string[]>] [-At <datetime>] [-MailTo <string[]>] [-MailFrom <string>] [-SmtpServer <string>] [-SmtpPort <int>] [-NoTls] [-MailCredential <pscredential>] [-Mailozaurr <hashtable>] [-SaveTo <string>] [-Format <ScheduledReportFormat[]>] [-KeepDays <int>] [-ReportUrl <string>] [-Attach <ScheduledReportFormat[]>] [-Title <string>] [-Intro <string>] [-Logo <string>] [-RunAs <string>] [-NoTest] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Windows runs the report as a scheduled task on this computer. The command tests it right away with the events of the last 24 hours: a test email arrives within minutes, a test file is saved, or both, depending on the parameters. Only then does the report get its schedule. When the test fails, the command says what to change. Run it again with the same name to change a report; give all parameters again, because they replace the earlier ones. If the changed report fails its test, the earlier one goes on.

Every report has the events since the previous one, also when the computer was off in between. When a log was cleared or overwrote events before they could be read, the email says so. Computers that couldn't be read are named, and the next report catches up with them. The same goes for an address that the mail server refused only for now.

Without MachineName and Collector, the command reads all domain controllers of the domain when an event type comes from them, and looks them up again at each run. Otherwise it reads this computer.

The task runs as Local System or as a group managed service account, so it needs PowerShell as administrator and a module that is installed for the whole computer: Install-Module PSEventViewer -Scope AllUsers.

## EXAMPLES

### EXAMPLE 1
```powershell
Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges, ADUserLockouts -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SaveTo D:\Reports
```

Reads all domain controllers. The email has a summary, and the complete HTML report is saved in D:\Reports.

### EXAMPLE 2
```powershell
Register-EVXReport -Name 'Restarts' -Preset RestartHistory -MachineName SRV01, SRV02 -Weekly Monday -At 07:30 -MailTo ops@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SmtpPort 587 -MailCredential (Get-Credential) -Attach Excel
```

The password is stored encrypted for this computer, and is sent only over an encrypted connection.

### EXAMPLE 3
```powershell
Register-EVXReport -Name 'Failed logons' -Type ADUserLogonFailed -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -SmtpServer mail.contoso.com -SaveTo D:\Reports -KeepDays 90 -ReportUrl https://reports.contoso.com/events -RunAs 'CONTOSO\evx$'
```

A web server shows D:\Reports at that address. The email has a button that opens the report, and reports older than 90 days are deleted.

### EXAMPLE 4
```powershell
$graph = ConvertTo-GraphCredential -ClientId $clientId -DirectoryId $tenantId -ClientSecretSecureString $secret
Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -Mailozaurr @{ Graph = $true; Credential = $graph }
```

Mailozaurr has to be installed for the whole computer: Install-Module Mailozaurr -Scope AllUsers. The app registration needs the permission Mail.Send.

### EXAMPLE 5
```powershell
Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 -MailTo admins@contoso.com -MailFrom evx@contoso.com -Mailozaurr @{ Graph = $true; Credential = { ConvertTo-GraphCredential -ManagedIdentity } }
```

A command in braces runs each time the report is sent, as the account of the report.

### EXAMPLE 6
```powershell
Register-EVXReport -Name 'AD changes' -Type ActiveDirectoryChanges -Daily 06:00 -SaveTo D:\Reports -WhatIf
```

Checks the parameters, the rights and the module. Nothing is written or sent.

## PARAMETERS

### -At
Time of a weekly report. The default is 06:00.

```yaml
Type: DateTime
Parameter Sets: TypeWeekly, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Attach
File types to attach to the email: Html, Excel or both. Attachments over 10 MB are left out, and the email says so.

```yaml
Type: ScheduledReportFormat[]
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values: Html, Excel

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Collector
Windows Event Collectors to read from. The events come from their Forwarded Events log.

```yaml
Type: String[]
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Daily
Creates the report every day at this time, such as 06:00.

```yaml
Type: DateTime
Parameter Sets: TypeDaily, PresetDaily
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Format
File types to save: Html, Excel or both. The default is Html.

```yaml
Type: ScheduledReportFormat[]
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values: Html, Excel

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Intro
Text above the summary in the email.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -KeepDays
Deletes saved files of this report after this number of days. The default 0 keeps them all. Other files in the folder stay.

```yaml
Type: Int32
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Logo
PNG, JPG or GIF file shown at the top of the email, up to 1 MB. A copy is kept with the setup.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MachineName
Computers to read. Without it and Collector, all domain controllers are read when an event type comes from them, and otherwise this computer.

```yaml
Type: String[]
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MailCredential
User name and password for the mail server. The password is encrypted and never shown again.

```yaml
Type: PSCredential
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MailFrom
Address of the sender.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Mailozaurr
Sends the email with the module Mailozaurr instead of SmtpServer, for example through Microsoft 365, Gmail, SendGrid or a server that needs port 465. The table has the parameters of Send-EmailMessage that say how to send, such as @{ Graph = $true; Credential = $credential }. A command in braces runs for each report. The values are stored encrypted for this computer.

```yaml
Type: Hashtable
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MailTo
Addresses that get the email. It is also sent when there is nothing to report, so that a missing email means a problem.

```yaml
Type: String[]
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Name
Name of the report: up to 64 letters, digits, spaces and - _ . characters. The saved files start with it.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoTest
Schedules the report without testing it first.

```yaml
Type: SwitchParameter
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NoTls
Sends the email without encryption, for a mail server that doesn't offer it. Not possible with MailCredential.

```yaml
Type: SwitchParameter
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
Built-in selections of event types, some with a filter.

```yaml
Type: EventMonitoringPreset[]
Parameter Sets: PresetDaily, PresetWeekly
Aliases: None
Possible values: AuthenticationHealth, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AccountLockouts, RestartHistory, NtlmRetirement, TierZeroChanges, DirectoryHealth, CertificateAuthority, RemoteAccess, SqlServerHealth, HyperVHealth, ClusterHealth

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ReportUrl
Web address at which SaveTo can be opened. The email then has a button for the full report. Whoever can open the address sees the account names in the report; the rights on the web server decide who that is.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RunAs
Group managed service account that creates the report, such as CONTOSO\evx$. The default is Local System, which other computers see as the account of this computer.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SaveTo
Folder in which each report is saved as a new file. The files hold account names and events, so decide who can read the folder.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SmtpPort
Port of the mail server. The default is 25; many servers want 587 with a password. Port 465 isn't supported.

```yaml
Type: Int32
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SmtpServer
Mail server. Use the name in its certificate.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Title
Title in the report and in the subject of the email. The default is the name.

```yaml
Type: String
Parameter Sets: TypeDaily, TypeWeekly, PresetDaily, PresetWeekly
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
Built-in event types that the report shows.

```yaml
Type: EventType[]
Parameter Sets: TypeDaily, TypeWeekly
Aliases: None
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Weekly
Creates the report every week on these days.

```yaml
Type: DayOfWeek[]
Parameter Sets: TypeWeekly, PresetWeekly
Aliases: None
Possible values: Sunday, Monday, Tuesday, Wednesday, Thursday, Friday, Saturday

Required: True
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

- `EventViewerX.Reporting.Scheduling.ScheduledReportInfo`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Register-EVXReport.md)
- [Get-EVXReport](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXReport.md)
- [Invoke-EVXReport](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXReport.md)
- [Unregister-EVXReport](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Unregister-EVXReport.md)
- [Scheduled reports](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md)

# Servers and their roles

Event types and presets for the questions that come up on Windows servers: since when is something wrong, who changed it,
and why. Use them with `Get-EVXEvent`, `Watch-EVXEvent`, `Show-EVXEvent` and `evx`.

```powershell
# Who restarted the server, and why?
Get-EVXEvent -Preset RestartHistory -MachineName SRV01 -TimePeriod Last7Days

# What went wrong with replication and SYSVOL? As a report with causes and next steps.
Get-EVXEvent -Preset DirectoryHealth -MachineName DC01, DC02 -TimePeriod Last30Days |
    Show-EVXEvent -HtmlPath .\DirectoryHealth.html

# Which programs and accounts still use NTLM?
Get-EVXEvent -Type NtlmUsage -MachineName SRV01 -TimePeriod Last7Days |
    Group-Object ProcessName, AccountName, Peer -NoElement | Sort-Object Count -Descending
```

## Presets

| Preset | Answers | Read it on |
| --- | --- | --- |
| `RestartHistory` | Who or what restarted the computer, crashes, power loss and the updates installed before | Any computer |
| `NtlmRetirement` | Programs, accounts and computers that still use NTLM, and what a restriction would block or blocked | Domain controllers and servers |
| `TierZeroChanges` | Trusts, domain password policy, recovery passwords, SID history, user rights and members of privileged groups | Domain controllers |
| `DirectoryHealth` | Replication and SYSVOL that failed or stopped, since when, why and whether they work again, and a directory without a backup | Domain controllers |
| `CertificateAuthority` | Changed settings and templates, revoked certificates, and a revocation list that can't be published | Certification authorities |
| `RemoteAccess` | Remote Desktop connections, sessions and failed sign-ins, with their address | Remote Desktop hosts and servers |
| `SqlServerHealth` | Failed backups, damaged or full databases and failed sign-ins | SQL Server |
| `HyperVHealth` | Virtual machines that stopped, failed, moved or were deleted, and Hyper-V Replica | Hyper-V hosts |
| `ClusterHealth` | Lost nodes and quorum, failed resources, networks and storage, and roles that moved | Cluster nodes |

A preset for a role needs a computer with that role. When the role has its own log, the command says that the log is missing.
SQL Server, failover clusters and parts of other roles write to the Application and System logs, which every computer has. An
empty result there doesn't show that the role is installed, so check that you asked the right computer.

## Event types

| Subject | Event types |
| --- | --- |
| Restarts and Windows | `RestartRequested`, `WindowsUpdateInstalled`, `MemoryExhausted`, `TemporaryProfileUsed`, `GroupPolicyFailed`, `ScheduledTaskFailed` |
| Services | `ServiceInstalled`, `ServiceInstalledSecurity`, `ServiceStartTypeChanged`, `ServiceFailure` |
| Microsoft Defender | `DefenderProtectionChanged`, `DefenderRuleTriggered` |
| Remote Desktop | `RemoteDesktopConnection`, `RemoteDesktopSession`, `RemoteDesktopSignInFailed` |
| Active Directory changes | `TrustChanged`, `DomainPolicyChanged`, `DsrmPasswordChanged`, `SidHistoryChanged` |
| Active Directory health | `ADReplicationProblem`, `SysvolReplicationState`, `ADDatabaseNotBackedUp`, `LdapExpensiveSearch` |
| Weak connections | `NetlogonWeakConnection`, `LdapChannelBindingFailed`, `LdapChannelBindingSummary`, `SmbClientNotProtected`, `SamRequestBlocked` |
| NTLM | `NtlmUsage`, `NtlmDomainUsage`, `NtlmRestriction`, `NtlmCredentialValidation` |
| Kerberos | `AuthenticationPolicyFailure`, `KerberosCertificateMappingProblem` |
| Passwords that Windows manages | `LapsPasswordUpdated`, `LapsFailure`, `ManagedServiceAccountPasswordRead` |
| DNS server | `DnsZoneChanged`, `DnsRecordChanged`, `DnsDynamicUpdate`, `DnsServerSettingChanged` |
| Certification authority | `CertificateRequested`, `CertificateRevoked`, `CertificateAuthorityChanged`, `CertificateTemplateChanged`, `CertificateAuthorityProblem` |
| SQL Server | `SqlBackup`, `SqlRestore`, `SqlDatabaseProblem`, `SqlLoginFailed` |
| Hyper-V | `HyperVVirtualMachineStateChanged`, `HyperVVirtualMachineFailure`, `HyperVVirtualMachineLifecycle`, `HyperVOperationFailed`, `HyperVMigration`, `HyperVReplicationProblem` |
| Failover cluster | `ClusterNodeLost`, `ClusterResourceFailed`, `ClusterNetworkProblem`, `ClusterStorageProblem`, `ClusterRoleMoved` |

`Get-EVXEvent -Type SqlBackup -Describe` shows the logs, event IDs and fields of a type.

## Settings that some events need

Windows writes most of these events without any setting. `Get-EVXRequirement -Type LdapChannelBindingFailed` lists what a
type needs. The ones that are often missing:

- **Active Directory changes**: the audit policies "Audit Authentication Policy Change" and "Audit User Account Management".
- **Services in the Security log**: the audit policy "Audit Security System Extension".
- **NTLM sign-ins that a computer checked**: the audit policy "Audit Credential Validation".
- **Programs that use NTLM** (`NtlmUsage`, `NtlmDomainUsage`): Windows 11 24H2 or Windows Server 2025, or Windows Server 2019
  or 2022 with an update that adds these events. An older computer without them may still use NTLM.
- **NTLM that a restriction would block** (`NtlmRestriction`): the security options "Network security: Restrict NTLM", set to
  audit or to block.
- **LDAP channel binding**: the diagnostic value `16 LDAP Interface Events` at level 2, and channel binding that is audited or
  enforced.
- **Certification authority**: "Audit Certification Services" and the audit filter of the authority. Changed templates also
  need `certutil -setreg policy\EditFlags +EDITF_AUDITCERTTEMPLATELOAD` and a restart of the service.
- **Expensive LDAP searches**: the diagnostic value `15 Field Engineering` at level 5.
- **SMB clients without signing or encryption**: the audit settings of `Set-SmbServerConfiguration` on Windows Server 2025.
- **SQL Server sign-ins**: login auditing for failed logins, which is the default.

## Limits

- Restarts, services and SQL Server often share the System and Application logs with everything else. How far back you can
  look depends on the size of these logs.
- An NTLMv1 connection without an account (`ANONYMOUS LOGON`) is normal and has no password to protect. The detection rule
  leaves it out.
- AD FS and Entra Password Protection have no event types yet.

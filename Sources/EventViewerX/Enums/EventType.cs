namespace EventViewerX {
    /// <summary>
    /// Defines the built-in event types that can be queried.
    /// </summary>
    public enum EventType {
        /// <summary>
        /// Active Directory computer account created or modified
        /// </summary>
        ADComputerCreateChange,
      
        /// <summary>
        /// Active Directory computer account deleted
        /// </summary>
        ADComputerDeleted,
      
        /// <summary>
        /// Detailed changes for computer accounts
        /// </summary>
        ADComputerChangeDetailed,

        /// <summary>
        /// Modifications to group membership
        /// </summary>
        ADGroupMembershipChange,
      
        /// <summary>
        /// Group membership enumeration events
        /// </summary>
        ADGroupEnumeration,
      
        /// <summary>
        /// Active Directory group created, changed or deleted
        /// </summary>
        ADGroupChange,
      
        /// <summary>
        /// Group creation or deletion events
        /// </summary>
        ADGroupCreateDelete,
      
        /// <summary>
        /// Detailed changes for group objects
        /// </summary>
        ADGroupChangeDetailed,

        /// <summary>
        /// Changes to Group Policy Objects
        /// </summary>
        ADGroupPolicyChanges,
      
        /// <summary>
        /// Edits to Group Policy Objects
        /// </summary>
        ADGroupPolicyEdits,
      
        /// <summary>
        /// Links or unlinks of Group Policy Objects
        /// </summary>
        ADGroupPolicyLinks,

        /// <summary>
        /// Detailed audit information for group policy changes
        /// </summary>
        ADGroupPolicyChangesDetailed,

        /// <summary>
        /// Group Policy Object created
        /// </summary>
        GpoCreated,
      
        /// <summary>
        /// Group Policy Object deleted
        /// </summary>
        GpoDeleted,
      
        /// <summary>
        /// Group Policy Object modified
        /// </summary>
        GpoModified,

        /// <summary>
        /// Summary of LDAP binding activity
        /// </summary>
        ADLdapBindingSummary,
      
        /// <summary>
        /// Detailed LDAP binding information
        /// </summary>
        ADLdapBindingDetails,
      
        /// <summary>
        /// Active Directory user account created or changed
        /// </summary>
        ADUserCreateChange,
      
        /// <summary>
        /// User account enabled, disabled, unlocked or deleted
        /// </summary>
        ADUserStatus,
      
        /// <summary>
        /// Detailed changes for user accounts
        /// </summary>
        ADUserChangeDetailed,
      
        /// <summary>
        /// User account lockout events
        /// </summary>
        ADUserLockouts,
      
        /// <summary>
        /// Successful user logon
        /// </summary>
        ADUserLogon,
      
        /// <summary>
        /// NTLMv1 logon tracking
        /// </summary>
        ADUserLogonNTLMv1,
      
        /// <summary>
        /// Failed user logon attempts
        /// </summary>
        ADUserLogonFailed,
      
        /// <summary>
        /// User account unlocked
        /// </summary>
        ADUserUnlocked,
      
        /// <summary>
        /// Special privileges assigned to new logon
        /// </summary>
        ADUserPrivilegeUse,
      
        /// <summary>
        /// User rights assigned or removed
        /// </summary>
        ADUserRightsAssignment,
      
        /// <summary>
        /// Kerberos TGT requests
        /// </summary>
        KerberosTGTRequest,

        /// <summary>
        /// Kerberos service ticket requests and renewals
        /// </summary>
        KerberosServiceTicket,
      
        /// <summary>
        /// Kerberos ticket request failures
        /// </summary>
        KerberosTicketFailure,
      
        /// <summary>
        /// Kerberos policy changed
        /// </summary>
        KerberosPolicyChange,

        /// <summary>
        /// Organizational unit created, deleted or moved
        /// </summary>
        ADOrganizationalUnitChangeDetailed,
      
        /// <summary>
        /// Detailed changes for other directory objects
        /// </summary>
        ADOtherChangeDetailed,

        /// <summary>
        /// SMB1 access audit information
        /// </summary>
        ADSMBServerAuditV1,

        /// <summary>
        /// Security log cleared
        /// </summary>
        LogsClearedSecurity,
      
        /// <summary>
        /// Application or system log cleared
        /// </summary>
        LogsClearedOther,
      
        /// <summary>
        /// Security log is full
        /// </summary>
        LogsFullSecurity,

        /// <summary>
        /// NPS granted or denied network access
        /// </summary>
        NetworkAccessAuthenticationPolicy,

        /// <summary>
        /// Certificate issued by Certificate Authority
        /// </summary>
        CertificateIssued,

        /// <summary>
        /// System audit policy was changed
        /// </summary>
        AuditPolicyChange,

        /// <summary>
        /// Windows Firewall rule modified
        /// </summary>
        FirewallRuleChange,

        /// <summary>
        /// DHCP lease creation event
        /// </summary>
        DhcpLeaseCreated,

        /// <summary>
        /// BitLocker protection key changed or backed up
        /// </summary>
        BitLockerKeyChange,

        /// <summary>
        /// BitLocker protection was suspended
        /// </summary>
        BitLockerSuspended,

        /// <summary>
        /// External device recognized by the system
        /// </summary>
        DeviceRecognized,

        /// <summary>
        /// Device was disabled
        /// </summary>
        DeviceDisabled,

        /// <summary>
        /// Object deleted
        /// </summary>
        ObjectDeletion,

        /// <summary>
        /// Scheduled task deleted
        /// </summary>
        ScheduledTaskDeleted,
        /// <summary>
        /// Scheduled task created
        /// </summary>
        ScheduledTaskCreated,

        /// <summary>
        /// Unexpected system shutdown
        /// </summary>
        OSCrash,

        /// <summary>
        /// Bugcheck event describing a system crash
        /// </summary>
        OSBugCheck,

        /// <summary>
        /// Operating system startup (System log)
        /// </summary>
        OSStartup,

        /// <summary>
        /// Operating system shutdown
        /// </summary>
        OSShutdown,

        /// <summary>
        /// Operating system rebooted without clean shutdown
        /// </summary>
        OSUncleanShutdown,

        /// <summary>
        /// Operating system startup (Security log)
        /// </summary>
        OSStartupSecurity,

        /// <summary>
        /// Administrator recovered system from CrashOnAuditFail
        /// </summary>
        OSCrashOnAuditFailRecovery,
      
        /// <summary>
        /// System time changed
        /// </summary>
        OSTimeChange,
      
        /// <summary>
        /// Windows Update installation failure
        /// </summary>
        WindowsUpdateFailure,
      
        /// <summary>
        /// Group Policy client-side processing events from Application log
        /// </summary>
        ClientGroupPoliciesApplication,
      
        /// <summary>
        /// Group Policy client-side processing events from System log
        /// </summary>
        ClientGroupPoliciesSystem,
      
        /// <summary>
        /// Hyper-V virtual machine was shut down
        /// </summary>
        HyperVVirtualMachineShutdown,
      
        /// <summary>
        /// Hyper-V virtual machine started
        /// </summary>
        HyperVVirtualMachineStarted,

        /// <summary>
        /// IIS site failed to register binding (W3SVC event 1007)
        /// </summary>
        IISSiteBindingFailure,
      
        /// <summary>
        /// Hyper-V checkpoint created
        /// </summary>
        HyperVCheckpointCreated,
      
        /// <summary>
        /// IIS website stopped
        /// </summary>
        IISSiteStopped,
      
        /// <summary>
        /// Exchange mailbox database mounted successfully
        /// </summary>
        ExchangeDatabaseMounted,
      
        /// <summary>
        /// DFS Replication partner error
        /// </summary>
        DfsReplicationError,

        /// <summary>
        /// SQL Server database created
        /// </summary>
        SqlDatabaseCreated,

        /// <summary>
        /// Synchronization finished successfully
        /// </summary>
        SyncCompleted,
      
        /// <summary>
        /// Azure AD Connect staging mode enabled
        /// </summary>
        AADConnectStagingEnabled,

        /// <summary>
        /// Azure AD Connect staging mode disabled
        /// </summary>
        AADConnectStagingDisabled,
      
        /// <summary>
        /// Azure AD Connect password synchronization failed
        /// </summary>
        AADConnectPasswordSyncFailed,
      
        /// <summary>
        /// Azure AD Connect run profile completed
        /// </summary>
        AADConnectRunProfile,

        /// <summary>
        /// Azure AD Connect cycle stage (Directory Synchronization 904)
        /// </summary>
        AADSyncCycleStage,

        /// <summary>
        /// Azure AD Connect provision credentials ping (Directory Synchronization 653/654)
        /// </summary>
        AADSyncProvisionCredentialsPing,

        /// <summary>
        /// Password hash sync status heartbeat (Directory Synchronization 663)
        /// </summary>
        AADSyncPasswordHashSyncStatus,

        /// <summary>
        /// Azure AD Connect import/sync status (Directory Synchronization 105/132/133/134)
        /// </summary>
        AADSyncImportStatus,

        /// <summary>
        /// ADSync connector filter status (ADSync 6952)
        /// </summary>
        AADSyncFilterStatus,

        /// <summary>
        /// Network monitor driver loaded (events 6, 7035, 7045)
        /// </summary>
        NetworkMonitorDriverLoaded,

        /// <summary>
        /// Network adapter entered promiscuous mode (events 10400, 10401)
        /// </summary>
        NetworkPromiscuousMode,

        /// <summary>Composite view of Active Directory authentication activity.</summary>
        ActiveDirectoryAuthentication,

        /// <summary>Composite view of Active Directory account and object lifecycle activity.</summary>
        ActiveDirectoryAccountLifecycle,

        /// <summary>Composite view of Active Directory changes, including accounts, objects, and Group Policy.</summary>
        ActiveDirectoryChanges,

        /// <summary>Composite view of Group Policy changes and client processing.</summary>
        GroupPolicyActivity,

        /// <summary>Composite view of Kerberos ticket and policy activity.</summary>
        KerberosActivity,

        /// <summary>Composite view of operating-system startup, shutdown, crash, and time changes.</summary>
        OperatingSystemLifecycle,

        /// <summary>Composite view of Windows security-control changes and sensitive activity.</summary>
        WindowsSecurityChanges,

        /// <summary>Composite view of Microsoft Entra Connect and directory synchronization health.</summary>
        EntraConnectHealth,

        /// <summary>Composite view of network access, firewall, monitoring, and SMB security activity.</summary>
        NetworkSecurity,

        /// <summary>Composite view of infrastructure service health across Windows workloads.</summary>
        InfrastructureHealth,

        /// <summary>A scheduled task was enabled (4700).</summary>
        ScheduledTaskEnabled,
        /// <summary>A scheduled task was disabled (4701).</summary>
        ScheduledTaskDisabled,
        /// <summary>A scheduled task was updated (4702).</summary>
        ScheduledTaskUpdated,
        /// <summary>A Windows Firewall rule was added (4946).</summary>
        FirewallRuleAdded,
        /// <summary>A Windows Firewall rule was deleted (4948).</summary>
        FirewallRuleDeleted,
        /// <summary>Microsoft Defender detected a threat (1116).</summary>
        DefenderThreatDetected,
        /// <summary>Microsoft Defender took action on a threat (1117).</summary>
        DefenderThreatAction,
        /// <summary>Microsoft Defender configuration changed (5007).</summary>
        DefenderConfigurationChanged,
        /// <summary>Composite scheduled-task lifecycle view.</summary>
        ScheduledTaskActivity,
        /// <summary>Composite Windows Firewall rule lifecycle view.</summary>
        FirewallRuleActivity,
        /// <summary>Composite Microsoft Defender security view.</summary>
        DefenderSecurity,
        /// <summary>Composite NTLMv1, weak Kerberos encryption, and unsigned LDAP bind view.</summary>
        AuthenticationHealth,
        /// <summary>Group Policy object, link, inheritance, and WMI-filter directory audit events.</summary>
        GroupPolicyDirectoryAudit,
        /// <summary>KDCsvc RC4 audit, explicit-configuration, and enforcement events.</summary>
        KerberosKdcRc4Audit,
        /// <summary>Application Error reported a faulting application (1000).</summary>
        ApplicationCrash,
        /// <summary>Application Hang reported an unresponsive application (1002).</summary>
        ApplicationHang,
        /// <summary>Service Control Manager reported a start failure, timeout, termination error or unexpected termination.</summary>
        ServiceFailure,
        /// <summary>Disk reported a bad block (7), paging I/O error (51) or retried I/O (153).</summary>
        DiskError,
        /// <summary>NTFS reported file-system corruption (55) or a volume requiring action (98).</summary>
        FileSystemError,
        /// <summary>The NVMe storage driver issued a controller/device reset (129).</summary>
        StorageReset,
        /// <summary>WHEA reported corrected PCI Express, processor or memory errors, or a fatal processor error.</summary>
        HardwareError,
        /// <summary>Windows recovered a display driver that stopped responding (4101).</summary>
        DisplayDriverReset,
        /// <summary>Windows measured boot duration and its main path (100).</summary>
        BootPerformance,
        /// <summary>Windows measured shutdown duration (200).</summary>
        ShutdownPerformance,
        /// <summary>Windows attributed startup degradation to a component or startup phase (101–110).</summary>
        StartupDegradation,
        /// <summary>Windows attributed shutdown delay to a service (203).</summary>
        ShutdownDegradation,
        /// <summary>A process was created (4688).</summary>
        ProcessCreation,
        /// <summary>A person or program asked Windows to restart or shut down. (1074)</summary>
        RestartRequested,
        /// <summary>A service or driver was installed. (7045)</summary>
        ServiceInstalled,
        /// <summary>A service was installed, as recorded by Windows auditing. (4697)</summary>
        ServiceInstalledSecurity,
        /// <summary>The way a service starts was changed. (7040)</summary>
        ServiceStartTypeChanged,
        /// <summary>A person signed in to, left or came back to a session on this computer. (21, 23, 24, 25, 39, 40)</summary>
        RemoteDesktopSession,
        /// <summary>A remote desktop client reached the sign-in step. This doesn't prove that the sign-in worked; RemoteDesktopSession does. (1149)</summary>
        RemoteDesktopConnection,
        /// <summary>A remote desktop client gave a wrong user name or password. (140)</summary>
        RemoteDesktopSignInFailed,
        /// <summary>A scheduled task didn't start, or one of its actions failed. (101, 103, 202, 203)</summary>
        ScheduledTaskFailed,
        /// <summary>Windows couldn't apply Group Policy. (1006, 1030, 1053, 1054, 1055, 1058, 1129)</summary>
        GroupPolicyFailed,
        /// <summary>A part of Microsoft Defender was switched off, or tamper protection handled a change. (5001, 5010, 5012, 5013)</summary>
        DefenderProtectionChanged,
        /// <summary>An attack surface reduction rule, controlled folder access or network protection blocked something, or would have. (1121, 1122, 1123, 1124, 1125, 1126, 1127, 1128)</summary>
        DefenderRuleTriggered,
        /// <summary>Windows ran low on virtual memory and named the programs that used most of it. (2004)</summary>
        MemoryExhausted,
        /// <summary>A person was signed in with a temporary profile, so changes are lost at sign-out. (1511, 1515, 1518)</summary>
        TemporaryProfileUsed,
        /// <summary>Windows installed an update. (19)</summary>
        WindowsUpdateInstalled,
        /// <summary>A trust, or a name that a forest trust routes, was added, changed or removed. (4706, 4707, 4716, 4865, 4866, 4867)</summary>
        TrustChanged,
        /// <summary>The password, lockout or another policy of the domain was changed. (4739)</summary>
        DomainPolicyChanged,
        /// <summary>Somebody tried to set the recovery (DSRM) password of a domain controller. (4794)</summary>
        DsrmPasswordChanged,
        /// <summary>SID history was added to an account, or the attempt failed. It gives the account the rights of another one. (4765, 4766)</summary>
        SidHistoryChanged,
        /// <summary>Somebody read the password of a group managed service account, or was refused. (2946, 2947)</summary>
        ManagedServiceAccountPasswordRead,
        /// <summary>Active Directory replication failed, was late or was stopped to protect the directory. (1311, 1388, 1864, 1925, 1988, 2042, 2087, 2088, 2095)</summary>
        ADReplicationProblem,
        /// <summary>A directory partition wasn't backed up for too long. (2089)</summary>
        ADDatabaseNotBackedUp,
        /// <summary>An LDAPS client failed channel binding, or would fail once it is required. (3039, 3074, 3075)</summary>
        LdapChannelBindingFailed,
        /// <summary>How many LDAPS sign-ins had no channel binding in the last 24 hours. (3040)</summary>
        LdapChannelBindingSummary,
        /// <summary>A client ran an LDAP search that cost the domain controller a lot of work. (1644)</summary>
        LdapExpensiveSearch,
        /// <summary>Windows blocked a risky request to its account database, or would have. (16965, 16968, 16990, 16991, 16998)</summary>
        SamRequestBlocked,
        /// <summary>A computer or trust used, or was refused, a weak Netlogon connection. (5827, 5828, 5829, 5830, 5831, 5838, 5839, 5840, 5841)</summary>
        NetlogonWeakConnection,
        /// <summary>DFS Replication stopped, recovered, waits for a partner or finished. SYSVOL uses it on domain controllers. (2104, 2106, 2212, 2213, 2214, 4004, 4012, 4602, 4604, 4612, 4614, 5002, 5004, 5008, 5014)</summary>
        SysvolReplicationState,
        /// <summary>A client connected to a share without support for SMB signing or encryption. (3021, 3022, 3027)</summary>
        SmbClientNotProtected,
        /// <summary>A sign-in was refused by an authentication policy or because the account is a protected user. (4820, 4821, 4822, 4823, 4824)</summary>
        AuthenticationPolicyFailure,
        /// <summary>A certificate was used to sign in but doesn't prove safely which account it belongs to. (39, 40, 41)</summary>
        KerberosCertificateMappingProblem,
        /// <summary>Permissions, auditing or settings of a certification authority were changed, or its records deleted. (4882, 4885, 4890, 4891, 4892, 4896)</summary>
        CertificateAuthorityChanged,
        /// <summary>A certificate was revoked. (4870)</summary>
        CertificateRevoked,
        /// <summary>A certificate was requested, or the request was denied. CertificateIssued has the issued ones. (4886, 4888)</summary>
        CertificateRequested,
        /// <summary>A certificate template or its permissions changed. The event doesn't name the account; the directory change does. (4899, 4900)</summary>
        CertificateTemplateChanged,
        /// <summary>A certification authority couldn't start or publish its revocation list. (58, 65, 66, 74, 75, 100, 130)</summary>
        CertificateAuthorityProblem,
        /// <summary>Windows LAPS changed a managed password. (10018, 10020, 10029, 10039, 10044)</summary>
        LapsPasswordUpdated,
        /// <summary>Windows LAPS couldn't change or save a password, or blocked somebody else from changing it. (10005, 10006, 10011, 10012, 10013, 10017, 10019, 10025, 10026, 10027, 10028, 10031, 10032, 10034, 10035, 10036, 10037, 10038, 10040, 10043, 10056, 10057, 10059, 10065, 10066, 10067, 10072)</summary>
        LapsFailure,
        /// <summary>A domain controller checked an NTLM sign-in for a server or another domain. (4030, 4031, 4032, 4033)</summary>
        NtlmDomainUsage,
        /// <summary>NTLM was blocked by policy, or would be. (4001, 4002, 4003, 4004, 4005, 4006, 4024, 4025, 8001, 8002, 8003, 8004, 8005, 8006)</summary>
        NtlmRestriction,
        /// <summary>A computer checked a user name and password with NTLM. (4776)</summary>
        NtlmCredentialValidation,
        /// <summary>A DNS zone or delegation was created, changed or deleted. (512, 513, 514, 573)</summary>
        DnsZoneChanged,
        /// <summary>A person or the DNS server created or deleted a DNS record. (515, 516, 517, 518, 521)</summary>
        DnsRecordChanged,
        /// <summary>A computer created or deleted a DNS record itself. There can be thousands of these. (519, 520)</summary>
        DnsDynamicUpdate,
        /// <summary>Forwarders, root hints or another setting of the DNS server were changed. (537, 540, 541)</summary>
        DnsServerSettingChanged,
        /// <summary>A virtual machine was saved, restored, reset, paused, resumed or hibernated. (18510, 18512, 18514, 18515, 18516, 18518, 18526, 18592, 18594, 18596, 18608)</summary>
        HyperVVirtualMachineStateChanged,
        /// <summary>A virtual machine crashed, couldn't start or was paused because of an error. (3122, 3450, 12030, 18524, 18539, 18560, 18590, 18602, 18604, 18606, 18610, 18617)</summary>
        HyperVVirtualMachineFailure,
        /// <summary>A virtual machine was created or deleted. (13002, 13003)</summary>
        HyperVVirtualMachineLifecycle,
        /// <summary>Hyper-V couldn't start a virtual machine, create a checkpoint or merge a disk, or a virtual machine ran out of disk space. (15130, 16050, 16060, 18012, 19100)</summary>
        HyperVOperationFailed,
        /// <summary>A virtual machine was moved to another host, or the move failed. (20415, 20416, 20417, 20418, 21008, 21014, 21024, 21026)</summary>
        HyperVMigration,
        /// <summary>Hyper-V Replica couldn't copy the changes of a virtual machine, or stopped trying. (32022, 32026, 32086, 32088, 32315, 32544, 32552, 33676, 33680)</summary>
        HyperVReplicationProblem,
        /// <summary>A resource or role of a failover cluster failed or didn't answer. (1069, 1146, 1205, 1230, 1254)</summary>
        ClusterResourceFailed,
        /// <summary>A node left a failover cluster or couldn't join it, or the cluster lost its quorum. (1135, 1177, 1561, 1564, 1573, 1653, 1672, 1673)</summary>
        ClusterNodeLost,
        /// <summary>A network of a failover cluster is down or split, or a node lost its connection to it. (1126, 1127, 1129, 1130)</summary>
        ClusterNetworkProblem,
        /// <summary>A disk or shared volume of a failover cluster is unavailable, paused or reached through another node. (1792, 5120, 5121, 5142)</summary>
        ClusterStorageProblem,
        /// <summary>A clustered role moved to another node. (1641)</summary>
        ClusterRoleMoved,
        /// <summary>SQL Server finished a backup, or it failed. (18264, 18265, 18270, 3041, 18204, 18210)</summary>
        SqlBackup,
        /// <summary>A SQL Server database or log was restored. (18267, 18268)</summary>
        SqlRestore,
        /// <summary>A SQL Server database is damaged, full, offline or slow to grow, or a check of it finished. (823, 824, 825, 832, 1101, 1105, 3414, 5144, 5145, 8957, 9001, 9002)</summary>
        SqlDatabaseProblem,
        /// <summary>Somebody couldn't sign in to SQL Server. (17806, 18452, 18456, 18470, 18486, 18487, 18488)</summary>
        SqlLoginFailed,
        /// <summary>A computer used NTLM to sign in to another one, or accepted such a sign-in. Says which program did it and whether the session was signed. (4020, 4021, 4022, 4023)</summary>
        NtlmUsage,
    }
}

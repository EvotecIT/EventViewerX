namespace EventViewerX {
    /// <summary>Defines the built-in event types that can be queried.</summary>
    public enum EventType {
        /// <summary>A computer account was created or changed.</summary>
        ADComputerCreateChange,
      
        /// <summary>A computer account was deleted.</summary>
        ADComputerDeleted,
      
        /// <summary>Which attribute of a computer account was changed, with the old and new value.</summary>
        ADComputerChangeDetailed,

        /// <summary>A member was added to or removed from a group, or from the accounts that an application group excludes.</summary>
        ADGroupMembershipChange,
      
        /// <summary>A program listed the members of a local group, or the local groups of a user.</summary>
        ADGroupEnumeration,
      
        /// <summary>The settings or the type of a group were changed.</summary>
        ADGroupChange,
      
        /// <summary>A group was created or deleted.</summary>
        ADGroupCreateDelete,
      
        /// <summary>Which attribute of a group was changed, with the old and new value.</summary>
        ADGroupChangeDetailed,

        /// <summary>A Group Policy object was created, changed or deleted.</summary>
        ADGroupPolicyChanges,
      
        /// <summary>The settings of a Group Policy object were edited.</summary>
        ADGroupPolicyEdits,
      
        /// <summary>The Group Policy links of a domain, site or organizational unit were changed. One event has all links before the change, and another all links after it.</summary>
        ADGroupPolicyLinks,

        /// <summary>Which attribute of a Group Policy object was changed, with the old and new value.</summary>
        ADGroupPolicyChangesDetailed,

        /// <summary>A Group Policy object was created.</summary>
        GpoCreated,
      
        /// <summary>A Group Policy object was deleted.</summary>
        GpoDeleted,
      
        /// <summary>A Group Policy object was changed.</summary>
        GpoModified,

        /// <summary>How many LDAP sign-ins had no signing or encryption in the last 24 hours.</summary>
        ADLdapBindingSummary,
      
        /// <summary>Which client and account signed in to LDAP without signing or encryption.</summary>
        ADLdapBindingDetails,
      
        /// <summary>A user account was created or changed.</summary>
        ADUserCreateChange,
      
        /// <summary>A user account was enabled, disabled or deleted, or somebody tried to change or reset its password.</summary>
        ADUserStatus,
      
        /// <summary>Which attribute of a user account was changed, with the old and new value.</summary>
        ADUserChangeDetailed,
      
        /// <summary>An account was locked out after too many wrong passwords, and which computer caused it.</summary>
        ADUserLockouts,
      
        /// <summary>An account signed in.</summary>
        ADUserLogon,
      
        /// <summary>An account signed in with the old NTLMv1 protocol.</summary>
        ADUserLogonNTLMv1,
      
        /// <summary>An account failed to sign in, with the reason and the address.</summary>
        ADUserLogonFailed,
      
        /// <summary>A user account was unlocked.</summary>
        ADUserUnlocked,
      
        /// <summary>An account with administrative rights signed in.</summary>
        ADUserPrivilegeUse,
      
        /// <summary>A user right, such as signing in as a service, was given or taken away.</summary>
        ADUserRightsAssignment,
      
        /// <summary>An account asked to sign in with Kerberos, with the result.</summary>
        KerberosTGTRequest,

        /// <summary>An account asked for access to a service with Kerberos, or renewed it.</summary>
        KerberosServiceTicket,
      
        /// <summary>A Kerberos sign-in or a request for a service ticket failed, for example because of a wrong password.</summary>
        KerberosTicketFailure,
      
        /// <summary>The Kerberos policy of the domain was changed.</summary>
        KerberosPolicyChange,

        /// <summary>An organizational unit was created, changed, moved or deleted.</summary>
        ADOrganizationalUnitChangeDetailed,
      
        /// <summary>Another directory object, such as a contact or container, was created, changed, moved or deleted.</summary>
        ADOtherChangeDetailed,

        /// <summary>A client connected with the old SMB1 protocol.</summary>
        ADSMBServerAuditV1,

        /// <summary>The Security log was cleared.</summary>
        LogsClearedSecurity,
      
        /// <summary>A log other than Security was cleared.</summary>
        LogsClearedOther,
      
        /// <summary>The Security log is full.</summary>
        LogsFullSecurity,

        /// <summary>A Network Policy Server (NPS) granted or denied access to a user.</summary>
        NetworkAccessAuthenticationPolicy,

        /// <summary>A certification authority issued a certificate.</summary>
        CertificateIssued,

        /// <summary>The audit policy of a computer was changed.</summary>
        AuditPolicyChange,

        /// <summary>A Windows Firewall rule was changed.</summary>
        FirewallRuleChange,

        /// <summary>
        /// DHCP lease creation event
        /// </summary>
        DhcpLeaseCreated,

        /// <summary>A BitLocker key was created, removed or backed up.</summary>
        BitLockerKeyChange,

        /// <summary>BitLocker protection of a volume was suspended.</summary>
        BitLockerSuspended,

        /// <summary>A new external device, such as a USB drive, was connected.</summary>
        DeviceRecognized,

        /// <summary>A device was disabled.</summary>
        DeviceDisabled,

        /// <summary>An audited object, such as a file or registry key, was deleted.</summary>
        ObjectDeletion,

        /// <summary>A scheduled task was deleted.</summary>
        ScheduledTaskDeleted,
        /// <summary>A scheduled task was created.</summary>
        ScheduledTaskCreated,

        /// <summary>Windows found at startup that the previous shutdown was unexpected.</summary>
        OSCrash,

        /// <summary>Windows restarted after a blue screen.</summary>
        OSBugCheck,

        /// <summary>Windows started, from the System log.</summary>
        OSStartup,

        /// <summary>Windows shut down.</summary>
        OSShutdown,

        /// <summary>The computer restarted without shutting down first, for example after a power loss. Very old versions of Windows also report a failed sleep this way.</summary>
        OSUncleanShutdown,

        /// <summary>Windows started, from the Security log.</summary>
        OSStartupSecurity,

        /// <summary>An administrator recovered a computer that had stopped because it couldn't write to the Security log.</summary>
        OSCrashOnAuditFailRecovery,
      
        /// <summary>The system time was changed.</summary>
        OSTimeChange,
      
        /// <summary>Windows couldn't install an update.</summary>
        WindowsUpdateFailure,
      
        /// <summary>A computer couldn't apply a Group Policy preference.</summary>
        ClientGroupPoliciesApplication,
      
        /// <summary>A computer couldn't apply a Group Policy extension.</summary>
        ClientGroupPoliciesSystem,
      
        /// <summary>A virtual machine was shut down.</summary>
        HyperVVirtualMachineShutdown,
      
        /// <summary>A virtual machine was started.</summary>
        HyperVVirtualMachineStarted,

        /// <summary>IIS couldn't register the address of a website, often because another program uses it.</summary>
        IISSiteBindingFailure,
      
        /// <summary>
        /// Hyper-V checkpoint created
        /// </summary>
        HyperVCheckpointCreated,
      
        /// <summary>The web service of IIS stopped because of an error.</summary>
        IISSiteStopped,
      
        /// <summary>An Exchange mailbox database was mounted.</summary>
        ExchangeDatabaseMounted,
      
        /// <summary>DFS Replication couldn't reach a partner.</summary>
        DfsReplicationError,

        /// <summary>
        /// SQL Server database created
        /// </summary>
        SqlDatabaseCreated,

        /// <summary>A synchronization of Entra Connect finished.</summary>
        SyncCompleted,
      
        /// <summary>Staging mode of Entra Connect was turned on, so it stops exporting changes.</summary>
        AADConnectStagingEnabled,

        /// <summary>Staging mode of Entra Connect was turned off, so it exports changes.</summary>
        AADConnectStagingDisabled,
      
        /// <summary>Entra Connect couldn't synchronize passwords.</summary>
        AADConnectPasswordSyncFailed,
      
        /// <summary>
        /// Azure AD Connect run profile completed
        /// </summary>
        AADConnectRunProfile,

        /// <summary>A synchronization of Entra Connect reached its next stage.</summary>
        AADSyncCycleStage,

        /// <summary>Entra Connect checked its connection for password synchronization.</summary>
        AADSyncProvisionCredentialsPing,

        /// <summary>Password hash synchronization of Entra Connect reported that it runs.</summary>
        AADSyncPasswordHashSyncStatus,

        /// <summary>Progress of an import or synchronization of Entra Connect.</summary>
        AADSyncImportStatus,

        /// <summary>Whether a connector of Entra Connect filters objects.</summary>
        AADSyncFilterStatus,

        /// <summary>The service of a packet capture driver was installed, or was asked to start or stop. This doesn't prove that the driver ran (7035, 7045).</summary>
        NetworkMonitorDriverLoaded,

        /// <summary>
        /// Network adapter entered promiscuous mode (events 10400, 10401)
        /// </summary>
        NetworkPromiscuousMode,

        /// <summary>Successful and failed sign-ins with NTLM and Kerberos.</summary>
        ActiveDirectoryAuthentication,

        /// <summary>Accounts and groups that were created, changed, locked out, unlocked or deleted.</summary>
        ActiveDirectoryAccountLifecycle,

        /// <summary>Everything that changed in the directory: accounts, groups, other objects and Group Policy.</summary>
        ActiveDirectoryChanges,

        /// <summary>Changes to Group Policy, and computers that couldn't apply it.</summary>
        GroupPolicyActivity,

        /// <summary>Kerberos sign-ins, service tickets, failures and policy changes.</summary>
        KerberosActivity,

        /// <summary>When Windows started, shut down, crashed or changed its time.</summary>
        OperatingSystemLifecycle,

        /// <summary>Changes that affect the security of a computer: audit policy, firewall, Defender, BitLocker, devices, tasks and cleared logs.</summary>
        WindowsSecurityChanges,

        /// <summary>How the synchronization of Entra Connect runs, with failures and staging mode.</summary>
        EntraConnectHealth,

        /// <summary>Network access, firewall rules, SMB1 clients and packet capture drivers.</summary>
        NetworkSecurity,

        /// <summary>Health of servers: Windows, updates, replication, Hyper-V, IIS, Exchange and Entra Connect.</summary>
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
        /// <summary>Microsoft Defender detected a threat (1006, 1116).</summary>
        DefenderThreatDetected,
        /// <summary>Microsoft Defender took action on a threat (1007, 1117).</summary>
        DefenderThreatAction,
        /// <summary>A setting of Microsoft Defender was changed (5007).</summary>
        DefenderConfigurationChanged,
        /// <summary>Scheduled tasks that were created, changed, enabled, disabled or deleted.</summary>
        ScheduledTaskActivity,
        /// <summary>Windows Firewall rules that were added, changed or deleted.</summary>
        FirewallRuleActivity,
        /// <summary>Threats that Microsoft Defender found, what it did, and changes to its protection.</summary>
        DefenderSecurity,
        /// <summary>Sign-ins with NTLMv1, Kerberos tickets with their encryption, and LDAP without signing. The preset with this name leaves out Kerberos tickets with strong encryption.</summary>
        AuthenticationHealth,
        /// <summary>A Group Policy object, its links, inheritance or WMI filter was changed in the directory.</summary>
        GroupPolicyDirectoryAudit,
        /// <summary>An account or service still depends on the weak RC4 encryption, or was refused because of it.</summary>
        KerberosKdcRc4Audit,
        /// <summary>A program crashed (1000).</summary>
        ApplicationCrash,
        /// <summary>A program stopped responding and was closed (1002).</summary>
        ApplicationHang,
        /// <summary>A service didn't start, stopped unexpectedly or took too long.</summary>
        ServiceFailure,
        /// <summary>A disk reported a bad block or had to repeat a request (153).</summary>
        DiskError,
        /// <summary>The file system of a volume is damaged or needs a check (98).</summary>
        FileSystemError,
        /// <summary>The NVMe storage driver had to reset a drive (129).</summary>
        StorageReset,
        /// <summary>The processor, memory or a PCI Express device reported an error.</summary>
        HardwareError,
        /// <summary>The display driver stopped responding and Windows restarted it (4101).</summary>
        DisplayDriverReset,
        /// <summary>How long Windows took to start (100).</summary>
        BootPerformance,
        /// <summary>How long Windows took to shut down (200).</summary>
        ShutdownPerformance,
        /// <summary>A program, driver, service or device made Windows start more slowly.</summary>
        StartupDegradation,
        /// <summary>A service made Windows shut down more slowly (203).</summary>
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
        /// <summary>A scheduled task didn't start, one of its actions failed, or its program ended with a code other than 0, which some programs also use for success. (101, 103, 126, 127, 130, 131, 133, 151, 201, 202, 203)</summary>
        ScheduledTaskFailed,
        /// <summary>Windows couldn't apply Group Policy. (1006, 1030, 1053, 1054, 1055, 1058, 1079, 1080, 1088, 1096, 1097, 1101, 1110, 1125, 1127, 1129)</summary>
        GroupPolicyFailed,
        /// <summary>A part of Microsoft Defender was switched off, or tamper protection handled a change. (5001, 5010, 5012, 5013)</summary>
        DefenderProtectionChanged,
        /// <summary>An attack surface reduction rule, controlled folder access or network protection blocked something, or would have. (1121, 1122, 1123, 1124, 1125, 1126, 1127, 1128)</summary>
        DefenderRuleTriggered,
        /// <summary>Windows ran low on virtual memory and named the programs that used most of it. (2004)</summary>
        MemoryExhausted,
        /// <summary>A person was signed in with a temporary profile, so changes are lost at sign-out, or Windows set a profile aside that it couldn't load. (1511, 1515, 1518)</summary>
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
        /// <summary>Windows LAPS changed a managed password. (10018, 10020, 10029, 10039, 10044, 10045)</summary>
        LapsPasswordUpdated,
        /// <summary>Windows LAPS couldn't change or save a password, or blocked somebody else from changing it. (10005, 10006, 10011, 10012, 10013, 10017, 10019, 10025, 10026, 10027, 10028, 10031, 10032, 10033, 10034, 10035, 10036, 10037, 10038, 10040, 10043, 10048, 10056, 10057, 10059, 10060, 10061, 10062, 10063, 10064, 10065, 10066, 10067, 10072)</summary>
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
        /// <summary>SQL Server finished a backup, or it failed. (18264, 18265, 18266, 18270, 18276, 3041, 18204, 18210)</summary>
        SqlBackup,
        /// <summary>A SQL Server database, file or log was restored. (18267, 18268, 18269, 18271, 18277)</summary>
        SqlRestore,
        /// <summary>A SQL Server database is damaged, full, offline or slow to grow, or a check of it finished. (823, 824, 825, 832, 1101, 1105, 3414, 5144, 5145, 8957, 9001, 9002)</summary>
        SqlDatabaseProblem,
        /// <summary>Somebody couldn't sign in to SQL Server. (17806, 18452, 18456, 18470, 18486, 18487, 18488)</summary>
        SqlLoginFailed,
        /// <summary>A computer used NTLM to sign in to another one, or accepted such a sign-in. Says which program did it and whether the session was signed. (4020, 4021, 4022, 4023)</summary>
        NtlmUsage,
    }
}

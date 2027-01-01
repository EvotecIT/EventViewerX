namespace EventViewerX;

/// <summary>Single source of built-in event requirements for readiness and generated guidance.</summary>
public static class EventRequirementCatalog {
    private const string NtlmLoggingGuidance = "https://support.microsoft.com/help/5064479";
    private const string AuditBase = "https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/auditing/";
    // Security events 1102/1104/1105 and 4616 are emitted independently of a configurable
    // advanced-audit subcategory, so their channel requirement is intentionally sufficient.
    private static readonly IReadOnlyDictionary<EventType, EventPrerequisite[]> Specific =
        new Dictionary<EventType, EventPrerequisite[]> {
            [EventType.ADUserLogon] = new[] { Audit("logon-success", "Audit Logon", EventAuditOutcome.Success, "Target member server, workstation, or domain controller", "audit-logon") },
            [EventType.ADUserLogonNTLMv1] = new[] { Audit("logon-success", "Audit Logon", EventAuditOutcome.Success, "Target member server, workstation, or domain controller", "audit-logon") },
            [EventType.ADUserLogonFailed] = new[] { Audit("logon-failure", "Audit Logon", EventAuditOutcome.Failure, "Target member server, workstation, or domain controller", "audit-logon") },
            [EventType.ADUserLockouts] = new[] { Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success, "Domain controllers", "audit-user-account-management") },
            [EventType.ADUserUnlocked] = new[] { Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success, "Domain controllers", "audit-user-account-management") },
            [EventType.ADUserCreateChange] = new[] { Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success, "Domain controllers", "audit-user-account-management") },
            [EventType.ADUserStatus] = new[] { Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success | EventAuditOutcome.Failure, "Domain controllers", "audit-user-account-management") },
            [EventType.ADUserPrivilegeUse] = new[] { Audit("special-logon", "Audit Special Logon", EventAuditOutcome.Success, "Target computer", "audit-special-logon") },
            [EventType.ADUserRightsAssignment] = new[] { Audit("authorization-policy-change", "Audit Authorization Policy Change", EventAuditOutcome.Success, "Target computer", "audit-authorization-policy-change") },
            [EventType.ADGroupMembershipChange] = GroupManagement(),
            [EventType.ADGroupChange] = GroupManagement(),
            [EventType.ADGroupCreateDelete] = GroupManagement(),
            [EventType.ADGroupEnumeration] = new[] {
                Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success, "Target computer", "audit-user-account-management"),
                Audit("security-group-management", "Audit Security Group Management", EventAuditOutcome.Success, "Target computer", "audit-security-group-management")
            },
            [EventType.ADComputerCreateChange] = new[] { Audit("computer-account-management", "Audit Computer Account Management", EventAuditOutcome.Success, "Domain controllers", "audit-computer-account-management") },
            [EventType.ADComputerDeleted] = new[] { Audit("computer-account-management", "Audit Computer Account Management", EventAuditOutcome.Success, "Domain controllers", "audit-computer-account-management") },
            [EventType.KerberosTGTRequest] = new[] {
                Audit("kerberos-authentication", "Audit Kerberos Authentication Service", EventAuditOutcome.Success | EventAuditOutcome.Failure, "Domain controllers", "audit-kerberos-authentication-service")
            },
            [EventType.KerberosServiceTicket] = new[] {
                Audit("kerberos-service-ticket", "Audit Kerberos Service Ticket Operations", EventAuditOutcome.Success | EventAuditOutcome.Failure, "Domain controllers", "audit-kerberos-service-ticket-operations", EventRequirementVolume.VeryHigh)
            },
            [EventType.KerberosTicketFailure] = new[] {
                Audit("kerberos-authentication-failure", "Audit Kerberos Authentication Service", EventAuditOutcome.Failure, "Domain controllers", "audit-kerberos-authentication-service"),
                Audit("kerberos-service-ticket", "Audit Kerberos Service Ticket Operations", EventAuditOutcome.Failure, "Domain controllers", "audit-kerberos-service-ticket-operations")
            },
            [EventType.KerberosPolicyChange] = new[] {
                Audit("authentication-policy-change", "Audit Authentication Policy Change", EventAuditOutcome.Success, "Domain controllers", "audit-authentication-policy-change")
            },
            [EventType.KerberosKdcRc4Audit] = new[] {
                DomainControllerRole(),
                Configuration(
                    "kdcsvc-rc4-event-schema",
                    "KDCsvc RC4 event schema",
                    "The domain controller must include the Kerberos update that registers Kdcsvc System events 201 through 209. Event emission also depends on the effective rollout phase and a matching request or configuration; absence of an event is not proof that every client and service is compatible.",
                    "Domain controllers",
                    "https://support.microsoft.com/en-us/topic/how-to-manage-kerberos-kdc-usage-of-rc4-for-service-account-ticket-issuance-changes-related-to-cve-2026-20833-1ebcda33-720a-4da8-93c1-b0496e1910dc")
            },
            [EventType.AuditPolicyChange] = new[] { Audit("audit-policy-change", "Audit Audit Policy Change", EventAuditOutcome.Success, "Target computer", "audit-audit-policy-change") },
            [EventType.FirewallRuleChange] = new[] { Audit("mpssvc-rule-change", "Audit MPSSVC Rule-Level Policy Change", EventAuditOutcome.Success, "Target computer", "audit-mpssvc-rule-level-policy-change") },
            [EventType.FirewallRuleAdded] = new[] { Audit("mpssvc-rule-change", "Audit MPSSVC Rule-Level Policy Change", EventAuditOutcome.Success, "Target computer", "audit-mpssvc-rule-level-policy-change") },
            [EventType.FirewallRuleDeleted] = new[] { Audit("mpssvc-rule-change", "Audit MPSSVC Rule-Level Policy Change", EventAuditOutcome.Success, "Target computer", "audit-mpssvc-rule-level-policy-change") },
            [EventType.ScheduledTaskCreated] = new[] { Audit("other-object-access", "Audit Other Object Access Events", EventAuditOutcome.Success, "Target computer", "audit-other-object-access-events") },
            [EventType.ScheduledTaskDeleted] = new[] { Audit("other-object-access", "Audit Other Object Access Events", EventAuditOutcome.Success, "Target computer", "audit-other-object-access-events") },
            [EventType.ScheduledTaskEnabled] = new[] { Audit("other-object-access", "Audit Other Object Access Events", EventAuditOutcome.Success, "Target computer", "audit-other-object-access-events") },
            [EventType.ScheduledTaskDisabled] = new[] { Audit("other-object-access", "Audit Other Object Access Events", EventAuditOutcome.Success, "Target computer", "audit-other-object-access-events") },
            [EventType.ScheduledTaskUpdated] = new[] { Audit("other-object-access", "Audit Other Object Access Events", EventAuditOutcome.Success, "Target computer", "audit-other-object-access-events") },
            [EventType.ADSMBServerAuditV1] = Smb1Auditing(),
            [EventType.NetworkAccessAuthenticationPolicy] = NetworkPolicyServerAuditing(),
            [EventType.CertificateIssued] = CertificateIssuance(),
            [EventType.DeviceRecognized] = new[] { Audit("pnp-activity", "Audit PNP Activity", EventAuditOutcome.Success, "Target computer", "audit-pnp-activity") },
            [EventType.DeviceDisabled] = new[] { Audit("pnp-activity", "Audit PNP Activity", EventAuditOutcome.Success, "Target computer", "audit-pnp-activity") },
            [EventType.ObjectDeletion] = ObjectDeletionAuditing(),
            [EventType.OSStartupSecurity] = new[] { Audit("security-state-change", "Audit Security State Change", EventAuditOutcome.Success, "Target computer", "audit-security-state-change") },
            [EventType.OSCrashOnAuditFailRecovery] = new[] { Audit("security-state-change", "Audit Security State Change", EventAuditOutcome.Success, "Target computer", "audit-security-state-change") },
            [EventType.ProcessCreation] = new[] {
                Audit("process-creation", "Audit Process Creation", EventAuditOutcome.Success, "Target computer", "audit-process-creation", EventRequirementVolume.Medium),
                Configuration(
                    "process-creation-command-line",
                    "Include command line in process creation events",
                    "Event 4688 leaves the command line empty unless the policy 'Administrative Templates\\System\\Audit Process Creation\\Include command line in process creation events' is enabled. Command lines can contain passwords, so review who can read the Security log first.",
                    "Target computer",
                    "https://learn.microsoft.com/en-us/windows-server/identity/ad-ds/manage/component-updates/command-line-process-auditing")
            },
            [EventType.ADGroupPolicyChanges] = DirectoryChanges(),
            [EventType.ADGroupPolicyEdits] = DirectoryChanges(),
            [EventType.ADGroupPolicyLinks] = DirectoryChanges(),
            [EventType.ADGroupPolicyChangesDetailed] = DirectoryChanges(),
            [EventType.GpoCreated] = DirectoryChanges(),
            [EventType.GpoDeleted] = DirectoryChanges(),
            [EventType.GpoModified] = DirectoryChanges(),
            [EventType.ADUserChangeDetailed] = DirectoryChanges(),
            [EventType.ADGroupChangeDetailed] = DirectoryChanges(),
            [EventType.ADComputerChangeDetailed] = DirectoryChanges(),
            [EventType.ADOrganizationalUnitChangeDetailed] = DirectoryChanges(),
            [EventType.ADOtherChangeDetailed] = DirectoryChanges(),
            [EventType.GroupPolicyDirectoryAudit] = DirectoryChanges(),
            [EventType.ADLdapBindingDetails] = new[] {
                Configuration(
                    "ntds-ldap-interface-events-2",
                    "NTDS LDAP Interface Events diagnostic level 2",
                    "Event 2889 requires the domain controller registry value '16 LDAP Interface Events' at level 2. Readiness reports this setting but does not change it.",
                    "Domain controllers",
                    "https://learn.microsoft.com/en-us/troubleshoot/windows-server/active-directory/enable-ldap-signing-in-windows-server")
            },
            [EventType.ADLdapBindingSummary] = new[] { DomainControllerRole() },
            [EventType.ADReplicationProblem] = new[] { DomainControllerRole() },
            [EventType.ADDatabaseNotBackedUp] = new[] { DomainControllerRole() },
            [EventType.LdapChannelBindingSummary] = new[] { DomainControllerRole() },
            [EventType.ManagedServiceAccountPasswordRead] = new[] { DomainControllerRole() },
            [EventType.SamRequestBlocked] = new[] {
                Configuration(
                    "sam-remote-calls",
                    "Restriction of remote calls to the account database",
                    "Events 16965 and 16968 come from any computer that restricts or audits remote calls to its account database. Events 16990, 16991 and 16998 come only from domain controllers and need no setting.",
                    "Target computer",
                    "https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/security-policy-settings/network-access-restrict-clients-allowed-to-make-remote-sam-calls")
            },
            [EventType.NetlogonWeakConnection] = new[] { DomainControllerRole() },
            [EventType.KerberosCertificateMappingProblem] = new[] { DomainControllerRole() },
            [EventType.LdapChannelBindingFailed] = new[] {
                DomainControllerRole(),
                Configuration(
                    "ldap-channel-binding",
                    "LDAP channel binding",
                    "Events 3074 and 3075 need the audit setting for channel binding, and 3039 needs channel binding to be enforced. The LDAP Interface Events diagnostic level must be 2.",
                    "Domain controllers",
                    "https://learn.microsoft.com/en-us/troubleshoot/windows-server/active-directory/enable-ldap-signing-in-windows-server")
            },
            [EventType.LdapExpensiveSearch] = new[] {
                DomainControllerRole(),
                Configuration(
                    "ntds-field-engineering-5",
                    "NTDS Field Engineering diagnostic level 5",
                    "Event 1644 requires the domain controller registry value '15 Field Engineering' at level 5. Its thresholds decide which searches count as expensive.",
                    "Domain controllers",
                    "https://learn.microsoft.com/en-us/troubleshoot/windows-server/active-directory/event1644reader-analyze-ldap-query-performance")
            },
            [EventType.TrustChanged] = new[] { Audit("authentication-policy-change", "Audit Authentication Policy Change", EventAuditOutcome.Success, "Domain controllers", "audit-authentication-policy-change") },
            [EventType.DomainPolicyChanged] = new[] { Audit("authentication-policy-change", "Audit Authentication Policy Change", EventAuditOutcome.Success, "Domain controllers", "audit-authentication-policy-change") },
            [EventType.DsrmPasswordChanged] = new[] { Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success | EventAuditOutcome.Failure, "Domain controllers", "audit-user-account-management") },
            [EventType.SidHistoryChanged] = new[] { Audit("user-account-management", "Audit User Account Management", EventAuditOutcome.Success | EventAuditOutcome.Failure, "Domain controllers", "audit-user-account-management") },
            [EventType.NtlmUsage] = new[] {
                Configuration(
                    "ntlm-enhanced-logging",
                    "Enhanced NTLM logging",
                    "Events 4020 through 4023 need Windows 11 24H2 or Windows Server 2025, or Windows Server 2019 or 2022 with an update that adds them. They are on unless the policy 'NTLM Enhanced Logging' under Administrative Templates\\System\\NTLM turns them off. No event on an older computer doesn't mean that nothing used NTLM.",
                    "Target computer",
                    NtlmLoggingGuidance)
            },
            [EventType.NtlmDomainUsage] = new[] {
                DomainControllerRole(),
                Configuration(
                    "ntlm-enhanced-domain-logging",
                    "Enhanced domain-wide NTLM logging",
                    "Events 4030 through 4033 need Windows Server 2025, or Windows Server 2019 or 2022 with an update that adds them. The policy 'Log Enhanced Domain-wide NTLM Logs' under Administrative Templates\\System\\Netlogon controls them.",
                    "Domain controllers",
                    NtlmLoggingGuidance)
            },
            [EventType.NtlmRestriction] = new[] {
                Configuration(
                    "ntlm-restriction-policy",
                    "Policies that audit or restrict NTLM",
                    "Events 4001 through 4006 and 8001 through 8006 come only from computers where a security option named 'Network security: Restrict NTLM' audits or blocks. Sign-ins to the whole domain need the option on the domain controllers. Events 4024 and 4025 come from Windows 11 24H2 and Windows Server 2025.",
                    "Target computer",
                    "https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-10/security/threat-protection/security-policy-settings/network-security-restrict-ntlm-audit-incoming-ntlm-traffic")
            },
            [EventType.NtlmCredentialValidation] = new[] { Audit("credential-validation", "Audit Credential Validation", EventAuditOutcome.Success | EventAuditOutcome.Failure, "Target computer", "audit-credential-validation", EventRequirementVolume.VeryHigh) },
            [EventType.AuthenticationPolicyFailure] = new[] {
                Audit("credential-validation", "Audit Credential Validation", EventAuditOutcome.Failure, "Domain controllers", "audit-credential-validation"),
                Audit("kerberos-authentication", "Audit Kerberos Authentication Service", EventAuditOutcome.Failure, "Domain controllers", "audit-kerberos-authentication-service"),
                Audit("kerberos-service-ticket", "Audit Kerberos Service Ticket Operations", EventAuditOutcome.Failure, "Domain controllers", "audit-kerberos-service-ticket-operations")
            },
            [EventType.ServiceInstalledSecurity] = new[] { Audit("security-system-extension", "Audit Security System Extension", EventAuditOutcome.Success, "Target computer", "audit-security-system-extension") },
            [EventType.CertificateRequested] = CertificateIssuance(),
            [EventType.CertificateRevoked] = CertificateAuthorityAuditing(),
            [EventType.CertificateAuthorityChanged] = CertificateAuthorityAuditing(),
            [EventType.CertificateTemplateChanged] = CertificateAuthorityAuditing().Concat(new[] {
                Configuration(
                    "certification-authority-template-auditing",
                    "Certificate template auditing",
                    "The policy module of the Certification Authority must have the flag EDITF_AUDITCERTTEMPLATELOAD: certutil -setreg policy\\EditFlags +EDITF_AUDITCERTTEMPLATELOAD, then restart the service.",
                    "Certification Authority servers",
                    "https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2012-r2-and-2012/dn786422(v=ws.11)")
            }).ToArray(),
            [EventType.CertificateAuthorityProblem] = new[] { CertificateAuthorityRole() },
            [EventType.SmbClientNotProtected] = new[] {
                Configuration(
                    "smb-client-protection-auditing",
                    "SMB signing and encryption auditing",
                    "Set-SmbServerConfiguration must turn on AuditClientDoesNotSupportSigning or AuditClientDoesNotSupportEncryption. Windows Server 2025 and Windows 11 24H2 have these settings.",
                    "SMB server",
                    "https://learn.microsoft.com/en-us/windows-server/storage/file-server/smb-signing-overview")
            }
        };

    /// <summary>Returns requirements for all built-in event types.</summary>
    public static IReadOnlyList<EventTypeRequirement> GetRequirements() =>
        EventEnum.GetValues<EventType>().Select(GetRequirement).ToArray();

    /// <summary>Returns requirements for one leaf or composite event type.</summary>
    public static EventTypeRequirement GetRequirement(EventType type) {
        EventTypeDefinition definition = EventTypeCatalog.GetDefinition(type);
        EventType[] leaves = EventTypeCatalog.Expand(new[] { type }).ToArray();
        var prerequisites = new List<EventPrerequisite>();
        foreach (EventSourceDefinition source in definition.Sources) {
            prerequisites.Add(Channel(source.LogName));
        }
        foreach (EventType leaf in leaves) {
            string? unavailable = EventTypeCatalog.GetUnavailableSourceReason(leaf);
            if (unavailable != null) {
                prerequisites.Add(new EventPrerequisite("unavailable-source:" + leaf,
                    EventRequirementKind.Configuration, "Unavailable event source", unavailable, "Built-in rule"));
            }
            if (Specific.TryGetValue(leaf, out EventPrerequisite[]? specific)) {
                prerequisites.AddRange(specific);
            }
        }
        if (prerequisites.Any(static prerequisite =>
                string.Equals(prerequisite.AppliesTo, "Domain controllers", StringComparison.OrdinalIgnoreCase))) {
            prerequisites.Add(DomainControllerRole());
        }
        EventPrerequisite[] distinct = prerequisites
            .GroupBy(static requirement => requirement.Key, StringComparer.OrdinalIgnoreCase)
            .Select(MergePrerequisites)
            .OrderBy(static requirement => requirement.Kind)
            .ThenBy(static requirement => requirement.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        return new EventTypeRequirement(type, definition.Sources, distinct, leaves);
    }

    internal static EventPrerequisite MergePrerequisites(IEnumerable<EventPrerequisite> requirements) {
        EventPrerequisite[] items = requirements.ToArray();
        EventPrerequisite first = items[0];
        EventAuditOutcome outcomes = items.Aggregate(
            EventAuditOutcome.None,
            static (current, requirement) => current | requirement.AuditOutcomes);
        EventRequirementVolume volume = items.Max(static requirement => requirement.Volume);
        if (outcomes == first.AuditOutcomes && volume == first.Volume) {
            return first;
        }
        return new EventPrerequisite(
            first.Key,
            first.Kind,
            first.Name,
            first.Description,
            first.AppliesTo,
            outcomes,
            volume,
            first.DocumentationUri,
            first.AuditSubcategoryGuid);
    }

    private static EventPrerequisite Channel(string logName) => new(
        "channel:" + logName.ToUpperInvariant(),
        EventRequirementKind.EventChannel,
        logName,
        "The channel must exist, be enabled when applicable, and be readable by the collection identity.",
        "Event source computer");

    private static EventPrerequisite DomainControllerRole() => new(
        "target-role:domain-controller",
        EventRequirementKind.TargetRole,
        "Domain controller",
        "Only domain controllers write these events, so other computers have none.",
        "Event source computer");

    private static EventPrerequisite CertificateAuthorityRole() => new(
        "target-role:certification-authority",
        EventRequirementKind.TargetRole,
        "Certification authority",
        "Only a certification authority of Active Directory Certificate Services writes these events.",
        "Event source computer");

    private static EventPrerequisite NetworkPolicyServerRole() => new(
        "target-role:network-policy-server",
        EventRequirementKind.TargetRole,
        "Network Policy Server source role",
        "Network access grant and denial events are emitted by a Windows Network Policy Server.",
        "Event source computer");

    private static EventPrerequisite Audit(
        string key,
        string name,
        EventAuditOutcome outcomes,
        string appliesTo,
        string documentationLeaf,
        EventRequirementVolume volume = EventRequirementVolume.Unknown) => new(
            "audit:" + key,
            EventRequirementKind.AuditPolicy,
            name,
            "The effective advanced audit policy must produce the selected event outcomes.",
            appliesTo,
            outcomes,
            volume,
            AuditBase + documentationLeaf,
            ResolveAuditSubcategoryGuid(key));

    private static EventPrerequisite Configuration(
        string key,
        string name,
        string description,
        string appliesTo,
        string documentationUri) => new(
            "configuration:" + key,
            EventRequirementKind.Configuration,
            name,
            description,
            appliesTo,
            documentationUri: documentationUri);

    private static EventPrerequisite[] DirectoryChanges() => new[] {
        Audit("directory-service-changes", "Audit Directory Service Changes", EventAuditOutcome.Success, "Domain controllers", "audit-directory-service-changes"),
        Configuration(
            "directory-object-sacl",
            "Directory object auditing SACL",
            "The affected directory objects must have an auditing SACL that emits the requested change events.",
            "Selected Active Directory objects",
            AuditBase + "audit-directory-service-changes")
    };

    private static EventPrerequisite[] GroupManagement() => new[] {
        Audit("security-group-management", "Audit Security Group Management", EventAuditOutcome.Success, "Target computer", "audit-security-group-management"),
        Audit("distribution-group-management", "Audit Distribution Group Management", EventAuditOutcome.Success, "Target computer", "audit-distribution-group-management"),
        Audit("application-group-management", "Audit Application Group Management", EventAuditOutcome.Success, "Target computer", "audit-application-group-management")
    };

    private static EventPrerequisite[] Smb1Auditing() => new[] {
        Configuration(
            "smb1-access-auditing",
            "SMB1 access auditing",
            "SMB server configuration must enable AuditSmb1Access for event 3000 to be emitted.",
            "SMB server",
            "https://learn.microsoft.com/en-us/windows-server/storage/file-server/troubleshoot/detect-enable-and-disable-smbv1-v2-v3")
    };

    private static EventPrerequisite[] NetworkPolicyServerAuditing() => new[] {
        NetworkPolicyServerRole(),
        Audit(
            "network-policy-server",
            "Audit Network Policy Server",
            EventAuditOutcome.Success | EventAuditOutcome.Failure,
            "Network Policy Servers",
            "audit-network-policy-server")
    };

    private static EventPrerequisite[] ObjectDeletionAuditing() => new[] {
        Configuration(
            "object-deletion-audit-subcategory",
            "Object deletion audit subcategory",
            "The Object Access subcategory matching the selected file, registry, kernel, SAM, directory, or other object category must be enabled for the requested outcomes.",
            "Target computer and selected object category",
            "https://learn.microsoft.com/en-us/windows-server/identity/ad-ds/plan/security-best-practices/advanced-audit-policy-configuration"),
        Configuration(
            "object-deletion-sacl",
            "Object deletion auditing SACL",
            "The selected object must have an auditing SACL that covers deletion by the identities being monitored.",
            "Selected object",
            "https://learn.microsoft.com/en-us/windows-server/identity/ad-ds/plan/security-best-practices/advanced-audit-policy-configuration")
    };

    private static EventPrerequisite[] CertificateIssuance() => new[] {
        CertificateAuthorityRole(),
        Audit(
            "certification-services",
            "Audit Certification Services",
            EventAuditOutcome.Success,
            "Certification Authority servers",
            "audit-certification-services",
            EventRequirementVolume.Medium),
        Configuration(
            "certification-authority-audit-filter-requests",
            "Certification Authority request audit filter",
            "The Certification Authority audit filter must include 'Issue and manage certificate requests' (bit 4) for events 4886 and 4887.",
            "Certification Authority servers",
            "https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2012-r2-and-2012/dn786422(v=ws.11)")
    };

    private static EventPrerequisite[] CertificateAuthorityAuditing() => new[] {
        CertificateAuthorityRole(),
        Audit("certification-services", "Audit Certification Services", EventAuditOutcome.Success, "Certification Authority servers", "audit-certification-services", EventRequirementVolume.Medium),
        Configuration(
            "certification-authority-audit-filter",
            "Certification Authority audit filter",
            "The audit filter of the Certification Authority decides which groups of events it writes: database, revocation, security and configuration changes. A filter of 127 includes all of them.",
            "Certification Authority servers",
            "https://learn.microsoft.com/en-us/previous-versions/windows/it-pro/windows-server-2012-r2-and-2012/dn786422(v=ws.11)")
    };

    private static Guid ResolveAuditSubcategoryGuid(string key) => key switch {
        "logon-success" or "logon-failure" => new Guid("0CCE9215-69AE-11D9-BED3-505054503030"),
        "security-state-change" => new Guid("0CCE9210-69AE-11D9-BED3-505054503030"),
        "security-system-extension" => new Guid("0CCE9211-69AE-11D9-BED3-505054503030"),
        "credential-validation" => new Guid("0CCE923F-69AE-11D9-BED3-505054503030"),
        "special-logon" => new Guid("0CCE921B-69AE-11D9-BED3-505054503030"),
        "certification-services" => new Guid("0CCE9221-69AE-11D9-BED3-505054503030"),
        "other-object-access" => new Guid("0CCE9227-69AE-11D9-BED3-505054503030"),
        "sensitive-privilege-use" => new Guid("0CCE9228-69AE-11D9-BED3-505054503030"),
        "non-sensitive-privilege-use" => new Guid("0CCE9229-69AE-11D9-BED3-505054503030"),
        "dpapi-activity" => new Guid("0CCE922D-69AE-11D9-BED3-505054503030"),
        "audit-policy-change" => new Guid("0CCE922F-69AE-11D9-BED3-505054503030"),
        "authentication-policy-change" => new Guid("0CCE9230-69AE-11D9-BED3-505054503030"),
        "authorization-policy-change" => new Guid("0CCE9231-69AE-11D9-BED3-505054503030"),
        "mpssvc-rule-change" => new Guid("0CCE9232-69AE-11D9-BED3-505054503030"),
        "user-account-management" => new Guid("0CCE9235-69AE-11D9-BED3-505054503030"),
        "computer-account-management" => new Guid("0CCE9236-69AE-11D9-BED3-505054503030"),
        "security-group-management" => new Guid("0CCE9237-69AE-11D9-BED3-505054503030"),
        "distribution-group-management" => new Guid("0CCE9238-69AE-11D9-BED3-505054503030"),
        "application-group-management" => new Guid("0CCE9239-69AE-11D9-BED3-505054503030"),
        "directory-service-changes" => new Guid("0CCE923C-69AE-11D9-BED3-505054503030"),
        "kerberos-service-ticket" => new Guid("0CCE9240-69AE-11D9-BED3-505054503030"),
        "kerberos-authentication" or "kerberos-authentication-failure" => new Guid("0CCE9242-69AE-11D9-BED3-505054503030"),
        "network-policy-server" => new Guid("0CCE9243-69AE-11D9-BED3-505054503030"),
        "process-creation" => new Guid("0CCE922B-69AE-11D9-BED3-505054503030"),
        "pnp-activity" => new Guid("0CCE9248-69AE-11D9-BED3-505054503030"),
        _ => throw new InvalidOperationException($"No audit subcategory GUID is registered for '{key}'.")
    };
}

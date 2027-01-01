namespace EventViewerX;

/// <summary>Built-in monitoring selections that combine event types with exact semantic filters.</summary>
public enum EventMonitoringPreset {
    /// <summary>NTLMv1 logons, RC4/DES Kerberos tickets or session keys, and unsigned or cleartext LDAP binds.</summary>
    AuthenticationHealth,
    /// <summary>Scheduled-task lifecycle events 4698 through 4702.</summary>
    ScheduledTaskActivity,
    /// <summary>Windows Firewall rule lifecycle events 4946 through 4948.</summary>
    FirewallRuleActivity,
    /// <summary>Microsoft Defender events 1006, 1007, 1116, 1117, and 5007, and protection that was turned off.</summary>
    DefenderSecurity,
    /// <summary>Account lockouts and unlocks with the failed sign-ins (4625) and failed Kerberos sign-ins (4768, 4771) around them.</summary>
    AccountLockouts,
    /// <summary>Who restarted a computer and why, when it started and stopped, crashes, and the updates installed before.</summary>
    RestartHistory,
    /// <summary>Which programs, accounts and computers still use NTLM.</summary>
    NtlmRetirement,
    /// <summary>Trusts, domain policy, recovery passwords, SID history, user rights and memberships of privileged groups.</summary>
    TierZeroChanges,
    /// <summary>Replication, SYSVOL and backup problems of a domain controller, and the restarts and crashes that explain them.</summary>
    DirectoryHealth,
    /// <summary>Changes and problems of a certification authority, its templates and its revocation list.</summary>
    CertificateAuthority,
    /// <summary>Remote Desktop connections, sessions and failed sign-ins with the address they came from.</summary>
    RemoteAccess,
    /// <summary>Failed backups, damaged or full databases and failed sign-ins of SQL Server.</summary>
    SqlServerHealth,
    /// <summary>Virtual machines that stopped, failed, moved or were deleted, and replication problems of a Hyper-V host.</summary>
    HyperVHealth,
    /// <summary>Lost nodes, failed resources, networks and storage of a failover cluster, and roles that moved.</summary>
    ClusterHealth
}

/// <summary>Resolved event types and optional exact predicate for a built-in monitoring preset.</summary>
public sealed class EventMonitoringPresetDefinition {
    internal EventMonitoringPresetDefinition(
        EventMonitoringPreset preset,
        IReadOnlyList<EventType> types,
        EventPredicate? predicate) {
        Preset = preset;
        Types = types;
        Predicate = predicate;
    }
    /// <summary>Preset identity.</summary>
    public EventMonitoringPreset Preset { get; }
    /// <summary>Canonical event types queried by the preset.</summary>
    public IReadOnlyList<EventType> Types { get; }
    /// <summary>Exact semantic filter, or null when the selected leaf types are already sufficient.</summary>
    public EventPredicate? Predicate { get; }
}

/// <summary>Resolves built-in security monitoring presets.</summary>
public static class EventMonitoringPresetCatalog {
    /// <summary>Returns a detached preset definition.</summary>
    public static EventMonitoringPresetDefinition Get(EventMonitoringPreset preset) => preset switch {
        EventMonitoringPreset.AuthenticationHealth => new EventMonitoringPresetDefinition(
            preset,
            new[] { EventType.AuthenticationHealth },
            EventPredicate.AnyOf(
                TypeIs(nameof(EventType.ADUserLogonNTLMv1)),
                EventPredicate.AllOf(
                    EventPredicate.Compare(
                        "TypeName",
                        EventPredicateOperator.In,
                        nameof(EventType.KerberosTGTRequest),
                        nameof(EventType.KerberosServiceTicket)),
                    EventPredicate.AnyOf(
                        EventPredicate.Compare("WeakEncryptionAlgorithm", EventPredicateOperator.Equal, true),
                        EventPredicate.Compare("WeakSessionKeyEncryptionAlgorithm", EventPredicateOperator.Equal, true))),
                TypeIs(nameof(EventType.KerberosKdcRc4Audit)),
                TypeIs(nameof(EventType.ADLdapBindingDetails)),
                EventPredicate.AllOf(
                    TypeIs(nameof(EventType.ADLdapBindingSummary)),
                    EventPredicate.AnyOf(
                        EventPredicate.Compare("SimpleBindsWithoutTls", EventPredicateOperator.GreaterThan, 0),
                        EventPredicate.Compare("NegotiateBindsWithoutSigning", EventPredicateOperator.GreaterThan, 0))))),
        EventMonitoringPreset.ScheduledTaskActivity => Simple(preset, EventType.ScheduledTaskActivity),
        EventMonitoringPreset.FirewallRuleActivity => Simple(preset, EventType.FirewallRuleActivity),
        EventMonitoringPreset.DefenderSecurity => Simple(preset, EventType.DefenderSecurity),
        EventMonitoringPreset.AccountLockouts => new EventMonitoringPresetDefinition(
            preset,
            new[] { EventType.ADUserLockouts, EventType.ADUserUnlocked, EventType.ADUserLogonFailed, EventType.KerberosTicketFailure },
            Rules.Kerberos.KerberosTicketFailure.IsNotServiceTicket()),
        EventMonitoringPreset.RestartHistory => Combined(preset, EventType.RestartRequested, EventType.OSStartup, EventType.OSShutdown,
            EventType.OSUncleanShutdown, EventType.OSCrash, EventType.OSBugCheck, EventType.WindowsUpdateInstalled),
        EventMonitoringPreset.NtlmRetirement => Combined(preset, EventType.NtlmUsage, EventType.NtlmDomainUsage, EventType.NtlmRestriction),
        EventMonitoringPreset.TierZeroChanges => new EventMonitoringPresetDefinition(
            preset,
            new[] {
                EventType.TrustChanged, EventType.DomainPolicyChanged, EventType.DsrmPasswordChanged, EventType.SidHistoryChanged,
                EventType.ADUserRightsAssignment, EventType.ADGroupMembershipChange
            },
            EventPredicate.AnyOf(
                EventPredicate.Not(TypeIs(nameof(EventType.ADGroupMembershipChange))),
                EventPrivilegedGroups.CreatePredicate("GroupSid", "GroupName"))),
        EventMonitoringPreset.DirectoryHealth => Combined(preset, EventType.ADReplicationProblem, EventType.SysvolReplicationState, EventType.ADDatabaseNotBackedUp,
            EventType.RestartRequested, EventType.OSStartup, EventType.OSShutdown, EventType.OSUncleanShutdown, EventType.OSCrash, EventType.OSBugCheck),
        EventMonitoringPreset.CertificateAuthority => Combined(preset, EventType.CertificateAuthorityChanged, EventType.CertificateTemplateChanged,
            EventType.CertificateRevoked, EventType.CertificateAuthorityProblem),
        EventMonitoringPreset.RemoteAccess => Combined(preset, EventType.RemoteDesktopSession, EventType.RemoteDesktopConnection, EventType.RemoteDesktopSignInFailed),
        EventMonitoringPreset.SqlServerHealth => new EventMonitoringPresetDefinition(
            preset,
            new[] { EventType.SqlBackup, EventType.SqlDatabaseProblem, EventType.SqlLoginFailed },
            EventPredicate.Not(EventPredicate.AllOf(
                TypeIs(nameof(EventType.SqlBackup)),
                EventPredicate.Compare("Succeeded", EventPredicateOperator.Equal, true)))),
        EventMonitoringPreset.HyperVHealth => Combined(preset, EventType.HyperVVirtualMachineShutdown, EventType.HyperVVirtualMachineStateChanged,
            EventType.HyperVVirtualMachineFailure, EventType.HyperVVirtualMachineLifecycle, EventType.HyperVOperationFailed,
            EventType.HyperVMigration, EventType.HyperVReplicationProblem),
        EventMonitoringPreset.ClusterHealth => Combined(preset, EventType.ClusterNodeLost, EventType.ClusterResourceFailed,
            EventType.ClusterStorageProblem, EventType.ClusterNetworkProblem, EventType.ClusterRoleMoved),
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    private static EventMonitoringPresetDefinition Combined(EventMonitoringPreset preset, params EventType[] types) =>
        new(preset, types, predicate: null);

    private static EventMonitoringPresetDefinition Simple(EventMonitoringPreset preset, EventType type) =>
        new(preset, new[] { type }, predicate: null);

    private static EventPredicate TypeIs(string name) => EventPredicate.Compare(
        "TypeName",
        EventPredicateOperator.Equal,
        name);
}

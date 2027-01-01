using System.Reflection;
using System.Text.RegularExpressions;

namespace EventViewerX;

public static partial class EventTypeCatalog {
    private static readonly ConcurrentDictionary<EventType, EventTypeDefinition> DefinitionCache = new();

    private static readonly IReadOnlyDictionary<EventType, EventType[]> CompositeMembers =
        new Dictionary<EventType, EventType[]> {
            [EventType.ActiveDirectoryAuthentication] = new[] {
                EventType.ADUserLogon,
                EventType.ADUserLogonFailed,
                EventType.ADUserLogonNTLMv1,
                EventType.ADUserLockouts,
                EventType.ADUserUnlocked,
                EventType.ADUserPrivilegeUse,
                EventType.KerberosActivity
            },
            [EventType.ActiveDirectoryAccountLifecycle] = new[] {
                EventType.ADUserCreateChange,
                EventType.ADUserStatus,
                EventType.ADUserLockouts,
                EventType.ADUserUnlocked,
                EventType.ADUserChangeDetailed,
                EventType.ADGroupMembershipChange,
                EventType.ADGroupChange,
                EventType.ADGroupCreateDelete,
                EventType.ADGroupChangeDetailed,
                EventType.ADComputerCreateChange,
                EventType.ADComputerDeleted,
                EventType.ADComputerChangeDetailed,
                EventType.ADOrganizationalUnitChangeDetailed,
                EventType.ADOtherChangeDetailed
            },
            [EventType.ActiveDirectoryChanges] = new[] {
                EventType.ActiveDirectoryAccountLifecycle,
                EventType.GroupPolicyActivity,
                EventType.ADUserRightsAssignment,
                EventType.AuditPolicyChange,
                EventType.TrustChanged,
                EventType.DomainPolicyChanged,
                EventType.DsrmPasswordChanged,
                EventType.SidHistoryChanged
            },
            [EventType.GroupPolicyActivity] = new[] {
                EventType.ADGroupPolicyChanges,
                EventType.ADGroupPolicyEdits,
                EventType.ADGroupPolicyLinks,
                EventType.ADGroupPolicyChangesDetailed,
                EventType.GpoCreated,
                EventType.GpoDeleted,
                EventType.GpoModified,
                EventType.ClientGroupPoliciesApplication,
                EventType.ClientGroupPoliciesSystem,
                EventType.GroupPolicyFailed
            },
            [EventType.KerberosActivity] = new[] {
                EventType.KerberosTGTRequest,
                EventType.KerberosServiceTicket,
                EventType.KerberosTicketFailure,
                EventType.KerberosPolicyChange,
                EventType.KerberosKdcRc4Audit
            },
            [EventType.AuthenticationHealth] = new[] {
                EventType.ADUserLogonNTLMv1,
                EventType.KerberosTGTRequest,
                EventType.KerberosServiceTicket,
                EventType.KerberosKdcRc4Audit,
                EventType.ADLdapBindingSummary,
                EventType.ADLdapBindingDetails
            },
            [EventType.ScheduledTaskActivity] = new[] {
                EventType.ScheduledTaskCreated,
                EventType.ScheduledTaskDeleted,
                EventType.ScheduledTaskEnabled,
                EventType.ScheduledTaskDisabled,
                EventType.ScheduledTaskUpdated
            },
            [EventType.FirewallRuleActivity] = new[] {
                EventType.FirewallRuleAdded,
                EventType.FirewallRuleChange,
                EventType.FirewallRuleDeleted
            },
            [EventType.DefenderSecurity] = new[] {
                EventType.DefenderThreatDetected,
                EventType.DefenderThreatAction,
                EventType.DefenderConfigurationChanged,
                EventType.DefenderProtectionChanged
            },
            [EventType.OperatingSystemLifecycle] = new[] {
                EventType.OSStartup,
                EventType.OSStartupSecurity,
                EventType.OSShutdown,
                EventType.OSUncleanShutdown,
                EventType.OSCrash,
                EventType.OSBugCheck,
                EventType.OSCrashOnAuditFailRecovery,
                EventType.OSTimeChange
            },
            [EventType.WindowsSecurityChanges] = new[] {
                EventType.AuditPolicyChange,
                EventType.FirewallRuleActivity,
                EventType.DefenderSecurity,
                EventType.BitLockerKeyChange,
                EventType.BitLockerSuspended,
                EventType.DeviceDisabled,
                EventType.DeviceRecognized,
                EventType.ObjectDeletion,
                EventType.ScheduledTaskActivity,
                EventType.LogsClearedSecurity,
                EventType.LogsClearedOther,
                EventType.LogsFullSecurity
            },
            [EventType.EntraConnectHealth] = new[] {
                EventType.AADConnectStagingEnabled,
                EventType.AADConnectStagingDisabled,
                EventType.AADConnectPasswordSyncFailed,
                EventType.AADSyncCycleStage,
                EventType.AADSyncProvisionCredentialsPing,
                EventType.AADSyncPasswordHashSyncStatus,
                EventType.AADSyncImportStatus,
                EventType.AADSyncFilterStatus,
                EventType.SyncCompleted
            },
            [EventType.NetworkSecurity] = new[] {
                EventType.NetworkAccessAuthenticationPolicy,
                EventType.FirewallRuleActivity,
                EventType.ADSMBServerAuditV1,
                EventType.NetworkMonitorDriverLoaded
            },
            [EventType.InfrastructureHealth] = new[] {
                EventType.OperatingSystemLifecycle,
                EventType.WindowsUpdateFailure,
                EventType.DfsReplicationError,
                EventType.HyperVVirtualMachineStarted,
                EventType.HyperVVirtualMachineShutdown,
                EventType.IISSiteBindingFailure,
                EventType.IISSiteStopped,
                EventType.ExchangeDatabaseMounted,
                EventType.EntraConnectHealth
            }
        };

    /// <summary>Returns every built-in leaf and composite event definition.</summary>
    public static IReadOnlyList<EventTypeDefinition> GetDefinitions() {
        return EventEnum.GetValues<EventType>()
            .Select(GetDefinition)
            .ToArray();
    }

    /// <summary>Returns metadata for one built-in event definition.</summary>
    public static EventTypeDefinition GetDefinition(EventType type) {
        if (!Enum.IsDefined(typeof(EventType), type)) {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The event type is not defined.");
        }
        return DefinitionCache.GetOrAdd(type, CreateDefinition);
    }

    /// <summary>Expands leaf and composite definitions into a distinct ordered leaf list.</summary>
    public static IReadOnlyList<EventType> Expand(IEnumerable<EventType> eventTypes) {
        if (eventTypes == null) {
            throw new ArgumentNullException(nameof(eventTypes));
        }

        var result = new List<EventType>();
        var emitted = new HashSet<EventType>();
        var active = new HashSet<EventType>();
        foreach (EventType type in eventTypes) {
            ExpandOne(type, result, emitted, active);
        }
        return result;
    }

    /// <summary>Returns the distinct native sources selected by one or more leaf or composite definitions.</summary>
    /// <exception cref="NotSupportedException">A selected definition or composite member has an unavailable source. Inspect its UnavailableReason before querying.</exception>
    public static IReadOnlyList<EventSourceDefinition> GetSources(IEnumerable<EventType> eventTypes) {
        IReadOnlyList<EventType> expanded = Expand(eventTypes);
        EnsureSourcesAvailable(expanded);
        return GetSourcesForInspection(expanded);
    }

    /// <summary>Returns inspected source metadata without enabling unavailable definitions for native execution.</summary>
    internal static IReadOnlyList<EventSourceDefinition> GetSourcesForInspection(IEnumerable<EventType> eventTypes) {
        IReadOnlyList<EventType> expanded = Expand(eventTypes);
        var mode = _discoveryMode;
        EnsureInitialized();
        var sources = new List<EventSourceDefinition>();
        foreach (EventType type in expanded) {
            if (IsSourceUnavailable(type)) { continue; }
            if (TryGetRuleSource(
                type,
                mode,
                out string logName,
                out IReadOnlyList<int> eventIds,
                out IReadOnlyList<string> providerNames)) {
                sources.Add(new EventSourceDefinition(logName, eventIds, providerNames));
            }
        }

        return sources
            .GroupBy(static source => CreateSourceGroupKey(source.LogName, source.ProviderNames))
            .Select(static group => new EventSourceDefinition(
                group.First().LogName,
                group.SelectMany(static source => source.EventIds),
                group.First().ProviderNames))
            .OrderBy(static source => source.LogName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(static source => string.Join("\n", source.ProviderNames), StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static string CreateSourceGroupKey(string logName, IReadOnlyList<string> providerNames) {
        return string.Concat(
            logName.Trim().ToUpperInvariant(),
            "\u001F",
            string.Join("\u001F", providerNames.Select(static provider => provider.Trim().ToUpperInvariant())));
    }

    private static void ExpandOne(
        EventType type,
        List<EventType> result,
        HashSet<EventType> emitted,
        HashSet<EventType> active) {

        if (!Enum.IsDefined(typeof(EventType), type)) {
            throw new ArgumentOutOfRangeException(nameof(type), type, "The event type is not defined.");
        }
        if (!CompositeMembers.TryGetValue(type, out EventType[]? members)) {
            if (emitted.Add(type)) {
                result.Add(type);
            }
            return;
        }
        if (!active.Add(type)) {
            throw new InvalidOperationException($"Composite event definition '{type}' contains a cycle.");
        }
        foreach (EventType member in members) {
            ExpandOne(member, result, emitted, active);
        }
        active.Remove(type);
    }

    private static EventTypeDefinition CreateDefinition(EventType type) {
        string displayName = type switch {
            EventType.IISSiteStopped => "IIS WWW service stopped",
            EventType.NetworkMonitorDriverLoaded => "Packet-monitor driver service activity",
            EventType.ADSMBServerAuditV1 => "SMB1 Server Audit",
            EventType.AADSyncPasswordHashSyncStatus => "Entra Connect Password Hash Sync Status",
            EventType.SyncCompleted => "Entra Connect Sync Completed",
            _ => SplitWords(type.ToString())
        };
        string category = ResolveCategory(type);
        EventType[] includedTypes = CompositeMembers.TryGetValue(type, out EventType[]? members)
            ? members.ToArray()
            : Array.Empty<EventType>();
        Type? recordType = includedTypes.Length == 0
            ? GetEventRuleType(type)
            : null;
        IReadOnlyList<EventFieldDefinition> fields = recordType == null
            ? includedTypes.Length == 0 ? Array.Empty<EventFieldDefinition>() : Expand(new[] { type })
                .Select(GetDefinition)
                .SelectMany(static definition => definition.Fields)
                .GroupBy(static field => field.Name, StringComparer.OrdinalIgnoreCase)
                .Select(static group => group.First())
                .ToArray()
            : GetFields(recordType);
        string? unavailableReason = GetUnavailableSourceReason(type);
        string description = unavailableReason != null
            ? "Not available: Windows records no reliable event for this."
            : EventTypeDescriptions.Get(type) is { Length: > 0 } text ? text : displayName + " events.";

        return new EventTypeDefinition(
            type,
            displayName,
            description,
            category,
            GetSourcesForInspection(new[] { type }),
            fields,
            recordType,
            includedTypes,
            unavailableReason);
    }

    private static IReadOnlyList<EventFieldDefinition> GetFields(
#if NET5_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties |
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields)]
#endif
        Type recordType) {
        var fields = new List<EventFieldDefinition>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (PropertyInfo property in recordType.GetProperties(BindingFlags.Instance | BindingFlags.Public)) {
            if (property.GetIndexParameters().Length != 0 || EventRuleBase.IsRoutingMember(property.Name) || !seen.Add(property.Name)) {
                continue;
            }
            fields.Add(new EventFieldDefinition(
                property.Name,
                SplitWords(property.Name),
                property.PropertyType,
                property.DeclaringType == typeof(EventTypeRecord),
                EventTypeDescriptions.Get(property.DeclaringType, property.Name)));
        }
        foreach (FieldInfo field in recordType.GetFields(BindingFlags.Instance | BindingFlags.Public)) {
            if (!seen.Add(field.Name)) {
                continue;
            }
            fields.Add(new EventFieldDefinition(
                field.Name,
                SplitWords(field.Name),
                field.FieldType,
                field.DeclaringType == typeof(EventTypeRecord),
                EventTypeDescriptions.Get(field.DeclaringType, field.Name)));
        }
        return fields;
    }

    internal static IReadOnlyList<EventFieldDefinition> GetCommonFields() {
        return GetFields(typeof(EventTypeRecord));
    }

    private static string ResolveCategory(EventType type) {
        string name = type.ToString();
        if (type == EventType.ADSMBServerAuditV1 || Has("Firewall", "Dhcp", "Dns", "Smb", "NetworkAccess", "NetworkSecurity", "NetworkMonitor", "NetworkPromiscuous")) {
            return "Network";
        }
        if (Has("Certificate")) { return "Certificate Services"; }
        if (Has("AAD", "Entra", "SyncCompleted")) { return "Entra Connect"; }
        if (Has("HyperV", "Cluster")) { return "Hyper-V and clusters"; }
        if (Has("Sql")) { return "SQL Server"; }
        if (Has("IIS", "Exchange", "InfrastructureHealth")) { return "Servers"; }
        if (Has("ADUserLogon", "ADUserPrivilegeUse", "ActiveDirectoryAuthentication", "Authentication", "Kerberos", "Ntlm", "ADLdap", "LdapChannel", "NetlogonWeak", "RemoteDesktop")) {
            return "Sign-in";
        }
        if (Has("AD", "ActiveDirectory", "Gpo", "GroupPolicy", "DomainPolicy", "DsrmPassword", "LdapExpensive", "ManagedServiceAccount", "SamRequest", "SidHistory", "SysvolReplication", "DfsReplication", "TrustChanged")) {
            return "Active Directory";
        }
        return "Windows";

        bool Has(params string[] starts) => starts.Any(start => name.StartsWith(start, StringComparison.Ordinal));
    }

    private static string SplitWords(string value) {
        string separated = Regex.Replace(
            value,
            "(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])",
            " ");
        separated = separated.Replace("NTL Mv1", "NTLMv1").Replace("Bit Locker", "BitLocker").Replace("Hyper V", "Hyper-V")
            .Replace("AAD Connect", "Entra Connect").Replace("AAD Sync", "Entra Connect");
        return string.Join(" ", separated.Split(' ').Select(static word => word switch {
            "Ldap" => "LDAP",
            "Dfs" => "DFS",
            "Dhcp" => "DHCP",
            "Dns" => "DNS",
            "Gpo" => "GPO",
            "Guid" => "GUID",
            "Id" => "ID",
            "Dsrm" => "DSRM",
            "Kdc" => "KDC",
            "Laps" => "LAPS",
            "Ntlm" => "NTLM",
            "Rc4" => "RC4",
            "Sam" => "SAM",
            "Sql" => "SQL",
            "Sysvol" => "SYSVOL",
            "Ip" => "IP",
            "Rdp" => "RDP",
            "Sid" => "SID",
            "Smb" => "SMB",
            "Tgt" => "TGT",
            "Url" => "URL",
            "Wec" => "WEC",
            "Xml" => "XML",
            _ => word
        }));
    }
}

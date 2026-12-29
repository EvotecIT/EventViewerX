using System.Security.AccessControl;
using System.Security.Principal;

namespace EventViewerX;

/// <summary>
/// Sets computers up to send their events to a Windows Event Collector, and undoes it. The computer keeps a note of what
/// was changed, so that disabling leaves everything alone that was there before.
/// </summary>
public static class EventForwardingSourceManager {
    private const string StartModeRecord = "WinRmStartMode";
    private const string StartedRecord = "WinRmWasStopped";
    private const string AccessRecordPrefix = "Access:";
    private static readonly SecurityIdentifier NetworkService = new(WellKnownSidType.NetworkServiceSid, null);

    // Windows forwards events as Network Service. These groups are in the token of that account.
    private static readonly HashSet<string> ForwarderSids = new(StringComparer.OrdinalIgnoreCase) {
        NetworkService.Value, "S-1-1-0", "S-1-5-6", "S-1-5-11", "S-1-5-32-545"
    };

    /// <summary>Reads the current setup of a computer. Null means this one.</summary>
    public static EventForwardingSourceStatus GetStatus(
        string? machineName = null,
        IEnumerable<string>? logNames = null,
        CancellationToken cancellationToken = default) =>
        GetStatus(new EventForwardingSourceHost(machineName), Name(machineName), Logs(logNames), cancellationToken);

    /// <summary>Plans what a computer needs to send the given logs to a collector.</summary>
    /// <param name="machineName">Computer that sends events. Null means this one.</param>
    /// <param name="subscriptionManager">Policy value of the collector, from <see cref="CollectorSourcePolicy.BuildSubscriptionManagerValue"/>.</param>
    /// <param name="logNames">Logs that the forwarding service must be able to read.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    public static EventForwardingPlan PlanEnable(
        string? machineName,
        string subscriptionManager,
        IEnumerable<string> logNames,
        CancellationToken cancellationToken = default) =>
        PlanEnable(new EventForwardingSourceHost(machineName), Name(machineName), subscriptionManager, Logs(logNames), cancellationToken);

    /// <summary>Plans how a computer stops sending events to a collector. Without a collector, it stops for all of them.</summary>
    public static EventForwardingPlan PlanDisable(
        string? machineName,
        string? collectorHostName,
        CancellationToken cancellationToken = default) =>
        PlanDisable(new EventForwardingSourceHost(machineName), Name(machineName), collectorHostName, cancellationToken);

    internal static EventForwardingSourceStatus GetStatus(
        IEventForwardingSourceHost host, string machineName, IReadOnlyList<string> logNames, CancellationToken cancellationToken) {

        (string mode, bool running) = host.ReadWinRm(cancellationToken);
        return new EventForwardingSourceStatus {
            MachineName = machineName,
            Collectors = host.ReadPolicy().Values.Select(CollectorOf).Where(static name => name != null).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()!,
            WinRmRunning = running,
            WinRmStartMode = mode,
            UnreadableLogs = logNames.Where(log => !CanForward(host.ReadAccess(log))).ToArray()
        };
    }

    internal static EventForwardingPlan PlanEnable(
        IEventForwardingSourceHost host, string machineName, string subscriptionManager, IReadOnlyList<string> logNames, CancellationToken cancellationToken) {

        string collector = CollectorOf(subscriptionManager)
            ?? throw new ArgumentException("The policy value must name a collector, such as Server=http://collector:5985/wsman/SubscriptionManager/WEC,Refresh=60.", nameof(subscriptionManager));
        var plan = new EventForwardingPlan(machineName);
        foreach (string log in logNames) {
            string? access = host.ReadAccess(log);
            if (CanForward(access)) { continue; }
            plan.Add($"Let the forwarding service read the {log} log", _ => {
                host.WriteRecord(AccessRecordPrefix + log, "added");
                host.WriteAccess(log, AddForwarder(host.ReadAccess(log)!));
            });
        }
        (string mode, bool running) = host.ReadWinRm(cancellationToken);
        if (!string.Equals(mode, "Automatic", StringComparison.OrdinalIgnoreCase)) {
            plan.Add("Start Windows Remote Management with Windows", token => {
                if (!host.ReadRecord().ContainsKey(StartModeRecord)) { host.WriteRecord(StartModeRecord, mode); }
                host.SetWinRmStartMode("Automatic", token);
            });
        }
        IReadOnlyDictionary<string, string> policy = host.ReadPolicy();
        KeyValuePair<string, string>[] existing = policy.Where(item => IsCollector(item.Value, collector)).ToArray();
        if (!existing.Any(item => string.Equals(item.Value, subscriptionManager, StringComparison.OrdinalIgnoreCase))) {
            string name = existing.Length > 0
                ? existing[0].Key
                : Enumerable.Range(1, int.MaxValue).Select(static number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)).First(number => !policy.ContainsKey(number));
            plan.Add($"Send events to {collector}", _ => host.WritePolicy(name, subscriptionManager));
            if (running) { plan.Add(host.RefreshText, host.RefreshForwarder); }
        }
        if (!running) {
            plan.Add("Start Windows Remote Management", token => {
                host.WriteRecord(StartedRecord, "true");
                host.StartWinRm(token);
            });
        }
        return plan;
    }

    internal static EventForwardingPlan PlanDisable(
        IEventForwardingSourceHost host, string machineName, string? collectorHostName, CancellationToken cancellationToken) {

        var plan = new EventForwardingPlan(machineName);
        IReadOnlyDictionary<string, string> policy = host.ReadPolicy();
        KeyValuePair<string, string>[] leaving = policy.Where(item => CollectorOf(item.Value) != null &&
            (string.IsNullOrWhiteSpace(collectorHostName) || IsCollector(item.Value, collectorHostName!.Trim()))).ToArray();
        foreach (KeyValuePair<string, string> item in leaving) {
            plan.Add($"Stop sending events to {CollectorOf(item.Value)}", _ => host.WritePolicy(item.Key, null));
        }
        IReadOnlyDictionary<string, string> record = host.ReadRecord();
        bool last = policy.Count == leaving.Length;
        if (leaving.Length > 0 && !(last && record.ContainsKey(StartedRecord)) && host.ReadWinRm(cancellationToken).Running) {
            plan.Add(host.RefreshText, host.RefreshForwarder);
        }
        if (!last) { return plan; }

        // No collector is left, so the changes that Enable made are no longer needed.
        foreach (string entry in record.Keys.Where(static key => key.StartsWith(AccessRecordPrefix, StringComparison.OrdinalIgnoreCase)).ToArray()) {
            string log = entry.Substring(AccessRecordPrefix.Length);
            plan.Add($"Take back the forwarding service's permission to read the {log} log", _ => {
                if (host.ReadAccess(log) is { } access) { host.WriteAccess(log, RemoveForwarder(access)); }
                host.WriteRecord(entry, null);
            });
        }
        if (record.TryGetValue(StartModeRecord, out string? mode)) {
            plan.Add($"Set the start of Windows Remote Management back to {mode}", token => {
                host.SetWinRmStartMode(mode, token);
                host.WriteRecord(StartModeRecord, null);
            });
        }
        if (record.ContainsKey(StartedRecord)) {
            plan.Add("Stop Windows Remote Management, which was not running before", token => {
                host.StopWinRm(token);
                host.WriteRecord(StartedRecord, null);
            });
        }
        return plan;
    }

    /// <summary>Whether the account that forwards events can read a log with these access rights. A log that does not exist needs none.</summary>
    internal static bool CanForward(string? securityDescriptor) {
        if (securityDescriptor == null) { return true; }
        RawAcl? acl = new RawSecurityDescriptor(securityDescriptor).DiscretionaryAcl;
        if (acl == null) { return true; }
        foreach (GenericAce entry in acl) {
            if (entry is not CommonAce ace || (ace.AccessMask & 1) == 0 || !ForwarderSids.Contains(ace.SecurityIdentifier.Value)) { continue; }
            return ace.AceQualifier == AceQualifier.AccessAllowed;
        }
        return false;
    }

    internal static string AddForwarder(string securityDescriptor) {
        var descriptor = new RawSecurityDescriptor(securityDescriptor);
        descriptor.DiscretionaryAcl ??= new RawAcl(GenericAcl.AclRevision, 1);
        descriptor.DiscretionaryAcl.InsertAce(descriptor.DiscretionaryAcl.Count,
            new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, 1, NetworkService, false, null));
        return descriptor.GetSddlForm(AccessControlSections.All);
    }

    internal static string RemoveForwarder(string securityDescriptor) {
        var descriptor = new RawSecurityDescriptor(securityDescriptor);
        RawAcl? acl = descriptor.DiscretionaryAcl;
        for (int index = (acl?.Count ?? 0) - 1; index >= 0; index--) {
            if (acl![index] is CommonAce { AceQualifier: AceQualifier.AccessAllowed, AccessMask: 1 } ace && ace.SecurityIdentifier == NetworkService) {
                acl.RemoveAce(index);
                break;
            }
        }
        return descriptor.GetSddlForm(AccessControlSections.All);
    }

    /// <summary>Returns the collector in a policy value, or null when the value has none.</summary>
    internal static string? CollectorOf(string value) {
        foreach (string part in value.Split(',')) {
            if (part.Trim().StartsWith("Server=", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(part.Trim().Substring(7), UriKind.Absolute, out Uri? address)) {
                return address.Host;
            }
        }
        return null;
    }

    private static bool IsCollector(string value, string collector) =>
        CollectorOf(value) is { } host && EventLogTarget.IsSameHost(host, collector);

    private static string Name(string? machineName) =>
        EventLogTarget.IsLocalMachine(machineName) ? Environment.MachineName : machineName!.Trim();

    private static IReadOnlyList<string> Logs(IEnumerable<string>? logNames) =>
        (logNames ?? Array.Empty<string>()).Where(static name => !string.IsNullOrWhiteSpace(name))
        .Select(static name => name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}

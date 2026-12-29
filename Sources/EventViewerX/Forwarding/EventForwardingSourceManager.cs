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
    private const string PolicyRecordPrefix = "Policy:";
    private const string BaselineRecord = "PolicyBefore";
    private const string StandaloneRecordPrefix = "Standalone:";
    private const string RefreshRecord = "RefreshPending";
    private const string DefaultRefresh = "Refresh=60";
    private static readonly SecurityIdentifier NetworkService = new(WellKnownSidType.NetworkServiceSid, null);

    // Windows forwards events as Network Service. These groups are in the token of that account.
    private static readonly HashSet<string> ForwarderSids = new(StringComparer.OrdinalIgnoreCase) {
        NetworkService.Value, "S-1-1-0", "S-1-5-6", "S-1-5-11", "S-1-5-32-545"
    };

    /// <summary>Reads the current setup of a computer. Null means this one.</summary>
    internal static EventForwardingSourceStatus GetStatus(
        string? machineName = null,
        IEnumerable<string>? logNames = null,
        CancellationToken cancellationToken = default) =>
        GetStatus(new EventForwardingSourceHost(machineName), Name(machineName), Logs(logNames), cancellationToken);

    /// <summary>Plans what a computer needs to send the given logs to a collector.</summary>
    /// <param name="machineName">Computer that sends events. Null means this one.</param>
    /// <param name="subscriptionManager">Policy value of the collector, from <see cref="CollectorSourcePolicy.BuildSubscriptionManagerValue"/>. An entry that is already there keeps its other options. It also keeps its refresh time when this value has the default of 60 seconds.</param>
    /// <param name="logNames">Logs that the forwarding service must be able to read.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    internal static EventForwardingPlan PlanEnable(
        string? machineName,
        string subscriptionManager,
        IEnumerable<string> logNames,
        CancellationToken cancellationToken = default) =>
        PlanEnable(new EventForwardingSourceHost(machineName), Name(machineName), subscriptionManager, Logs(logNames), standalone: true, cancellationToken);

    /// <summary>Plans the same for a subscription. Removing the subscription undoes only this, and not what <see cref="PlanEnable(string, string, IEnumerable{string}, CancellationToken)"/> set up.</summary>
    internal static EventForwardingPlan PlanSubscriptionSource(string machineName, string subscriptionManager, IEnumerable<string> logNames, CancellationToken cancellationToken) =>
        PlanEnable(new EventForwardingSourceHost(machineName), Name(machineName), subscriptionManager, Logs(logNames), standalone: false, cancellationToken);

    /// <summary>Plans how a computer stops sending events to a collector. Without a collector, it stops for all of them.</summary>
    internal static EventForwardingPlan PlanDisable(
        string? machineName,
        string? collectorHostName,
        CancellationToken cancellationToken = default) =>
        PlanDisable(new EventForwardingSourceHost(machineName), Name(machineName),
            collectorHostName == null ? Array.Empty<string>()
            : string.IsNullOrWhiteSpace(collectorHostName) ? throw new ArgumentException("The name of the collector is empty.", nameof(collectorHostName))
            : new[] { collectorHostName.Trim() }, restore: false, cancellationToken);

    /// <summary>
    /// Plans how a computer leaves the collector of a subscription. An entry that was there before stays, and one that was
    /// replaced comes back.
    /// </summary>
    internal static EventForwardingPlan PlanUndo(
        string? machineName,
        IReadOnlyList<string> collectorHostNames,
        CancellationToken cancellationToken = default) =>
        collectorHostNames.Count == 0
            ? throw new ArgumentException("Name the collector.", nameof(collectorHostNames))
            : PlanDisable(new EventForwardingSourceHost(machineName), Name(machineName), collectorHostNames, restore: true, cancellationToken);

    internal static EventForwardingSourceStatus GetStatus(
        IEventForwardingSourceHost host, string machineName, IReadOnlyList<string> logNames, CancellationToken cancellationToken) {

        cancellationToken.ThrowIfCancellationRequested();
        (string mode, bool running) = host.ReadWinRm();
        (string Log, string? Access)[] logs = logNames.Select(log => (log, host.ReadAccess(log))).ToArray();
        Uri[] addresses = host.ReadPolicy().Values.Select(AddressOf).Where(static address => address != null).Distinct().ToArray()!;
        return new EventForwardingSourceStatus {
            MachineName = machineName,
            Collectors = addresses.Select(static address => address.Host).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            Addresses = addresses,
            WinRmRunning = running,
            WinRmStartMode = mode,
            UnreadableLogs = logs.Where(static item => !CanForward(item.Access)).Select(static item => item.Log).ToArray(),
            MissingLogs = logs.Where(static item => item.Access == null).Select(static item => item.Log).ToArray()
        };
    }

    internal static EventForwardingPlan PlanEnable(
        IEventForwardingSourceHost host, string machineName, string subscriptionManager, IReadOnlyList<string> logNames, bool standalone, CancellationToken cancellationToken) =>
        EventForwardingPlan.Create(() => BuildEnable(host, machineName, subscriptionManager, logNames, standalone, cancellationToken));

    private static EventForwardingPlan BuildEnable(
        IEventForwardingSourceHost host, string machineName, string subscriptionManager, IReadOnlyList<string> logNames, bool standalone, CancellationToken cancellationToken) {

        string collector = CollectorOf(subscriptionManager)
            ?? throw new ArgumentException("The policy value must name a collector, such as Server=http://collector:5985/wsman/SubscriptionManager/WEC,Refresh=60.", nameof(subscriptionManager));
        cancellationToken.ThrowIfCancellationRequested();
        var plan = new EventForwardingPlan(machineName);
        foreach (string log in logNames) {
            string? access = host.ReadAccess(log);
            if (CanForward(access)) { continue; }
            if (!CanForward(AddForwarder(access!))) {
                throw new InvalidOperationException($"The access rights of the {log} log deny reading to the forwarding service. Remove that entry first.");
            }
            plan.Add($"Let the forwarding service read the {log} log", _ => {
                // Earlier steps take time, so the access rights are read again.
                string? current = host.ReadAccess(log);
                if (CanForward(current)) { return; }
                host.WriteRecord(AccessRecordPrefix + log, "added");
                host.WriteAccess(log, AddForwarder(current!));
            });
        }
        IReadOnlyDictionary<string, string> record = host.ReadRecord();
        (string mode, bool running) = host.ReadWinRm();
        if (!string.Equals(mode, "Automatic", StringComparison.OrdinalIgnoreCase)) {
            plan.Add("Start Windows Remote Management with Windows", token => {
                if (!record.ContainsKey(StartModeRecord)) { host.WriteRecord(StartModeRecord, mode); }
                host.SetWinRmStartMode("Automatic", token);
            });
        }
        IReadOnlyDictionary<string, string> policy = host.ReadPolicy();
        bool pending = record.ContainsKey(RefreshRecord);
        KeyValuePair<string, string>[] existing = FindCollector(policy, collector).OrderByDescending(item => SameEndpoint(item.Value, subscriptionManager)).ToArray();
        if (existing.Length > 0) { subscriptionManager = KeepOptions(existing[0].Value, subscriptionManager); }
        KeyValuePair<string, string>[] matching = existing.Where(item => string.Equals(item.Value, subscriptionManager, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matching.Length == 0) {
            string name = existing.Length > 0
                ? existing[0].Key
                : Enumerable.Range(1, int.MaxValue).Select(static number => number.ToString(System.Globalization.CultureInfo.InvariantCulture)).First(number => !policy.ContainsKey(number));
            // The first note says what was there before EventViewerX.
            string? replaced = existing.Length == 0 ? null : existing[0].Value;
            // What someone set up without a subscription comes back when the subscription is gone.
            string? before = replaced == null ? null
                : (standalone || !IsStandalone(record, name, replaced)) && NoteOf(record, name, replaced) is { } known ? known.Before : replaced;
            plan.Add($"Send events to {collector}", _ => {
                RequireUnchanged(host, name, replaced);
                // Until the entry is written, the note knows both values, so that a failure does not lose the first one.
                if (replaced != null) { WriteNote(host, name, subscriptionManager, before, replaced); } else { WriteNote(host, name, subscriptionManager, before); }
                WritePolicy(host, name, subscriptionManager, running);
                if (replaced != null) { WriteNote(host, name, subscriptionManager, before); }
                if (standalone) { host.WriteRecord(StandaloneRecordPrefix + name, subscriptionManager); }
            }, replaced);
        } else if (standalone && record.ContainsKey(PolicyRecordPrefix + matching[0].Key) && !IsStandalone(record, matching[0].Key, matching[0].Value)) {
            plan.AddNote(() => host.WriteRecord(StandaloneRecordPrefix + matching[0].Key, matching[0].Value));
        }
        bool shares = logNames.Any(log => !CanForward(host.ReadAccess(log))) || !Same(mode, "Automatic") || (!running && !pending);
        if (shares && !record.Keys.Any(IsShared)) {
            // Only collectors that were there before can do without the settings that are changed now.
            plan.AddNote(() => host.WriteRecord(BaselineRecord, string.Join("|", policy.Values)), first: true);
        }
        AddRefresh(plan, host, running, matching.Length == 0, pending);
        if (!running && !pending) {
            plan.Add("Start Windows Remote Management", token => {
                host.WriteRecord(StartedRecord, "true");
                host.StartWinRm(token);
            });
        }
        // The service and the logs are shared. Undoing another collector must not take away what this one needs.
        if (matching.Length > 0 && NoteOf(record, matching[0].Key, matching[0].Value) == null && (plan.HasChanges || record.Keys.Any(IsShared))) {
            plan.Add($"Remember that {collector} needs these settings", _ => {
                WriteNote(host, matching[0].Key, matching[0].Value, matching[0].Value);
                if (standalone) { host.WriteRecord(StandaloneRecordPrefix + matching[0].Key, matching[0].Value); }
            });
        }
        return plan;
    }

    private static bool IsShared(string key) => key is StartModeRecord or StartedRecord || key.StartsWith(AccessRecordPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>What an entry was before it was set up here. No value means that there was none.</summary>
    private sealed class PolicyNote {
        internal PolicyNote(string? before) => Before = before;
        internal string? Before { get; }
    }

    /// <summary>Returns the note about an entry, or null when it was not set up here or someone has changed it since.</summary>
    private static PolicyNote? NoteOf(IReadOnlyDictionary<string, string> record, string entry, string value) {
        if (!record.TryGetValue(PolicyRecordPrefix + entry, out string? note)) { return null; }
        // The value, what was there before, and the value that is being replaced.
        string[] parts = note.Split('|');
        if (parts.Length < 2 || !(Same(parts[0], value) || (parts.Length > 2 && Same(parts[2], value)))) { return null; }
        return new PolicyNote(parts[1].Length == 0 ? null : parts[1]);
    }

    private static void WriteNote(IEventForwardingSourceHost host, string entry, string value, string? before, string? replacing = null) =>
        host.WriteRecord(PolicyRecordPrefix + entry, $"{value}|{before}" + (replacing == null ? string.Empty : "|" + replacing));

    /// <summary>Whether an entry was set up without a subscription, so that removing a subscription must leave it.</summary>
    private static bool IsStandalone(IReadOnlyDictionary<string, string> record, string entry, string value) =>
        record.TryGetValue(StandaloneRecordPrefix + entry, out string? standalone) && Same(standalone, value);

    private static bool Same(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static void RequireUnchanged(IEventForwardingSourceHost host, string entry, string? expected) {
        if ((host.ReadPolicy().TryGetValue(entry, out string? current) ? current : null) != expected) {
            throw new InvalidOperationException("Someone else has just changed this entry. Run the command again");
        }
    }

    // The note stays until the service has read the setting, so that the next attempt finishes what this one could not.
    private static void WritePolicy(IEventForwardingSourceHost host, string name, string? value, bool running) {
        if (running) { host.WriteRecord(RefreshRecord, "true"); }
        host.WritePolicy(name, value);
    }

    private static void AddRefresh(EventForwardingPlan plan, IEventForwardingSourceHost host, bool running, bool changed, bool pending) {
        if (running ? changed || pending : pending) {
            // A stopped service with an open note was running before: only its restart failed.
            plan.Add(running ? host.RefreshText : "Start Windows Remote Management again, which an earlier attempt could not", token => {
                if (running) { host.RefreshForwarder(token); } else { host.StartWinRm(token); }
                host.WriteRecord(RefreshRecord, null);
            });
        }
    }

    /// <param name="host">Computer to change.</param>
    /// <param name="machineName">Name of that computer.</param>
    /// <param name="collectorHostNames">Collectors to leave. Empty means all.</param>
    /// <param name="restore">Whether only entries that were made here are undone, and replaced ones come back.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    internal static EventForwardingPlan PlanDisable(
        IEventForwardingSourceHost host, string machineName, IReadOnlyList<string> collectorHostNames, bool restore, CancellationToken cancellationToken) =>
        EventForwardingPlan.Create(() => BuildDisable(host, machineName, collectorHostNames, restore, cancellationToken));

    private static EventForwardingPlan BuildDisable(
        IEventForwardingSourceHost host, string machineName, IReadOnlyList<string> collectorHostNames, bool restore, CancellationToken cancellationToken) {

        cancellationToken.ThrowIfCancellationRequested();
        var plan = new EventForwardingPlan(machineName);
        KeyValuePair<string, string>[] policy = host.ReadPolicy().Where(static item => CollectorOf(item.Value) != null).ToArray();
        IReadOnlyDictionary<string, string> record = host.ReadRecord();
        bool running = host.ReadWinRm().Running;
        KeyValuePair<string, string>[] leaving = collectorHostNames.Count == 0
            ? policy
            : collectorHostNames.SelectMany(name => FindCollector(policy, name)).GroupBy(static item => item.Key).Select(static group => group.First()).ToArray();
        if (restore) { leaving = leaving.Where(item => NoteOf(record, item.Key, item.Value) != null && !IsStandalone(record, item.Key, item.Value)).ToArray(); }
        // When undoing, entries that were there before do not count: the computer goes back to how it was with them. One
        // that someone added or changed later does count, because it may need the settings by now.
        string[]? baseline = record.TryGetValue(BaselineRecord, out string? values) ? values.Split('|') : null;
        bool last = !policy.Except(leaving).Any(item => !restore || record.ContainsKey(PolicyRecordPrefix + item.Key) ||
            baseline?.Contains(item.Value, StringComparer.OrdinalIgnoreCase) == false);
        // Neither does one that comes back and was set up without a subscription.
        last &= !restore || !leaving.Any(item => NoteOf(record, item.Key, item.Value)!.Before is { } value && IsStandalone(record, item.Key, value));
        bool changes = false;
        foreach (KeyValuePair<string, string> item in leaving) {
            string collector = CollectorOf(item.Value)!;
            string? before = restore ? NoteOf(record, item.Key, item.Value)!.Before : null;
            if (before == item.Value) {
                plan.Add($"Keep the entry for {collector}, which was there before", _ => host.WriteRecord(PolicyRecordPrefix + item.Key, null));
                continue;
            }
            changes = true;
            plan.Add(before == null ? $"Stop sending events to {collector}" : $"Set the entry for {collector} back to what it was", _ => {
                RequireUnchanged(host, item.Key, item.Value);
                WritePolicy(host, item.Key, before, running);
                if (before != null && IsStandalone(record, item.Key, before)) {
                    WriteNote(host, item.Key, before, null);
                    return;
                }
                host.WriteRecord(PolicyRecordPrefix + item.Key, null);
                host.WriteRecord(StandaloneRecordPrefix + item.Key, null);
            }, item.Value);
        }
        if (!(last && record.ContainsKey(StartedRecord))) {
            AddRefresh(plan, host, running, changes, record.ContainsKey(RefreshRecord));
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
                // Someone may have chosen another start since.
                if (Same(host.ReadWinRm().StartMode, "Automatic")) { host.SetWinRmStartMode(mode, token); }
                host.WriteRecord(StartModeRecord, null);
            });
        }
        if (record.ContainsKey(StartedRecord)) {
            plan.Add("Stop Windows Remote Management, which was not running before", token => {
                host.StopWinRm(token);
                host.WriteRecord(StartedRecord, null);
                host.WriteRecord(RefreshRecord, null);
            });
        }
        if (baseline != null) { plan.AddNote(() => host.WriteRecord(BaselineRecord, null)); }
        // Notes about entries that are gone have no use any more.
        foreach (string entry in record.Keys.Where(key => (key.StartsWith(PolicyRecordPrefix, StringComparison.OrdinalIgnoreCase) || key.StartsWith(StandaloneRecordPrefix, StringComparison.OrdinalIgnoreCase)) &&
                     !policy.Any(item => key.EndsWith(":" + item.Key, StringComparison.OrdinalIgnoreCase))).ToArray()) {
            plan.AddNote(() => host.WriteRecord(entry, null));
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
    private static bool SameEndpoint(string left, string right) => AddressOf(left) is { } one && AddressOf(right) is { } two &&
        one.Scheme == two.Scheme && one.Port == two.Port && string.Equals(one.Host, two.Host, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// An entry can name the issuer of the certificate that the computer signs in with, or its own refresh time.
    /// Both stay when the entry is replaced, unless the new one asks for something else.
    /// </summary>
    private static string KeepOptions(string existing, string wanted) {
        if (AddressOf(existing)?.Scheme != AddressOf(wanted)?.Scheme) { return wanted; }
        static string NameOf(string part) => part.Split('=')[0].Trim();
        List<string> parts = existing.Split(',').ToList();
        foreach (string part in wanted.Split(',')) {
            string name = NameOf(part);
            int index = parts.FindIndex(item => string.Equals(NameOf(item), name, StringComparison.OrdinalIgnoreCase));
            if (index < 0) {
                parts.Add(part);
            } else if (string.Equals(name, "Server", StringComparison.OrdinalIgnoreCase) ? !SameEndpoint(existing, wanted) : part.Trim() != DefaultRefresh) {
                parts[index] = part;
            }
        }
        return string.Join(",", parts);
    }

    internal static string? CollectorOf(string value) => AddressOf(value)?.Host;

    private static Uri? AddressOf(string value) {
        foreach (string part in value.Split(',')) {
            if (part.Trim().StartsWith("Server=", StringComparison.OrdinalIgnoreCase) &&
                Uri.TryCreate(part.Trim().Substring(7), UriKind.Absolute, out Uri? address)) {
                return address;
            }
        }
        return null;
    }

    private static KeyValuePair<string, string>[] FindCollector(IEnumerable<KeyValuePair<string, string>> policy, string collector) {
        KeyValuePair<string, string>[] found = policy.Where(item => CollectorOf(item.Value) is { } host && EventLogTarget.IsSameHost(host, collector)).ToArray();
        string[] full = found.Select(static item => CollectorOf(item.Value)!).Where(static host => host.IndexOf('.') > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return full.Length < 2 ? found
            : throw new ArgumentException($"'{collector}' could be {string.Join(" or ", full)}. Use the full name.", nameof(collector));
    }

    private static string Name(string? machineName) =>
        EventLogTarget.IsLocalMachine(machineName) ? Environment.MachineName : machineName!.Trim();

    private static IReadOnlyList<string> Logs(IEnumerable<string>? logNames) =>
        (logNames ?? Array.Empty<string>()).Where(static name => !string.IsNullOrWhiteSpace(name))
        .Select(static name => name.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
}

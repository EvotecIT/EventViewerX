using System.Xml.Linq;

namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const string CollectorRecord = "Collector";
    private const string AddressRecord = "CollectorAddress";
    private const string HostRecordPrefix = "Host:";
    private const string CreatedRecordPrefix = "Created:";

    /// <summary>Plans what this computer needs to collect events. The plan is empty when it is ready.</summary>
    internal static EventForwardingPlan PlanCollectorSetup(CancellationToken cancellationToken = default) =>
        EventForwardingPlan.Create(() => BuildCollectorSetup(cancellationToken));

    private static EventForwardingPlan BuildCollectorSetup(CancellationToken cancellationToken) {
        var plan = new EventForwardingPlan(Environment.MachineName);
        CollectorReadinessStatus state = GetCollectorReadiness(cancellationToken);
        bool ready = state.CollectorServiceRunning && state.WinRmServiceRunning && state.WinRmListenerAvailable && state.ForwardedEventsEnabled;
        string? access = ready ? FindBlockingAddressAccess(cancellationToken) : null;
        if (ready && access == null) { return plan; }
        if (!state.IsAdministrator) { throw new UnauthorizedAccessException("Run PowerShell as administrator to set this computer up as a collector."); }
        if (!state.CollectorServiceInstalled) { throw new InvalidOperationException("The Windows Event Collector service is not installed on this computer."); }
        if (access != null) {
            plan.Add("Let the collector service use the address on which events arrive, and restart it", token => AllowAndRecord(access, token));
            return plan;
        }
        bool configureWinRm = !state.WinRmServiceRunning || !state.WinRmListenerAvailable;
        // Only running services show whether this is needed.
        const string address = "and if it is needed, let the collector service use the address on which events arrive and restart it";
        plan.Add(configureWinRm
            ? "Set this computer up as a collector: start the collector service, turn on the Forwarded Events log, let Windows Remote Management accept connections, " + address
            : "Set this computer up as a collector: start the collector service, turn on the Forwarded Events log, " + address, token => {
                var host = new EventForwardingSourceHost(null);
                if (!host.ReadRecord().ContainsKey(CollectorRecord)) {
                    host.WriteRecord(CollectorRecord, $"{state.CollectorServiceStartMode};{state.CollectorServiceRunning};{state.ForwardedEventsEnabled}");
                }
                InitializeCollector(configureWinRm, token);
            });
        return plan;
    }

    private static void AllowAndRecord(string access, CancellationToken cancellationToken) {
        new EventForwardingSourceHost(null).WriteRecord(AddressRecord, "added");
        AllowCollectorAddress(access, cancellationToken);
    }

    /// <summary>Plans creating a subscription on this computer. An existing one with another definition is replaced only when asked to.</summary>
    internal static EventForwardingPlan PlanInstall(CollectorSubscriptionDefinition definition, bool replace = false, CancellationToken cancellationToken = default) {
        // The caller may change the definition before the plan is applied.
        definition.Validate();
        string name = definition.SubscriptionId.Trim(), xml = definition.ToXml(), collector = EventForwardingSetup.CollectorName(definition.CollectorHostName);
        return EventForwardingPlan.Create(() => BuildInstall(name, xml, collector, replace, cancellationToken));
    }

    private static EventForwardingPlan BuildInstall(string name, string xml, string collector, bool replace, CancellationToken cancellationToken) {
        var plan = new EventForwardingPlan(name);
        bool exists = GetCollectorSubscriptionSnapshot(name) != null;
        string? current = exists ? RunWecUtil(new[] { "gs", name, "/f:xml" }, cancellationToken) : null;
        bool same = exists && CollectorSubscriptionXml.AreEquivalent(current, xml);
        if (exists && !same && !replace) {
            throw new InvalidOperationException($"A subscription named '{name}' exists already. Add computers with Add-EVXCollectorSource, or replace it with -Force.");
        }
        var host = new EventForwardingSourceHost(null);
        if (!same) {
            plan.Add($"{(exists ? "Replace" : "Create")} the subscription", token => {
                // The note comes first. Otherwise a subscription whose note failed would look like someone else's.
                string? note = host.ReadRecord().TryGetValue(CreatedRecordPrefix + name, out string? known) ? known : null;
                host.WriteRecord(CreatedRecordPrefix + name, ContentOf(xml));
                try {
                    ApplyCollectorSubscriptionXmlCore(name, xml, static value => GetCollectorSubscriptionSnapshot(value), RunWecUtil, token, createOnly: !exists);
                } catch {
                    // Another command may have created it in the meantime. Then the note is that command's. One that
                    // existed is back as it was, and so is its note.
                    if (exists || GetCollectorSubscriptionSnapshot(name) == null || !WasCreatedHere(name)) { host.WriteRecord(CreatedRecordPrefix + name, note); }
                    throw;
                }
            }, current);
        }
        if (!string.Equals(GetCollectorHostName(name), collector, StringComparison.OrdinalIgnoreCase)) {
            plan.Add($"Remember that computers reach this collector as {collector}", _ => host.WriteRecord(HostRecordPrefix + name, collector));
        }
        return plan;
    }

    /// <summary>
    /// Returns the name under which the computers of a subscription reach this collector. Windows does not store it with the
    /// subscription, so another name than the full one of this computer is remembered separately.
    /// </summary>
    internal static string GetCollectorHostName(string subscriptionName) =>
        new EventForwardingSourceHost(null).ReadRecord().TryGetValue(HostRecordPrefix + subscriptionName.Trim(), out string? name) ? name : EventLogTarget.LocalMachineName;

    /// <summary>Whether <see cref="PlanInstall"/> created or replaced the subscription, so that uninstalling may delete it.</summary>
    internal static bool WasCreatedHere(string subscriptionName) =>
        new EventForwardingSourceHost(null).ReadRecord().TryGetValue(CreatedRecordPrefix + subscriptionName.Trim(), out string? content) &&
        content == ContentOf(RunWecUtil(new[] { "gs", subscriptionName.Trim(), "/f:xml" }, CancellationToken.None));

    /// <summary>
    /// Identifies a subscription by what it collects. Someone can delete one and create another with the same name, but
    /// adding computers or turning it off does not make it a different one.
    /// </summary>
    internal static string ContentOf(string xml) {
        string[] parts = XDocument.Parse(xml).Root!.Elements()
            .Where(static item => item.Name.LocalName is "SubscriptionType" or "Description" or "LogFile" or "Query")
            .Select(static item => item.Name.LocalName + "=" + (item.Name.LocalName == "Query" ? CollectorSubscriptionDefinition.NormalizeQueryXml(item.Value.Trim()) : item.Value.Trim()))
            .OrderBy(static item => item, StringComparer.Ordinal).ToArray();
        string content = string.Join("\n", parts);
        using var hash = System.Security.Cryptography.SHA256.Create();
        return BitConverter.ToString(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(content))).Replace("-", string.Empty);
    }

    private static void ForgetSubscription(string name) {
        var host = new EventForwardingSourceHost(null);
        host.WriteRecord(HostRecordPrefix + name, null);
        host.WriteRecord(CreatedRecordPrefix + name, null);
    }

    /// <summary>Plans turning a subscription of this computer on or off.</summary>
    internal static EventForwardingPlan PlanState(string name, bool enabled) => EventForwardingPlan.Create(() => {
        CollectorSubscriptionSnapshot current = Require(name);
        var plan = new EventForwardingPlan(current.SubscriptionName);
        if (current.IsEnabled != enabled) {
            plan.Add($"Turn the subscription {(enabled ? "on" : "off")}", _ => SetCollectorSubscriptionEnabled(current.SubscriptionName, enabled));
        }
        return plan;
    });

    /// <summary>Plans deleting a subscription of this computer.</summary>
    internal static EventForwardingPlan PlanRemove(string name) => EventForwardingPlan.Create(() => {
        CollectorSubscriptionSnapshot current = Require(name);
        var plan = new EventForwardingPlan(current.SubscriptionName);
        plan.Add("Delete the subscription", token => RemoveCollectorSubscription(current.SubscriptionName, token));
        return plan;
    });

    private static CollectorSubscriptionSnapshot Require(string name) => GetCollectorSubscriptionSnapshot(name.Trim())
        ?? throw NoSubscription(name);

    private static ArgumentException NoSubscription(string name) => new($"There is no subscription named '{name.Trim()}' on this computer.");

    /// <summary>
    /// Plans how this computer stops being a collector. The plan is empty while it has subscriptions, and when it was a
    /// collector already before EventViewerX set it up. The connections of Windows Remote Management stay as they are.
    /// </summary>
    /// <param name="removedSubscriptions">Subscriptions that are going to be removed first.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    internal static EventForwardingPlan PlanCollectorRemoval(IEnumerable<string>? removedSubscriptions = null, CancellationToken cancellationToken = default) =>
        EventForwardingPlan.Create(() => BuildCollectorRemoval(removedSubscriptions, cancellationToken));

    private static EventForwardingPlan BuildCollectorRemoval(IEnumerable<string>? removedSubscriptions, CancellationToken cancellationToken) {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = new EventForwardingPlan(Environment.MachineName);
        var host = new EventForwardingSourceHost(null);
        var removed = new HashSet<string>(removedSubscriptions ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, string> records = host.ReadRecord();
        bool hasAddress = records.ContainsKey(AddressRecord);
        if (!(records.TryGetValue(CollectorRecord, out string? record) || hasAddress) ||
            GetCollectorSubscriptionSnapshots().Any(item => !removed.Contains(item.SubscriptionName))) {
            return plan;
        }
        if (hasAddress) {
            plan.Add("Take back the collector service's access to the address on which events arrive", token => {
                RemoveCollectorAddress(token);
                host.WriteRecord(AddressRecord, null);
            });
        }
        if (record == null) { return plan; }
        string[] before = record.Split(';');
        plan.Add("Turn the collector off again, as it was before", token => {
            if (before.Length == 3) {
                if (before[2] == bool.FalseString) {
                    ChannelPolicyApplyResult result = EventLogChannelPolicyService.ApplyDetailed(new ChannelPolicy { LogName = "ForwardedEvents", IsEnabled = false }, token);
                    if (!result.Success) { throw new InvalidOperationException(string.Join(" ", result.Errors)); }
                }
                // Someone may have chosen another start since.
                if (ReadService("Wecsvc", null).StartMode == "Automatic") { WindowsServiceControl.SetStartMode("Wecsvc", before[0], null); }
                if (before[1] == bool.FalseString) { StopService("Wecsvc", null, token); }
            }
            host.WriteRecord(CollectorRecord, null);
        });
        return plan;
    }
}

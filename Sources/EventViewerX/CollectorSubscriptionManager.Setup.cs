namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const string CollectorRecord = "Collector";
    private const string AddressRecord = "CollectorAddress";
    private const string HostRecordPrefix = "Host:";
    private const string CreatedRecordPrefix = "Created:";

    /// <summary>Plans what this computer needs to collect events. The plan is empty when it is ready.</summary>
    public static EventForwardingPlan PlanCollectorSetup(CancellationToken cancellationToken = default) =>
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
    public static EventForwardingPlan PlanInstall(CollectorSubscriptionDefinition definition, bool replace = false, CancellationToken cancellationToken = default) =>
        EventForwardingPlan.Create(() => BuildInstall(definition, replace, cancellationToken));

    private static EventForwardingPlan BuildInstall(CollectorSubscriptionDefinition definition, bool replace, CancellationToken cancellationToken) {
        string name = definition.SubscriptionId.Trim();
        var plan = new EventForwardingPlan(name);
        bool exists = GetCollectorSubscriptionSnapshot(name) != null;
        bool same = exists && CollectorSubscriptionXml.AreEquivalent(RunWecUtil(new[] { "gs", name, "/f:xml" }, cancellationToken), definition.ToXml());
        if (exists && !same && !replace) {
            throw new InvalidOperationException($"A subscription named '{name}' exists already. Add computers with Add-EVXCollectorSource, or replace it with -Force.");
        }
        var host = new EventForwardingSourceHost(null);
        if (!same) {
            plan.Add($"{(exists ? "Replace" : "Create")} the subscription", token => ApplyCollectorSubscription(definition, token));
            plan.AddNote(() => host.WriteRecord(CreatedRecordPrefix + name, "true"));
        }
        string collector = EventForwardingSetup.CollectorName(definition.CollectorHostName);
        if (!string.Equals(GetCollectorHostName(name), collector, StringComparison.OrdinalIgnoreCase)) {
            plan.Add($"Remember that computers reach this collector as {collector}", _ => host.WriteRecord(HostRecordPrefix + name, collector));
        }
        return plan;
    }

    /// <summary>
    /// Returns the name under which the computers of a subscription reach this collector. Windows does not store it with the
    /// subscription, so another name than the full one of this computer is remembered separately.
    /// </summary>
    public static string GetCollectorHostName(string subscriptionName) =>
        new EventForwardingSourceHost(null).ReadRecord().TryGetValue(HostRecordPrefix + subscriptionName.Trim(), out string? name) ? name : EventLogTarget.LocalMachineName;

    /// <summary>Whether <see cref="PlanInstall"/> created or replaced the subscription, so that uninstalling may delete it.</summary>
    internal static bool WasCreatedHere(string subscriptionName) =>
        new EventForwardingSourceHost(null).ReadRecord().ContainsKey(CreatedRecordPrefix + subscriptionName.Trim());

    private static void ForgetSubscription(string name) {
        var host = new EventForwardingSourceHost(null);
        host.WriteRecord(HostRecordPrefix + name, null);
        host.WriteRecord(CreatedRecordPrefix + name, null);
    }

    /// <summary>Plans turning a subscription of this computer on or off.</summary>
    public static EventForwardingPlan PlanState(string name, bool enabled) => EventForwardingPlan.Create(() => {
        CollectorSubscriptionSnapshot current = Require(name);
        var plan = new EventForwardingPlan(current.SubscriptionName);
        if (current.IsEnabled != enabled) {
            plan.Add($"Turn the subscription {(enabled ? "on" : "off")}", _ => SetCollectorSubscriptionEnabled(current.SubscriptionName, enabled));
        }
        return plan;
    });

    /// <summary>Plans deleting a subscription of this computer.</summary>
    public static EventForwardingPlan PlanRemove(string name) => EventForwardingPlan.Create(() => {
        CollectorSubscriptionSnapshot current = Require(name);
        var plan = new EventForwardingPlan(current.SubscriptionName);
        plan.Add("Delete the subscription", token => RemoveCollectorSubscription(current.SubscriptionName, token));
        return plan;
    });

    private static CollectorSubscriptionSnapshot Require(string name) => GetCollectorSubscriptionSnapshot(name.Trim())
        ?? throw new ArgumentException($"There is no subscription named '{name.Trim()}' on this computer.", nameof(name));

    /// <summary>
    /// Plans how this computer stops being a collector. The plan is empty while it has subscriptions, and when it was a
    /// collector already before EventViewerX set it up. The connections of Windows Remote Management stay as they are.
    /// </summary>
    /// <param name="removedSubscriptions">Subscriptions that are going to be removed first.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    public static EventForwardingPlan PlanCollectorRemoval(IEnumerable<string>? removedSubscriptions = null, CancellationToken cancellationToken = default) =>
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
                WindowsServiceControl.SetStartMode("Wecsvc", before[0], null);
                if (before[1] == bool.FalseString) { StopService("Wecsvc", null, token); }
            }
            host.WriteRecord(CollectorRecord, null);
        });
        return plan;
    }
}

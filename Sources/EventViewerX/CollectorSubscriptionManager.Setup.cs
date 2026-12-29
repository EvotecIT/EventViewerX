namespace EventViewerX;

public static partial class CollectorSubscriptionManager {
    private const string CollectorRecord = "Collector";
    private const string AddressRecord = "CollectorAddress";

    /// <summary>Plans what this computer needs to collect events. The plan is empty when it is ready.</summary>
    public static EventForwardingPlan PlanCollectorSetup(CancellationToken cancellationToken = default) {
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
        plan.Add(configureWinRm
            ? "Set this computer up as a collector: start the collector service, turn on the Forwarded Events log, and let Windows Remote Management accept connections"
            : "Set this computer up as a collector: start the collector service and turn on the Forwarded Events log", token => {
                var host = new EventForwardingSourceHost(null);
                if (!host.ReadRecord().ContainsKey(CollectorRecord)) {
                    host.WriteRecord(CollectorRecord, $"{state.CollectorServiceStartMode};{state.CollectorServiceRunning};{state.ForwardedEventsEnabled}");
                }
                InitializeCollector(configureWinRm, token);
            });
        return plan;
    }

    private static void AllowAndRecord(string access, CancellationToken cancellationToken) {
        new EventForwardingSourceHost(null).WriteRecord(AddressRecord, access);
        AllowCollectorAddress(access, cancellationToken);
    }

    /// <summary>Plans creating a subscription on this computer. An existing one with another definition is replaced only when asked to.</summary>
    public static EventForwardingPlan PlanInstall(CollectorSubscriptionDefinition definition, bool replace = false, CancellationToken cancellationToken = default) {
        string name = definition.SubscriptionId.Trim();
        var plan = new EventForwardingPlan(name);
        bool exists = GetCollectorSubscriptionSnapshot(name) != null;
        if (exists) {
            if (CollectorSubscriptionXml.AreEquivalent(RunWecUtil(new[] { "gs", name, "/f:xml" }, cancellationToken), definition.ToXml())) { return plan; }
            if (!replace) {
                throw new InvalidOperationException($"A subscription named '{name}' exists already. Add computers with Add-EVXCollectorSource, or replace it with -Force.");
            }
        }
        plan.Add($"{(exists ? "Replace" : "Create")} the subscription", token => ApplyCollectorSubscription(definition, token));
        return plan;
    }

    /// <summary>Plans turning a subscription of this computer on or off.</summary>
    public static EventForwardingPlan PlanState(string name, bool enabled) {
        CollectorSubscriptionSnapshot current = Require(name);
        var plan = new EventForwardingPlan(current.SubscriptionName);
        if (current.IsEnabled != enabled) {
            plan.Add($"Turn the subscription {(enabled ? "on" : "off")}", _ => SetCollectorSubscriptionEnabled(current.SubscriptionName, enabled));
        }
        return plan;
    }

    /// <summary>Plans deleting a subscription of this computer.</summary>
    public static EventForwardingPlan PlanRemove(string name) {
        CollectorSubscriptionSnapshot current = Require(name);
        var plan = new EventForwardingPlan(current.SubscriptionName);
        plan.Add("Delete the subscription", token => RemoveCollectorSubscription(current.SubscriptionName, token));
        return plan;
    }

    private static CollectorSubscriptionSnapshot Require(string name) => GetCollectorSubscriptionSnapshot(name.Trim())
        ?? throw new ArgumentException($"There is no subscription named '{name.Trim()}' on this computer.", nameof(name));

    /// <summary>
    /// Plans how this computer stops being a collector. The plan is empty while it has subscriptions, and when it was a
    /// collector already before EventViewerX set it up. The connections of Windows Remote Management stay as they are.
    /// </summary>
    /// <param name="removedSubscriptions">Subscriptions that are going to be removed first.</param>
    /// <param name="cancellationToken">Cancels the inspection.</param>
    public static EventForwardingPlan PlanCollectorRemoval(IEnumerable<string>? removedSubscriptions = null, CancellationToken cancellationToken = default) {
        cancellationToken.ThrowIfCancellationRequested();
        var plan = new EventForwardingPlan(Environment.MachineName);
        var host = new EventForwardingSourceHost(null);
        var removed = new HashSet<string>(removedSubscriptions ?? Array.Empty<string>(), StringComparer.OrdinalIgnoreCase);
        IReadOnlyDictionary<string, string> records = host.ReadRecord();
        bool hasAddress = records.TryGetValue(AddressRecord, out string? address);
        if (!(records.TryGetValue(CollectorRecord, out string? record) || hasAddress) ||
            GetCollectorSubscriptionSnapshots().Any(item => !removed.Contains(item.SubscriptionName))) {
            return plan;
        }
        if (hasAddress) {
            plan.Add("Set the access rights of the address on which events arrive back", token => {
                SetAddressAccess(address!, null, token);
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
                SetServiceStartMode("Wecsvc", before[0], null, token);
                if (before[1] == bool.FalseString) { StopService("Wecsvc", null, token); }
            }
            host.WriteRecord(CollectorRecord, null);
        });
        return plan;
    }
}

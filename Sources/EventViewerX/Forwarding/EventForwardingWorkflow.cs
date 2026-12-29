using System.Xml.Linq;

namespace EventViewerX;

/// <summary>
/// The order of steps that PowerShell and evx share. The caller shows, confirms and applies each plan, and answers whether
/// to go on with that target.
/// </summary>
internal sealed class EventForwardingWorkflow {
    private readonly Func<string, Func<EventForwardingPlan>, bool> _run;
    private readonly Action<string> _warn;
    private readonly CancellationToken _token;
    private readonly IEventForwardingSourceHost _collector = new EventForwardingSourceHost(null);

    internal EventForwardingWorkflow(Func<string, Func<EventForwardingPlan>, bool> run, Action<string> warn, CancellationToken cancellationToken = default) {
        _run = run;
        _warn = warn;
        _token = cancellationToken;
    }

    internal bool Install(CollectorSubscriptionDefinition definition, IReadOnlyList<string> computers, IReadOnlyList<string> groups, bool force) {
        string name = definition.SubscriptionId.Trim();
        XDocument xml = XDocument.Parse(definition.ToXml());
        // A replaced subscription may have had other computers.
        CollectorSubscriptionSourceAccount[] previous = Array.Empty<CollectorSubscriptionSourceAccount>();
        if (force && !Check(name, () => {
                if (CollectorSubscriptionManager.GetCollectorSubscriptionSnapshot(name) != null) { previous = CollectorSubscriptionManager.ReadSources(Definition(name)).ToArray(); }
            })) { return false; }
        if (!_run(Environment.MachineName, () => CollectorSubscriptionManager.PlanCollectorSetup(_token)) ||
            !_run(name, () => CollectorSubscriptionManager.PlanInstall(definition, force, _token))) {
            return false;
        }
        Enable(computers, definition.SourceSubscriptionManagerValue!, EventForwardingCheck.LogsOf(xml));
        if (previous.Length > 0) {
            CollectorSubscriptionSourceAccount[] now = CollectorSubscriptionManager.ReadSources(xml).ToArray();
            CollectorSubscriptionSourceAccount[] Needed() => Others(name).Concat(now).ToArray();
            Undo(Known().Where(computer => computer.IsNeeded(previous) && !computer.IsNeeded(Needed())).ToArray(), Needed);
        }
        if (groups.Count > 0) { _warn(EventForwardingSetup.DescribeGroupPolicy(definition, groups)); }
        return true;
    }

    internal void Add(string name, IReadOnlyList<string> computers, string? collectorHostName, bool subscriptionOnly) {
        if (!_run(name, () => CollectorSubscriptionManager.PlanSourceChange(name, add: computers, cancellationToken: _token))) { return; }
        string? policy = null;
        IReadOnlyList<string> logs = Array.Empty<string>();
        if (subscriptionOnly || !Check(name, () => {
                XDocument xml = Definition(name);
                // This collector fetches the events itself, so there is nothing to set up on the computers.
                if (!CollectorSubscriptionManager.IsSourceInitiated(xml)) { return; }
                policy = EventForwardingSetup.GetPolicyValue(name, collectorHostName, _token);
                logs = EventForwardingCheck.LogsOf(xml);
            }) || policy == null) { return; }
        Enable(computers, policy, logs);
    }

    internal void Remove(string name, IReadOnlyList<string> computers, bool subscriptionOnly) {
        string[] listed = Array.Empty<string>();
        EventForwardingComputer[] known = Array.Empty<EventForwardingComputer>();
        var sids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!Check(name, () => {
                XDocument xml = Definition(name);
                listed = CollectorSubscriptionManager.FindListed(name, xml, computers, sids).ToArray();
                known = Known().Where(computer => sids.Values.Contains(computer.Sid)).ToArray();
            })) { return; }
        if (!subscriptionOnly) {
            // A computer whose settings could not be undone stays listed, so that the command can be repeated.
            string[] failed = Undo(known, () => Others(name));
            listed = listed.Where(computer => !(sids.TryGetValue(computer, out string? sid) && failed.Contains(sid))).ToArray();
        }
        if (listed.Length == 0) { return; }
        _run(name, () => EventForwardingPlan.Create(() => {
            // The accounts are known. Undoing has forgotten those of computers that were deleted in the domain.
            EventForwardingPlan plan = CollectorSubscriptionManager.PlanSourceChange(name, null, listed,
                static value => CollectorSubscriptionManager.GetCollectorSubscriptionSnapshot(value), CollectorSubscriptionManager.RunCollectorUtility, computer => sids[computer], _token);
            if (subscriptionOnly) {
                // Its settings were left on purpose, so nothing later may undo them.
                CollectorSubscriptionSourceAccount[] others = Others(name);
                foreach (EventForwardingComputer computer in known.Where(computer => !computer.IsNeeded(others))) {
                    plan.AddNote(() => EventForwardingComputer.Forget(_collector, computer.Sid));
                }
            }
            return plan;
        }));
    }

    internal void Uninstall(string name, bool force) {
        bool exists = false, created = false;
        EventForwardingComputer[] known = Array.Empty<EventForwardingComputer>();
        CollectorSubscriptionSourceAccount[] own = Array.Empty<CollectorSubscriptionSourceAccount>();
        if (!Check(name, () => {
                exists = CollectorSubscriptionManager.GetCollectorSubscriptionSnapshot(name) != null;
                created = exists && CollectorSubscriptionManager.WasCreatedHere(name);
                CollectorSubscriptionSourceAccount[] others = Others(name);
                if (exists) { own = CollectorSubscriptionManager.ReadSources(Definition(name)).ToArray(); }
                // Computers that an earlier attempt or another subscription left behind are finished here too.
                known = Known().Where(computer => computer.IsNeeded(own.Where(static account => !account.IsGroup)) || !computer.IsNeeded(others)).ToArray();
                if (!exists && known.Length == 0 && !CollectorSubscriptionManager.PlanCollectorRemoval(cancellationToken: _token).HasChanges) {
                    throw new ArgumentException($"There is no subscription named '{name}' on this computer.", nameof(name));
                }
            })) { return; }

        string[] failed = Undo(known, () => Others(name));
        if (exists) {
            if (!created && !force) {
                _warn($"The subscription '{name}' stays, because this command did not create it, or it reads other events now. Use Force to remove it, or Remove-EVXCollectorSubscription.");
                return;
            }
            // A computer that is left from another subscription must not keep this one.
            string names = string.Join(", ", known.Where(computer => failed.Contains(computer.Sid) && computer.IsNeeded(own)).Select(static computer => computer.Name));
            if (names.Length > 0 && !force) {
                _warn($"The subscription '{name}' stays, because {names} could not be changed. Run the command again when that is solved, or use Force to remove it anyway.");
                return;
            }
            if (!_run(name, () => EventForwardingPlan.Create(() => {
                    if (!force && !CollectorSubscriptionManager.WasCreatedHere(name)) { throw new InvalidOperationException("Someone else has just changed the subscription, so it stays. Run the command again."); }
                    return CollectorSubscriptionManager.PlanRemove(name);
                }))) { return; }
        }
        _run(Environment.MachineName, () => {
            EventForwardingPlan plan = CollectorSubscriptionManager.PlanCollectorRemoval(new[] { name }, _token);
            plan.IsSilent = !plan.HasChanges;
            return plan;
        });
    }

    private void Enable(IEnumerable<string> computers, string policy, IReadOnlyList<string> logs) {
        string collector = EventForwardingSourceManager.CollectorOf(policy)!;
        foreach (string computer in computers) {
            _run(computer, () => EventForwardingPlan.Create(() => {
                EventForwardingPlan plan = EventForwardingSourceManager.PlanSubscriptionSource(computer, policy, logs, _token);
                if (plan.HasChanges) {
                    string sid = CollectorSubscriptionManager.ResolveSourceSid(computer);
                    plan.AddNote(() => EventForwardingComputer.Remember(_collector, computer, sid, collector), first: true);
                }
                return plan;
            }));
        }
    }

    /// <summary>Undoes what was set up on the computers that nobody needs any more. Returns those that failed.</summary>
    private string[] Undo(IReadOnlyList<EventForwardingComputer> computers, Func<IReadOnlyList<CollectorSubscriptionSourceAccount>> others) {
        var failed = new List<string>();
        IReadOnlyList<CollectorSubscriptionSourceAccount> now = computers.Count == 0 ? Array.Empty<CollectorSubscriptionSourceAccount>() : others();
        foreach (EventForwardingComputer computer in computers) {
            if (computer.IsNeeded(now)) {
                _warn($"{computer.Name} may still send events for another subscription, so its settings stay until that one is gone.");
            } else if (!_run(computer.Name, () => EventForwardingPlan.Create(() => {
                           // Someone may have added the computer to another subscription since the question was asked.
                           if (computer.IsNeeded(others())) { throw new InvalidOperationException("Another subscription needs this computer now, so its settings stay. Run the command again."); }
                           IReadOnlyList<string> collectors = Known().FirstOrDefault(item => item.Sid == computer.Sid)?.Collectors ?? computer.Collectors;
                           EventForwardingPlan plan = EventForwardingSourceManager.PlanUndo(computer.Name, collectors, _token);
                           plan.AddNote(() => EventForwardingComputer.Forget(_collector, computer.Sid));
                           return plan;
                       }))) {
                failed.Add(computer.Sid);
            }
        }
        return failed.ToArray();
    }

    /// <summary>Reads something that the next steps need, and reports a failure like that of any other step.</summary>
    private bool Check(string target, Action read) => _run(target, () => {
        read();
        return new EventForwardingPlan(target) { IsSilent = true };
    });

    private XDocument Definition(string name) => CollectorSubscriptionManager.ReadXml(name, CollectorSubscriptionManager.RunCollectorUtility, _token);

    private IReadOnlyList<EventForwardingComputer> Known() => EventForwardingComputer.Read(_collector.ReadRecord());

    private CollectorSubscriptionSourceAccount[] Others(string name) => CollectorSubscriptionManager.GetCollectorSubscriptionSnapshots()
        .Where(item => !string.Equals(item.SubscriptionName, name, StringComparison.OrdinalIgnoreCase))
        .SelectMany(item => CollectorSubscriptionManager.ReadSources(Definition(item.SubscriptionName))).ToArray();
}

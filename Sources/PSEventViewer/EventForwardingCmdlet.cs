namespace PSEventViewer;

/// <summary>Shows and applies forwarding changes the same way in every command.</summary>
public abstract class EventForwardingCmdlet : PSCmdlet, IDisposable {
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Canceled when the pipeline stops.</summary>
    protected CancellationToken StopToken => _stopping.Token;

    /// <inheritdoc />
    protected override void StopProcessing() => _stopping.Cancel();

    /// <inheritdoc />
    public void Dispose() {
        _stopping.Dispose();
        GC.SuppressFinalize(this);
    }

    /// <summary>Asks for confirmation, applies a plan and reports a failure for its target only.</summary>
    internal bool TryRun(string target, Func<EventForwardingPlan> create, bool write = true) {
        try {
            EventForwardingPlan plan = create();
            if (plan.HasChanges) {
                if (!ShouldProcess(plan.Target, string.Join("; ", plan.Changes))) { return false; }
                WriteVerbose($"{plan.Target}: {string.Join("; ", plan.Changes)}");
                plan.Apply(StopToken);
            }
            if (write) { WriteObject(new EventForwardingChange(plan)); }
            return true;
        } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
            WriteError(EventLogCommandTargets.Error(exception, "EVXEventForwardingFailed", target, EventLogTarget.IsLocalMachine(target) ? null : target));
            return false;
        }
    }

    internal static string[] Trim(string[]? values) => (values ?? Array.Empty<string>())
        .Select(static value => value?.Trim() ?? string.Empty).Where(static value => value.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Sets up the computers of a subscription.</summary>
    internal void EnableSources(IEnumerable<string> computers, string collector, IReadOnlyList<string> logs, bool write) {
        string policy = CollectorSourcePolicy.BuildSubscriptionManagerValue(collector);
        foreach (string computer in computers) {
            TryRun(computer, () => EventForwardingSourceManager.PlanEnable(computer, policy, logs, StopToken), write);
        }
    }

    /// <summary>Stops computers from sending to this collector, unless another subscription still needs them.</summary>
    internal void DisableSources(IEnumerable<string> computers, string subscription, bool write) {
        IReadOnlyList<string> needed = EventForwardingSetup.FindStillNeeded(subscription, computers, StopToken);
        foreach (string computer in computers) {
            if (needed.Contains(computer)) {
                WriteWarning($"{computer} still sends events for another subscription, so its settings stay.");
                continue;
            }
            TryRun(computer, () => EventForwardingSourceManager.PlanDisable(computer, EventLogTarget.LocalMachineName, StopToken), write);
        }
    }
}

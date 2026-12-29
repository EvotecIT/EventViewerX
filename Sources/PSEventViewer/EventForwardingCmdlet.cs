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

    /// <summary>Whether only the changes are shown.</summary>
    protected bool IsWhatIf => MyInvocation.BoundParameters.TryGetValue("WhatIf", out object? value) && value is SwitchParameter { IsPresent: true } ||
                               SessionState.PSVariable.GetValue("WhatIfPreference") is true or SwitchParameter { IsPresent: true };

    /// <summary>
    /// Asks for confirmation, applies a plan and reports a failure for its target only. Returns whether to go on: false
    /// after a failure or a declined confirmation, true for a preview.
    /// </summary>
    internal bool TryRun(string target, Func<EventForwardingPlan> create, bool write = true) {
        try {
            EventForwardingPlan plan = create();
            if (plan.HasChanges) {
                if (!ShouldProcess(plan.Target, string.Join("; ", plan.Changes))) { return IsWhatIf; }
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
    internal void EnableSources(IEnumerable<string> computers, string policy, IReadOnlyList<string> logs, bool write) {
        foreach (string computer in computers) {
            TryRun(computer, () => EventForwardingSourceManager.PlanEnable(computer, policy, logs, StopToken), write);
        }
    }

    /// <summary>
    /// Stops computers from sending to this collector, unless another subscription still needs them. Returns those that
    /// need nothing more.
    /// </summary>
    internal string[] DisableSources(IEnumerable<string> computers, string subscription, bool write) {
        IReadOnlyList<string> needed = EventForwardingSetup.FindStillNeeded(subscription, computers, StopToken);
        IReadOnlyList<string> collectors = CollectorSubscriptionManager.GetCollectorHostNames(subscription);
        var done = new List<string>();
        foreach (string computer in computers) {
            if (needed.Contains(computer)) {
                WriteWarning($"{computer} still sends events for another subscription, so its settings stay.");
                done.Add(computer);
                continue;
            }
            if (TryRun(computer, () => EventForwardingSourceManager.PlanUndo(computer, collectors, StopToken), write)) { done.Add(computer); }
        }
        return done.ToArray();
    }
}

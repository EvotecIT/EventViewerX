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
    protected bool IsWhatIf => MyInvocation.BoundParameters.TryGetValue("WhatIf", out object? value)
        ? value is SwitchParameter { IsPresent: true }
        : SessionState.PSVariable.GetValue("WhatIfPreference") is true or SwitchParameter { IsPresent: true };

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
            }
            // Without a change there may still be a note to update.
            if (!IsWhatIf) { plan.Apply(StopToken); }
            if (write && !plan.IsSilent) { WriteObject(new EventForwardingChange(plan)); }
            return true;
        } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
            WriteError(EventLogCommandTargets.Error(exception, "EVXEventForwardingFailed", target, EventLogTarget.IsLocalMachine(target) ? null : target));
            return false;
        }
    }

    internal static string[] Trim(string[]? values) => (values ?? Array.Empty<string>())
        .Select(static value => value?.Trim() ?? string.Empty).Where(static value => value.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>Creates the steps that PowerShell and evx share.</summary>
    /// <param name="write">Whether each change is written to the pipeline.</param>
    internal EventForwardingWorkflow Workflow(bool write = true) => new((target, create) => TryRun(target, create, write), WriteWarning, StopToken);
}

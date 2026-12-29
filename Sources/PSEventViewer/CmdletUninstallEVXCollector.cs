namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Removes a subscription and everything that was set up for it.</para>
/// <para type="description">The computers stop sending events to this collector, the subscription is deleted, and with the last subscription this computer stops being a collector. Only changes that EventViewerX made are undone. Events that were already collected stay in the log.</para>
/// </summary>
/// <example>
///   <summary>See what would be removed</summary>
///   <code>Uninstall-EVXCollector -Name DomainControllers -WhatIf</code>
/// </example>
/// <example>
///   <summary>Remove a subscription and its settings on every computer</summary>
///   <code>Uninstall-EVXCollector -Name DomainControllers</code>
/// </example>
[Cmdlet(VerbsLifecycle.Uninstall, "EVXCollector", SupportsShouldProcess = true, ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletUninstallEVXCollector : EventForwardingCmdlet {
    /// <summary>Name of the subscription.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string name in EventLogCommandTargets.Names(Name, nameof(Name))) {
            string[] computers = Array.Empty<string>();
            if (!TryRun(name, () => {
                    computers = CollectorSubscriptionManager.GetSources(name, StopToken).Where(static source => !source.IsGroup).Select(static source => source.Name).ToArray();
                    return new EventForwardingPlan(name);
                }, write: false)) { continue; }
            DisableSources(computers, name, write: true);
            TryRun(name, () => CollectorSubscriptionManager.PlanRemove(name));
            TryRun(Environment.MachineName, () => CollectorSubscriptionManager.PlanCollectorRemoval(new[] { name }, StopToken), write: false);
        }
    }
}

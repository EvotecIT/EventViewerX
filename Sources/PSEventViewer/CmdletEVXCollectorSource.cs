namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Adds computers to a subscription of this collector.</para>
/// <para type="description">Allows the computers to send events and sets them up. The other computers of the subscription stay as they are.</para>
/// </summary>
/// <example>
///   <summary>Add a domain controller</summary>
///   <code>Add-EVXCollectorSource -Name DomainControllers -SourceComputer DC03</code>
/// </example>
[Cmdlet(VerbsCommon.Add, "EVXCollectorSource", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletAddEVXCollectorSource : EventForwardingCmdlet {
    /// <summary>Name of the subscription.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Mandatory = true, Position = 0)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string Name { get; set; } = string.Empty;

    /// <summary>Computers to add.</summary>
    [Alias("ComputerName", "MachineName")]
    [Parameter(Mandatory = true, Position = 1, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public string[] SourceComputer { get; set; } = Array.Empty<string>();

    /// <summary>Name under which the computers reach this collector. Without it, the one that the subscription was set up with.</summary>
    [Parameter]
    public string? CollectorHostName { get; set; }

    /// <summary>Changes only the subscription. Use it when a group policy sets the computers up.</summary>
    [Parameter]
    public SwitchParameter SubscriptionOnly { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        string[] computers = EventLogCommandTargets.Names(SourceComputer, nameof(SourceComputer));
        if (!TryRun(Name, () => CollectorSubscriptionManager.PlanSourceChange(Name, add: computers, collectorHostName: CollectorHostName, cancellationToken: StopToken)) || SubscriptionOnly) { return; }
        EnableSources(computers, EventForwardingSetup.GetPolicyValue(Name, CollectorHostName, StopToken), EventForwardingSetup.GetLogs(Name, StopToken), write: true);
    }
}

/// <summary>
/// <para type="synopsis">Removes computers from a subscription of this collector.</para>
/// <para type="description">The computers may no longer send events for it, and their settings are undone unless another subscription of this collector needs them. A computer that can not be reached stays in the subscription, so that the command can be repeated.</para>
/// </summary>
/// <example>
///   <summary>Remove a retired domain controller</summary>
///   <code>Remove-EVXCollectorSource -Name DomainControllers -SourceComputer DC01</code>
/// </example>
[Cmdlet(VerbsCommon.Remove, "EVXCollectorSource", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletRemoveEVXCollectorSource : EventForwardingCmdlet {
    /// <summary>Name of the subscription.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Mandatory = true, Position = 0)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string Name { get; set; } = string.Empty;

    /// <summary>Computers to remove.</summary>
    [Alias("ComputerName", "MachineName")]
    [Parameter(Mandatory = true, Position = 1, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    public string[] SourceComputer { get; set; } = Array.Empty<string>();

    /// <summary>Changes only the subscription. Use it for computers that are gone, or that a group policy sets up. When the account of a computer was deleted too, give its security identifier, which Test-EVXCollector shows.</summary>
    [Parameter]
    public SwitchParameter SubscriptionOnly { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        string[] computers = EventLogCommandTargets.Names(SourceComputer, nameof(SourceComputer));
        if (!SubscriptionOnly) {
            // Nothing is changed on a computer that the subscription does not list.
            if (!TryRun(Name, () => {
                    CollectorSubscriptionManager.PlanSourceChange(Name, remove: computers, cancellationToken: StopToken);
                    return new EventForwardingPlan(Name);
                }, write: false)) { return; }
            computers = DisableSources(computers, Name, write: true);
            if (computers.Length == 0) { return; }
        }
        TryRun(Name, () => CollectorSubscriptionManager.PlanSourceChange(Name, remove: computers, cancellationToken: StopToken));
    }
}

namespace PSEventViewer;

/// <summary>Names of the subscriptions of this collector.</summary>
internal sealed class SubscriptionNameCompleter : NameCompleter {
    protected override IEnumerable<string> GetNames() => CollectorSubscriptionManager.GetCollectorSubscriptionSnapshots().Select(static item => item.SubscriptionName);
}

/// <summary>
/// <para type="synopsis">Turns subscriptions of this collector on.</para>
/// </summary>
/// <example>
///   <summary>Collect events again</summary>
///   <code>Enable-EVXCollectorSubscription -Name DomainControllers</code>
/// </example>
[Cmdlet(VerbsLifecycle.Enable, "EVXCollectorSubscription", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletEnableEVXCollectorSubscription : EventForwardingCmdlet {
    /// <summary>Names of the subscriptions.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string name in EventLogCommandTargets.Names(Name, nameof(Name))) { TryRun(name, () => CollectorSubscriptionManager.PlanState(name, enabled: true)); }
    }
}

/// <summary>
/// <para type="synopsis">Turns subscriptions of this collector off without deleting them.</para>
/// </summary>
/// <example>
///   <summary>Stop collecting for a while</summary>
///   <code>Disable-EVXCollectorSubscription -Name DomainControllers</code>
/// </example>
[Cmdlet(VerbsLifecycle.Disable, "EVXCollectorSubscription", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletDisableEVXCollectorSubscription : EventForwardingCmdlet {
    /// <summary>Names of the subscriptions.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string name in EventLogCommandTargets.Names(Name, nameof(Name))) { TryRun(name, () => CollectorSubscriptionManager.PlanState(name, enabled: false)); }
    }
}

/// <summary>
/// <para type="synopsis">Deletes subscriptions of this collector.</para>
/// <para type="description">Changes only the collector. Uninstall-EVXCollector also undoes the settings of the computers that send events.</para>
/// </summary>
/// <example>
///   <summary>Delete a subscription</summary>
///   <code>Remove-EVXCollectorSubscription -Name DomainControllers</code>
/// </example>
[Cmdlet(VerbsCommon.Remove, "EVXCollectorSubscription", SupportsShouldProcess = true, ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletRemoveEVXCollectorSubscription : EventForwardingCmdlet {
    /// <summary>Names of the subscriptions.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string name in EventLogCommandTargets.Names(Name, nameof(Name))) { TryRun(name, () => CollectorSubscriptionManager.PlanRemove(name)); }
    }
}

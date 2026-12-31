namespace PSEventViewer;

/// <summary>Names of the subscriptions of this collector.</summary>
internal sealed class SubscriptionNameCompleter : NameCompleter {
    protected override IEnumerable<string> GetNames() => CollectorSubscriptionManager.GetCollectorSubscriptionSnapshots().Select(static item => item.SubscriptionName);
}

/// <summary>Turns subscriptions of this collector on.</summary>
/// <para>The computers of the subscription send their events again, with the settings that the subscription had before.</para>
/// <example>
///   <summary>Collect events again</summary>
///   <code>Enable-EVXCollectorSubscription -Name DomainControllers</code>
///   <para>The computers of the subscription send events again.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md">Get-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md">New-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md">Set-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md">Disable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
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

/// <summary>Turns subscriptions of this collector off without deleting them.</summary>
/// <para>The subscription and its computers stay configured. Enable-EVXCollectorSubscription turns it on again.</para>
/// <example>
///   <summary>Stop collecting for a while</summary>
///   <code>Disable-EVXCollectorSubscription -Name DomainControllers</code>
///   <para>Keeps the subscription, so it can be turned on again.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md">Get-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md">New-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md">Set-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md">Enable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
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

/// <summary>Deletes subscriptions of this collector.</summary>
/// <para>Changes only the collector. Uninstall-EVXCollector also undoes the settings of the computers that send events.</para>
/// <example>
///   <summary>Delete a subscription</summary>
///   <code>Remove-EVXCollectorSubscription -Name DomainControllers</code>
///   <para>Changes only the collector. Events that arrived stay in the log.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSubscription.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md">Get-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md">New-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md">Set-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md">Enable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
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

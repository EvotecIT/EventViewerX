namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Removes a subscription and everything that was set up for it.</para>
/// <para type="description">The computers stop sending events to this collector, the subscription is deleted, and with the last subscription this computer stops being a collector. Only changes that Install-EVXCollector and Add-EVXCollectorSource made are undone. A subscription that existed before stays, unless Install-EVXCollector -Force replaced it, and a computer that was set up with Enable-EVXForwarding needs Disable-EVXForwarding. Events that were already collected stay in the log, and Windows Remote Management keeps accepting connections on the collector.</para>
/// <para type="description">When the settings of a computer have to be undone and it can not be reached, the subscription stays, so that the command can be repeated.</para>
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

    /// <summary>Removes the subscription even when a computer can not be reached, or when Install-EVXCollector did not create it or its query was changed. The collector remembers such a computer, and the next uninstall tries again.</summary>
    [Parameter]
    public SwitchParameter Force { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string name in EventLogCommandTargets.Names(Name, nameof(Name))) { Workflow().Uninstall(name, Force.IsPresent); }
    }
}

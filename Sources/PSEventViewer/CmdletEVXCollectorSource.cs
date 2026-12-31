namespace PSEventViewer;

/// <summary>Adds computers to a subscription of this collector.</summary>
/// <para>Allows the computers to send events and sets them up. Windows Remote Management restarts on them, which closes open remote sessions. The other computers of the subscription stay as they are.</para>
/// <example>
///   <summary>Add a domain controller</summary>
///   <code>Add-EVXCollectorSource -Name DomainControllers -SourceComputer DC03</code>
///   <para>Sets DC03 up and lets it send events. The subscription must exist already.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md">Install-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md">Uninstall-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md">Test-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md">Remove-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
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
        Workflow().Add(Name, computers, CollectorHostName, SubscriptionOnly.IsPresent);
    }
}

/// <summary>Removes computers from a subscription of this collector.</summary>
/// <para>The computers may no longer send events for it, and their settings are undone unless another subscription of this collector needs them. A computer whose settings have to be undone, but that can not be reached, stays in the subscription, so that the command can be repeated.</para>
/// <example>
///   <summary>Remove a retired domain controller</summary>
///   <code>Remove-EVXCollectorSource -Name DomainControllers -SourceComputer DC01</code>
///   <para>DC01 no longer sends events for this subscription. It keeps sending those that another subscription needs. The other computers are not touched.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md">Install-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md">Uninstall-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md">Test-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md">Add-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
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

    /// <summary>Changes only the subscription. Use it for computers that are gone, or that a group policy sets up. When the account of a computer was deleted too, use the name that Test-EVXCollector shows. That is its security identifier when the computer was not set up from here.</summary>
    [Parameter]
    public SwitchParameter SubscriptionOnly { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        string[] computers = EventLogCommandTargets.Names(SourceComputer, nameof(SourceComputer));
        Workflow().Remove(Name, computers, SubscriptionOnly.IsPresent);
    }
}

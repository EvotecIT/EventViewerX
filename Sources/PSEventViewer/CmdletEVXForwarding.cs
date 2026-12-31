namespace PSEventViewer;

/// <summary>Sets computers up to send their events to a collector.</summary>
/// <para>Adds the collector to the event forwarding settings, starts Windows Remote Management, and lets the forwarding service read the given logs. On other computers, a new or changed collector setting restarts Windows Remote Management, which closes open remote sessions. Works on this computer and, through the Remote Registry service, on others. A group policy that sets the same list replaces it at the next refresh.</para>
/// <example>
///   <summary>Send events of this computer to a collector</summary>
///   <code>Enable-EVXForwarding -Collector wec01.contoso.com</code>
///   <para>The collector also has to accept this computer; Add-EVXCollectorSource on the collector does both.</para>
/// </example>
/// <example>
///   <summary>Set up two domain controllers, including the Security log</summary>
///   <code>Enable-EVXForwarding -ComputerName DC01,DC02 -Collector wec01.contoso.com -LogName Security</code>
///   <para>The Security log usually needs a permission for the forwarding service, which -LogName sets.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXForwarding.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md">Install-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md">Uninstall-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md">Test-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md">Add-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
[Cmdlet(VerbsLifecycle.Enable, "EVXForwarding", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletEnableEVXForwarding : EventForwardingCmdlet {
    /// <summary>Full name of the collector.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [ValidateNotNullOrEmpty]
    public string Collector { get; set; } = string.Empty;

    /// <summary>Computers to set up. Without them, this one.</summary>
    [Alias("MachineName", "ServerName")]
    [Parameter(Position = 1, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string[] ComputerName { get; set; } = { Environment.MachineName };

    /// <summary>Logs that the forwarding service must be able to read. The Security log usually needs this.</summary>
    [Parameter]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string[] LogName { get; set; } = { "Security" };

    /// <summary>How events are sent: HTTP, which Windows encrypts inside a domain, or HTTPS, which needs a certificate on the collector.</summary>
    [Parameter]
    [ValidateSet("HTTP", "HTTPS", IgnoreCase = true)]
    public string TransportName { get; set; } = "HTTP";

    /// <summary>Port of the collector. 0 is the usual one.</summary>
    [Parameter]
    [ValidateRange(0, ushort.MaxValue)]
    public int TransportPort { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() =>
        Enable(CollectorSourcePolicy.BuildSubscriptionManagerValue(Collector, TransportName, TransportPort), Trim(LogName));

    private void Enable(string policy, IReadOnlyList<string> logs) {
        foreach (string computer in Trim(ComputerName)) { TryRun(computer, () => EventForwardingSourceManager.PlanEnable(computer, policy, logs, StopToken)); }
    }
}

/// <summary>Stops computers from sending their events to a collector.</summary>
/// <para>Removes the collector from the event forwarding settings. When no collector is left, the changes that Enable-EVXForwarding made to the service and to log permissions are undone too.</para>
/// <example>
///   <summary>Stop sending events of two computers to one collector</summary>
///   <code>Disable-EVXForwarding -ComputerName DC01,DC02 -Collector wec01.contoso.com</code>
///   <para>Other collectors of the two computers stay as they are.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXForwarding.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md">Install-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md">Uninstall-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md">Test-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md">Add-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
[Cmdlet(VerbsLifecycle.Disable, "EVXForwarding", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardingChange))]
public sealed class CmdletDisableEVXForwarding : EventForwardingCmdlet {
    /// <summary>The collector. Without it, the computer stops sending to all collectors.</summary>
    [Parameter(Position = 0)]
    [ValidateNotNullOrEmpty]
    public string? Collector { get; set; }

    /// <summary>Computers to change. Without them, this one.</summary>
    [Alias("MachineName", "ServerName")]
    [Parameter(Position = 1, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string[] ComputerName { get; set; } = { Environment.MachineName };

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string computer in Trim(ComputerName)) {
            TryRun(computer, () => EventForwardingSourceManager.PlanDisable(computer, Collector, StopToken));
        }
    }
}

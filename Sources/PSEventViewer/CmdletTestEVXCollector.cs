namespace PSEventViewer;

/// <summary>Checks whether computers send their events to this collector, and says what is wrong when they do not.</summary>
/// <para>Returns a row for each computer of the subscription, with its last event, its events per hour, the problem and what to do about it. On a busy collector, the newest 50,000 events are projected to an hour, and a computer that is not among them has no numbers. The collector has its own row when it has a problem, or when its log keeps events for less than a day. Get-EVXForwarding shows the same from the side of the computers. Nothing is changed.</para>
/// <example>
///   <summary>Check all subscriptions</summary>
///   <code>Test-EVXCollector</code>
///   <para>Returns a row for each computer of every subscription.</para>
/// </example>
/// <example>
///   <summary>Show only computers with a problem</summary>
///   <code>Test-EVXCollector -Name DomainControllers | Where-Object State -ne Working | Format-List</code>
///   <para>Shows the problem and the advice for each computer that does not deliver.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md">Install-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md">Uninstall-EVXCollector</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md">Add-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md">Remove-EVXCollectorSource</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXCollector")]
[OutputType(typeof(EventForwardingCheckResult))]
public sealed class CmdletTestEVXCollector : EventForwardingCmdlet {
    /// <summary>Names of the subscriptions. Without them, all are checked.</summary>
    [Alias("SubscriptionName")]
    [Parameter(Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(SubscriptionNameCompleter))]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        string[] names = Trim(Name);
        if (names.Length == 0) { names = CollectorSubscriptionManager.GetCollectorSubscriptionSnapshots().Select(static item => item.SubscriptionName).ToArray(); }
        if (names.Length == 0) { WriteWarning("This computer has no subscriptions. Create one with Install-EVXCollector."); }
        foreach (string name in names) {
            try {
                WriteObject(EventForwardingCheck.Run(name, StopToken), enumerateCollection: true);
            } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                WriteError(EventLogCommandTargets.Error(exception, "EVXCollectorCheckFailed", name, null));
            }
        }
    }
}

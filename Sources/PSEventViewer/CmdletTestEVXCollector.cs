namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Checks whether computers send their events to this collector, and says what is wrong when they do not.</para>
/// <para type="description">Returns a row for each computer of the subscription, with its last event, its events per hour, the problem and what to do about it. On a busy collector, the newest 50,000 events are projected to an hour, and a computer that is not among them has no numbers. The collector has its own row when it has a problem, or when its log keeps events for less than a day. Get-EVXForwarding shows the same from the side of the computers. Nothing is changed.</para>
/// </summary>
/// <example>
///   <summary>Check all subscriptions</summary>
///   <code>Test-EVXCollector</code>
/// </example>
/// <example>
///   <summary>Show only computers with a problem</summary>
///   <code>Test-EVXCollector -Name DomainControllers | Where-Object State -ne Working | Format-List</code>
/// </example>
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

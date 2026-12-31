namespace PSEventViewer;

/// <summary>Creates or changes an event subscription on this collector, or turns it on or off.</summary>
/// <para>Applies a definition from New-EVXCollectorSubscription and reads it back to check it. When applying fails, the previous state is put back, and the command says so if that did not work either.</para>
/// <example>
///   <summary>Disable a subscription on the current collector</summary>
///   <code>Set-EVXCollectorSubscription -Name 'Domain Controllers' -Enabled $false</code>
///   <para>Returns the state before and after.</para>
/// </example>
/// <example>
///   <summary>Create or update a subscription</summary>
///   <code>New-EVXCollectorSubscription -Name FailedLogons -SourceComputer DC01,DC02 -LogName Security -EventId 4625 | Set-EVXCollectorSubscription</code>
///   <para>Applies the definition, and puts the previous state back when that fails.</para>
/// </example>
/// <example>
///   <summary>Remove a collector subscription</summary>
///   <code>Set-EVXCollectorSubscription -Name FailedLogons -Remove</code>
///   <para>Deletes the local subscription through the inbox collector utility and verifies that it is absent.</para>
/// </example>
/// <example>
///   <summary>Initialize the collector while applying a definition</summary>
///   <code>$definition | Set-EVXCollectorSubscription -InitializeCollector -Confirm:$false</code>
///   <para>Runs the inbox collector quick configuration, verifies readiness, and then transactionally applies the definition.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md">Get-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md">New-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md">Enable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md">Disable-EVXCollectorSubscription</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md#windows-event-collector">Event forwarding guide</seealso>
[Cmdlet(
    VerbsCommon.Set,
    "EVXCollectorSubscription",
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.High)]
[OutputType(
    typeof(CollectorSubscriptionUpdateResult),
    typeof(CollectorSubscriptionRemovalResult),
    typeof(CollectorSubscriptionSnapshot),
    typeof(CollectorReadinessStatus))]
public sealed class CmdletSetEVXCollectorSubscription :
    PSCmdlet {
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Exact local collector subscription name.</summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Enabled")]
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Remove")]
    [Alias("SubscriptionName")]
    public string Name { get; set; } =
        null!;

    /// <summary>Desired enabled state.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Enabled")]
    public bool Enabled { get; set; }

    /// <summary>Removes the named local collector subscription.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Remove")]
    public SwitchParameter Remove { get; set; }

    /// <summary>Definition from New-EVXCollectorSubscription.</summary>
    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "Definition")]
    public CollectorSubscriptionDefinition? Definition { get; set; }

    /// <summary>Runs the inbox WinRM and Windows Event Collector quick configuration and verifies readiness.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Initialize")]
    [Parameter(ParameterSetName = "Definition")]
    public SwitchParameter InitializeCollector { get; set; }

    /// <summary>Skips WinRM quick configuration when initializing an already managed WinRM host.</summary>
    [Parameter(ParameterSetName = "Initialize")]
    [Parameter(ParameterSetName = "Definition")]
    public SwitchParameter SkipWinRmQuickConfig { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        if (ParameterSetName == "Initialize") {
            if (!ShouldProcess(Environment.MachineName, "Initialize Windows Event Collector and verify readiness")) {
                return;
            }
            WriteObject(CollectorSubscriptionManager.InitializeCollector(
                configureWinRm: !SkipWinRmQuickConfig.IsPresent,
                cancellationToken: _stopping.Token));
            return;
        }
        if (ParameterSetName == "Definition") {
            string subscriptionName = Definition!.SubscriptionId.Trim();
            if (!ShouldProcess(subscriptionName, "Create or update Windows Event Collector subscription")) {
                return;
            }
            if (InitializeCollector.IsPresent) {
                WriteObject(CollectorSubscriptionManager.InitializeCollector(
                    configureWinRm: !SkipWinRmQuickConfig.IsPresent,
                    cancellationToken: _stopping.Token));
            }
            WriteObject(
                CollectorSubscriptionManager.ApplyCollectorSubscription(
                    Definition,
                    _stopping.Token));
            return;
        }

        string name = Name.Trim();
        if (name.Length == 0) {
            throw new PSArgumentException(
                "Name cannot be empty.",
                nameof(Name));
        }
        if (ParameterSetName == "Remove") {
            if (!ShouldProcess(
                    name,
                    "Remove Windows Event Collector subscription")) {
                return;
            }
            WriteObject(
                CollectorSubscriptionManager
                    .RemoveCollectorSubscription(
                        name,
                        _stopping.Token));
            return;
        }
        if (!ShouldProcess(
                name,
                $"Set Windows Event Collector subscription Enabled={Enabled}")) {
            return;
        }
        WriteObject(
            CollectorSubscriptionManager
                .SetCollectorSubscriptionEnabled(
                    name,
                    Enabled));
    }

    /// <summary>Cancels an in-flight collector utility process when the pipeline stops.</summary>
    protected override void StopProcessing() {
        _stopping.Cancel();
    }
}

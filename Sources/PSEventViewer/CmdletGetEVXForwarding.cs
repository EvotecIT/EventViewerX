namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Shows where computers send their events, and whether that works.</para>
/// <para type="description">Returns a row for each collector of a computer, with the subscriptions that the computer received, the problem and what to do about it. A computer that sends to no collector has the state NotSetUp. The computers themselves are asked, so this works without access to the collector. Windows notes only failures, so Working means that a subscription arrived and no failure followed. Use Test-EVXCollector on the collector to see what has arrived there. Nothing is changed.</para>
/// </summary>
/// <example>
///   <summary>Where does this computer send its events?</summary>
///   <code>Get-EVXForwarding</code>
/// </example>
/// <example>
///   <summary>Find domain controllers that send nothing, or have a problem</summary>
///   <code>Get-ADDomainController -Filter * | ForEach-Object HostName | Get-EVXForwarding | Where-Object State -ne Working</code>
/// </example>
[Cmdlet(VerbsCommon.Get, "EVXForwarding")]
[OutputType(typeof(EventForwardingOverviewResult))]
public sealed class CmdletGetEVXForwarding : EventForwardingCmdlet {
    private readonly List<string> _computers = new();

    /// <summary>Computers to look at. Without them, this one. They are read side by side.</summary>
    [Alias("MachineName", "ServerName")]
    [Parameter(Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string[] ComputerName { get; set; } = { Environment.MachineName };

    /// <inheritdoc />
    protected override void ProcessRecord() => _computers.AddRange(Trim(ComputerName));

    /// <inheritdoc />
    protected override void EndProcessing() {
        if (_computers.Count > 0) { WriteObject(EventForwardingOverview.Run(_computers, StopToken), enumerateCollection: true); }
    }
}

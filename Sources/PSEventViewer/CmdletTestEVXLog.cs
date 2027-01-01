namespace PSEventViewer;

/// <summary>Checks whether an event log can be read, and how current it is.</summary>
/// <para>Reads the newest matching event without its details, within a fixed time, and can return the settings of the log too. Use it to test remote access and permissions before a large query.</para>
/// <example>
///   <summary>Probe the local System log</summary>
///   <code>Test-EVXLog -LogName System</code>
///   <para>Returns whether the log can be read, how long it took, the number of events and the time of the newest one.</para>
/// </example>
/// <example>
///   <summary>Probe a remote Security log with an indexed filter</summary>
///   <code>Test-EVXLog -LogName Security -MachineName DC1 -XPath '*[System[EventID=4624]]' -TimeoutMs 5000</code>
///   <para>Bounds session setup and event reading while distinguishing access, timeout, query, and no-event outcomes.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXLog.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Get-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">New-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Set-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Clear-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXLog")]
[OutputType(typeof(EventLogProbeResult))]
public sealed class CmdletTestEVXLog : AsyncPSCmdlet {
    /// <summary>Channels to probe.</summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Target computers. Omit for the local computer.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("ComputerName", "ServerName")]
    [Selection(LeaveOutTo = "use this computer")]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>Optional native XPath expression used to select the newest matching event.</summary>
    [Parameter]
    public string? XPath { get; set; }

    /// <summary>Credentials for remote Event Log sessions.</summary>
    [Credential]
    [Parameter]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for remote Event Log sessions.</summary>
    [Parameter]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Total probe budget in milliseconds.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int TimeoutMs { get; set; } = 15000;

    /// <summary>Maximum records inspected before reporting LimitReached.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaxEventsToScan { get; set; } = 4096;

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        IReadOnlyList<string?> machines = EventLogCommandTargets.Computers(MachineName, Credential);
        foreach (string logName in EventLogCommandTargets.Names(LogName, nameof(LogName))) {
            foreach (string? machineName in machines) {
                CancelToken.ThrowIfCancellationRequested();
                EventLogProbeResult result =
                    EventLogProbe.ProbeLatestEvent(
                        logName,
                        XPath,
                        machineName,
                        TimeSpan.FromMilliseconds(TimeoutMs),
                        MaxEventsToScan,
                        Credential?.GetNetworkCredential(),
                        Authentication,
                        CancelToken);
                WriteObject(result);
            }
        }
        return Task.CompletedTask;
    }
}

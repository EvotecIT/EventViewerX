using System.Management.Automation;
using System.Threading.Tasks;
using EventViewerX;

namespace PSEventViewer;

/// <summary>Removes a custom event log.</summary>
/// <para>Works on this computer and on others. The log and its events are gone without a question, so use -WhatIf to see what would happen, or -Confirm to be asked. Application, System, Security, Setup, ForwardedEvents, HardwareEvents and Windows PowerShell belong to Windows and are refused.</para>
/// <example>
///   <summary>Remove local custom log</summary>
///   <code>Remove-EVXLog -LogName MyApp</code>
///   <para>Deletes the MyApp log from the local computer.</para>
/// </example>
/// <example>
///   <summary>Remove log on remote host</summary>
///   <code>Remove-EVXLog -LogName MyApp -MachineName SRV01</code>
///   <para>Deletes the log on SRV01.</para>
/// </example>
/// <example>
///   <summary>Prompt before removal</summary>
///   <code>Remove-EVXLog -LogName MyApp -Confirm</code>
///   <para>Asks for confirmation prior to deletion.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Get-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">New-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Set-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Clear-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Remove, "EVXLog", SupportsShouldProcess = true)]
[OutputType(typeof(bool))]
public sealed class CmdletRemoveEVXLog : AsyncPSCmdlet {
    /// <summary>
    /// Names of the logs to remove.
    /// </summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Target computers. Omit for the local computer.
    /// </summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("ComputerName", "Cn", "ServerName")]
    [ValidateNotNullOrEmpty]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Removes the specified logs.
    /// </summary>
    protected override Task ProcessRecordAsync() {
        foreach (string log in EventLogCommandTargets.Names(LogName, nameof(LogName))) {
            foreach (string? machine in EventLogCommandTargets.Computers(MachineName)) {
                CancelToken.ThrowIfCancellationRequested();
                string target = EventLogCommandTargets.Describe(log, machine);
                try {
                    // Checked first, so that -WhatIf does not promise what would be refused.
                    ClassicEventLogManager.EnsureRemovable(log);
                    if (!ShouldProcess(target, "Remove event log and all its events")) { continue; }
                    bool removed = ClassicEventLogManager.RemoveLog(log, machine);
                    if (!removed) { WriteWarning($"Remove-EVXLog - Log {target} was not found."); }
                    WriteObject(removed);
                } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                    WriteError(EventLogCommandTargets.Error(exception, "RemoveEVXLogFailed", target, machine));
                }
            }
        }
        return Task.CompletedTask;
    }
}

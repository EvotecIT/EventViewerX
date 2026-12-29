namespace PSEventViewer;

using System.Diagnostics;
using System.Management.Automation;
using System.Threading.Tasks;
using EventViewerX;

/// <summary>
/// <para type="synopsis">Removes an event source from Windows Event Log.</para>
/// <para type="description">Deletes the provider registration locally or on a remote machine with optional log scoping.</para>
/// </summary>
/// <example>
///   <summary>Remove local source</summary>
///   <code>Remove-EVXSource -SourceName MyApp</code>
///   <para>Unregisters the MyApp event source on the local computer.</para>
/// </example>
/// <example>
///   <summary>Remove source on remote server</summary>
///   <code>Remove-EVXSource -SourceName MyApp -MachineName SRV01</code>
///   <para>Targets the specified remote machine.</para>
/// </example>
/// <example>
///   <summary>Specify log scope</summary>
///   <code>Remove-EVXSource -SourceName MyApp -LogName Application</code>
///   <para>Limits the lookup to the Application log when removing the source.</para>
/// </example>
[Cmdlet(VerbsCommon.Remove, "EVXSource", SupportsShouldProcess = true)]
[OutputType(typeof(bool))]
public sealed class CmdletRemoveEVXSource : AsyncPSCmdlet {
    /// <summary>
    /// Names of the event sources to remove.
    /// </summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("Source", "Provider", "ProviderName")]
    public string[] SourceName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Optional log name to scope source checks (avoids probing Security/State). Defaults to Application when specified.
    /// </summary>
    [Parameter]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string? LogName { get; set; }

    /// <summary>
    /// Target computers. Omit for the local computer.
    /// </summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("ComputerName", "ServerName")]
    [ValidateNotNullOrEmpty]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Removes the specified event sources.
    /// </summary>
    protected override Task ProcessRecordAsync() {
        foreach (string source in EventLogCommandTargets.Names(SourceName, nameof(SourceName))) {
            foreach (string? machine in EventLogCommandTargets.Computers(MachineName)) {
                CancelToken.ThrowIfCancellationRequested();
                string target = EventLogCommandTargets.Describe(source, machine);
                if (!ShouldProcess(target, "Remove event source")) { continue; }
                try {
                    bool removed = ClassicEventLogManager.RemoveSource(source, machine, LogName);
                    if (!removed) { WriteWarning($"Remove-EVXSource - Source {target} was not found."); }
                    WriteObject(removed);
                } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                    WriteError(EventLogCommandTargets.Error(exception, "RemoveEVXSourceFailed", target, machine));
                }
            }
        }
        return Task.CompletedTask;
    }
}

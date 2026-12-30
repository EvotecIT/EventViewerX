using EventViewerX;
using System.Collections.Generic;
using System.IO;
using System.Management.Automation;
using System.Threading.Tasks;

namespace PSEventViewer;

/// <summary>Recovers PowerShell scripts that ran on a computer from its event logs.</summary>
/// <para>Puts script blocks that Windows logged in several parts together again, and returns them or saves them as files. With -Execution it returns who ran what, and in which host, instead of the script text. Script block logging has to be on for the scripts to be there.</para>
/// <example>
///   <summary>Recover script blocks from two computers</summary>
///   <code>Get-EVXPowerShellScript -Edition WindowsPowerShell -MachineName DC01,DC02 -OutputPath C:\RecoveredScripts -MaxScripts 100</code>
///   <para>Reconstructs scripts and streams the saved paths.</para>
/// </example>
/// <example>
///   <summary>Read execution context instead of script text</summary>
///   <code>Get-EVXPowerShellScript -Execution -Edition WindowsPowerShell -MachineName DC01 -MaxEvents 100</code>
///   <para>Selects the execution parameter set without introducing another cmdlet.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXPowerShellScript.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXPowerShellScript", DefaultParameterSetName = "Script")]
[OutputType(typeof(RestoredPowerShellScript), typeof(PowerShellScriptExecutionInfo), typeof(PowerShellScriptQueryExecutionInfo), typeof(string))]
public sealed class CmdletGetEVXPowerShellScript : PowerShellScriptQueryCmdletBase {
    /// <summary>Returns execution-context records instead of reconstructed script text.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Execution")]
    public SwitchParameter Execution { get; set; }

    /// <summary>
    /// Destination directory where retrieved scripts should be saved. Scripts saved there before are kept and their paths returned again.
    /// A file with other content is never replaced: the command reports an error for that script and saves the rest.
    /// </summary>
    [Alias("Path")]
    [Parameter(ParameterSetName = "Script")]
    [FileSystemPath]
    public string? OutputPath { get; set; }

    /// <summary>When set, converts scripts back to their original formatting.</summary>
    [Parameter(ParameterSetName = "Script")]
    public SwitchParameter Format { get; set; }

    /// <summary>Filters scripts to those containing the specified text.</summary>
    [Parameter(ParameterSetName = "Script")]
    public string[]? ContainsText { get; set; }

    /// <summary>Maximum reconstructed scripts to return per computer. Zero returns every matching script.</summary>
    [Parameter(ParameterSetName = "Script")]
    [ValidateRange(0, int.MaxValue)]
    public int MaxScripts { get; set; }

    /// <summary>Maximum execution-context records to return per computer. Zero returns every match.</summary>
    [Parameter(ParameterSetName = "Execution")]
    [ValidateRange(0, int.MaxValue)]
    public int MaxEvents { get; set; }

    /// <summary>Maximum incomplete script groups retained while scanning.</summary>
    [Parameter(ParameterSetName = "Script")]
    [ValidateRange(1, int.MaxValue)]
    public int MaxPendingScripts { get; set; } = PowerShellEventEngine.DefaultPowerShellScriptPendingLimit;

    /// <summary>Maximum event snapshots retained across incomplete script groups.</summary>
    [Parameter(ParameterSetName = "Script")]
    [ValidateRange(1, int.MaxValue)]
    public int MaxCachedEvents { get; set; } = PowerShellEventEngine.DefaultPowerShellScriptEventCacheLimit;

    /// <summary>Retrieves matching scripts and writes each result or saved path to the pipeline.</summary>
    protected override Task ProcessRecordAsync() {
        if (OutputPath != null && !Directory.Exists(OutputPath) && (OutputPath.EndsWith(".evtx", StringComparison.OrdinalIgnoreCase) || File.Exists(OutputPath))) {
            throw new PSArgumentException($"OutputPath '{OutputPath}' has to be a folder for the scripts. To read a saved log, use -EventLogPath.", nameof(OutputPath));
        }
        string?[] machines = GetQueryTargets();
        if (Execution.IsPresent) {
            WriteExecutions(machines);
            return Task.CompletedTask;
        }

        foreach (string? machine in machines) {
            CancelToken.ThrowIfCancellationRequested();
            var queryInfo = new PowerShellScriptQueryExecutionInfo();
            using IEnumerator<RestoredPowerShellScript> scripts = PowerShellEventEngine.GetPowerShellScripts(
                type: Edition,
                machineName: machine,
                eventLogPath: EventLogPath,
                dateFrom: StartTime,
                dateTo: EndTime,
                format: Format.IsPresent,
                containsText: ContainsText,
                maxScripts: MaxScripts,
                maxEventsScanned: MaxEventsScanned,
                maxPendingScripts: MaxPendingScripts,
                maxCachedEvents: MaxCachedEvents,
                cancellationToken: CancelToken,
                executionInfo: queryInfo).GetEnumerator();
            try {
                while (TryMoveNextRemote(scripts, machine, queryInfo)) {
                    RestoredPowerShellScript script = scripts.Current;
                    if (!string.IsNullOrEmpty(OutputPath)) {
                        try {
                            WriteObject(script.Save(OutputPath!));
                        } catch (IOException exception) when (exception.HResult == RestoredPowerShellScript.FileExistsResult) {
                            WriteError(new ErrorRecord(
                                exception,
                                "EVXPowerShellScriptFileExists",
                                ErrorCategory.ResourceExists,
                                script.ScriptBlockId));
                        }
                    } else {
                        WriteObject(script);
                    }
                }
            } finally {
                WriteQueryCompletion(queryInfo);
            }
        }

        return Task.CompletedTask;
    }

    private void WriteExecutions(IEnumerable<string?> machines) {
        foreach (string? machine in machines) {
            CancelToken.ThrowIfCancellationRequested();
            var queryInfo = new PowerShellScriptQueryExecutionInfo();
            using IEnumerator<PowerShellScriptExecutionInfo> executions =
                PowerShellEventEngine.GetPowerShellScriptExecution(
                    type: Edition,
                    machineName: machine,
                    eventLogPath: EventLogPath,
                    dateFrom: StartTime,
                    dateTo: EndTime,
                    maxEvents: MaxEvents,
                    maxEventsScanned: MaxEventsScanned,
                    executionInfo: queryInfo,
                    cancellationToken: CancelToken).GetEnumerator();
            try {
                while (TryMoveNextRemote(executions, machine, queryInfo)) {
                    WriteObject(executions.Current);
                }
            } finally {
                WriteQueryCompletion(queryInfo);
            }
        }
    }
}

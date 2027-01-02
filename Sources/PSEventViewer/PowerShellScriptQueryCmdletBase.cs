using EventViewerX;
using System;
using System.Collections.Generic;
using System.Management.Automation;

namespace PSEventViewer;

/// <summary>Provides shared parameters and completion reporting for PowerShell script-log cmdlets.</summary>
public abstract class PowerShellScriptQueryCmdletBase : AsyncPSCmdlet {
    /// <summary>PowerShell edition whose operational log should be queried.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [Alias("Type")]
    public PowerShellEdition Edition { get; set; }

    /// <summary>
    /// Computer names to query. When omitted, the local machine is used.
    /// This cannot be combined with <see cref="EventLogPath"/>.
    /// </summary>
    [Alias("ComputerName", "Cn")]
    [Parameter]
    [Selection(LeaveOutTo = "use this computer")]
    public string?[]? MachineName { get; set; }

    /// <summary>
    /// Exported EVTX file to query locally instead of a live operational log.
    /// This cannot be combined with <see cref="MachineName"/>.
    /// </summary>
    [Parameter]
    [FileSystemPath]
    public string? EventLogPath { get; set; }

    /// <summary>Only reads events logged after this date.</summary>
    [Alias("DateFrom")]
    [Parameter]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Only reads events logged before this date.</summary>
    [Alias("DateTo")]
    [Parameter]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Reusable relative time window. This cannot be combined with StartTime or EndTime.</summary>
    [Parameter]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>Maximum native records to scan per computer. Zero scans the complete query.</summary>
    [Parameter]
    [ValidateRange(0, int.MaxValue)]
    public int MaxEventsScanned { get; set; }

    /// <summary>Returns a record after each computer that says what was read.</summary>
    [Parameter]
    public SwitchParameter IncludeQueryInfo { get; set; }

    /// <summary>
    /// Returns the live targets or the single local offline-file target after
    /// validating that mutually exclusive source models were not combined.
    /// </summary>
    protected string?[] GetQueryTargets() {
        (StartTime, EndTime) = EventTimeRange.Resolve(
            StartTime,
            EndTime,
            TimePeriod);
        if (!string.IsNullOrWhiteSpace(
                EventLogPath)) {
            if (MachineName is { Length: > 0 }) {
                throw new PSArgumentException(
                    "EventLogPath reads a local EVTX file and cannot be combined with MachineName.",
                    nameof(MachineName));
            }
            return new string?[] { null };
        }
        return MachineName is { Length: > 0 }
            ? MachineName
            : new string?[] { null };
    }

    /// <summary>Writes incomplete-query diagnostics and optionally emits the completion record.</summary>
    protected void WriteQueryCompletion(PowerShellScriptQueryExecutionInfo queryInfo) {
        string target = !string.IsNullOrWhiteSpace(queryInfo.EventLogPath)
            ? $"'{queryInfo.EventLogPath}'"
            : string.IsNullOrWhiteSpace(queryInfo.MachineName) ? "the local computer" : queryInfo.MachineName;
        if (!queryInfo.Succeeded) {
            WriteError(new ErrorRecord(new InvalidOperationException($"The scripts of {target} could not be read. {queryInfo.FailureMessage}"),
                "EVXPowerShellScriptQueryFailed", ErrorCategory.ConnectionError, target));
        }
        string[] reasons = new[] {
            queryInfo.ScanLimitReached ? $"the limit of {queryInfo.MaxEventsScanned} events was reached" : null,
            queryInfo.OutputLimitReached ? $"the limit of {queryInfo.MaxResults} results was reached" : null,
            queryInfo.EvictedIncompleteScripts > 0 ? $"{queryInfo.EvictedIncompleteScripts} unfinished scripts were dropped to save memory" : null,
            queryInfo.InvalidFragmentMetadataEvents > 0 ? $"{queryInfo.InvalidFragmentMetadataEvents} events have damaged script part numbers" : null,
            queryInfo.IncompleteScriptsReturned > 0 ? $"{queryInfo.IncompleteScriptsReturned} scripts miss parts that the log no longer has" : null
        }.Where(static reason => reason != null).ToArray()!;
        if (reasons.Length > 0) {
            WriteWarning($"The scripts from {target} may be incomplete: {string.Join("; ", reasons)}.");
        }
        if (IncludeQueryInfo.IsPresent) {
            WriteObject(queryInfo);
        }
    }

    /// <summary>Moves a script-log iterator while isolating only expected failures from the current remote target.</summary>
    protected static bool TryMoveNextRemote<T>(
        IEnumerator<T> enumerator,
        string? machine,
        PowerShellScriptQueryExecutionInfo queryInfo) {

        try {
            return enumerator.MoveNext();
        } catch (Exception ex) when (EventLogRemoteQueryFailureClassifier.TryClassify(machine, ex, out EventLogRemoteQueryFailureKind failureKind)) {
            queryInfo.RecordFailure(failureKind, ex.Message);
            return false;
        }
    }
}

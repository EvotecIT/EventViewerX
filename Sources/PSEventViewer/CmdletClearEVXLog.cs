namespace PSEventViewer;

/// <summary>Clears Windows event logs, after a backup if you want one.</summary>
/// <para>Works on this computer and on others, with other credentials if needed. The backup is a normal EVTX file. A log that can not be cleared is reported as an error, and the others are still cleared.</para>
/// <example>
///   <summary>Back up and clear Application</summary>
///   <code>Clear-EVXLog -LogName Application -BackupPath C:\Backups\Application.evtx</code>
///   <para>Windows writes the backup before clearing the channel.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Get-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">New-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Set-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md">Remove-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(
    VerbsCommon.Clear,
    "EVXLog",
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(EventLogClearResult))]
public sealed class CmdletClearEVXLog : AsyncPSCmdlet {
    /// <summary>Channel names to clear.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Target computers. Omit for the local computer. Logs from Get-EVXLog bring their computer with them.</summary>
    [Alias("ComputerName", "Cn", "ServerName")]
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [ValidateNotNullOrEmpty]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Optional backup EVTX path. This requires exactly one LogName. For another computer it is a path on that computer.
    /// </summary>
    [Parameter]
    public string? BackupPath { get; set; }

    /// <summary>Credentials for the remote session.</summary>
    [Credential]
    [Parameter]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for the remote session.</summary>
    [Parameter]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Maximum time for remote RPC preflight and session establishment.</summary>
    [Parameter]
    [Alias("SessionTimeoutMs")]
    [ValidateRange(1, int.MaxValue)]
    public int TimeoutMs { get; set; } = 5000;

    private readonly List<(string[] Logs, IReadOnlyList<string?> Machines)> _withBackup = new();

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        string[] logs = EventLogCommandTargets.Names(LogName, nameof(LogName));
        IReadOnlyList<string?> machines = EventLogCommandTargets.Computers(MachineName, Credential);
        if (!MyInvocation.BoundParameters.ContainsKey(nameof(BackupPath))) {
            Clear(logs, machines, backup: false);
            return Task.CompletedTask;
        }
        if (string.IsNullOrWhiteSpace(BackupPath)) {
            throw new PSArgumentException("BackupPath is empty. Nothing was cleared, because the log would be lost.", nameof(BackupPath));
        }
        // One file holds one log, so nothing is cleared before all input is known.
        _withBackup.Add((logs, machines));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task EndProcessingAsync() {
        if (_withBackup.Count == 0) { return Task.CompletedTask; }
        if (_withBackup.Sum(static item => checked(item.Logs.Length * item.Machines.Count)) != 1) {
            throw new PSArgumentException(
                "BackupPath requires exactly one LogName and one target computer.");
        }
        Clear(_withBackup[0].Logs, _withBackup[0].Machines, backup: true);
        return Task.CompletedTask;
    }

    private void Clear(string[] logs, IReadOnlyList<string?> machines, bool backup) {
        foreach (string log in logs) {
            foreach (string? machine in machines) {
                CancelToken.ThrowIfCancellationRequested();
                string target = EventLogCommandTargets.Describe(log, machine);
                // The other computer resolves the path of its own backup.
                string? path = !backup ? null : machine == null ? FileSystemPathAttribute.Resolve(SessionState, BackupPath!.Trim().Trim('"', '\'')) : BackupPath;
                if (!ShouldProcess(target, path == null ? "Clear event log channel without a backup" : $"Back up to '{path}' and clear event log channel")) {
                    continue;
                }
                try {
                    WriteObject(EventLogMaintenance.ClearChannel(
                        log,
                        machine,
                        path,
                        Credential?.GetNetworkCredential(),
                        Authentication,
                        TimeoutMs,
                        CancelToken));
                } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                    WriteError(EventLogCommandTargets.Error(exception, "ClearEVXLogFailed", target, machine));
                }
            }
        }
    }
}

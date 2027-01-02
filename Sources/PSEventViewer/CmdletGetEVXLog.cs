using System.Management.Automation;
using System.Threading.Tasks;
using EventViewerX;

namespace PSEventViewer;

/// <summary>Lists event logs with their size, record count and settings.</summary>
/// <para>Works on this computer and on others, by exact name or with wildcards.</para>
/// <example>
///   <summary>List security log</summary>
///   <code>Get-EVXLog -LogName Security</code>
///   <para>Shows details for the Security log on the local computer.</para>
/// </example>
/// <example>
///   <summary>Query remote logs</summary>
///   <code>Get-EVXLog -LogName Application,System -MachineName SRV01</code>
///   <para>Retrieves Application and System log info from SRV01.</para>
/// </example>
/// <example>
///   <summary>Use wildcards</summary>
///   <code>Get-EVXLog -LogName "Microsoft-Windows-*"</code>
///   <para>Lists all Microsoft-Windows prefixed logs.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">New-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Set-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Clear-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md">Remove-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(
    VerbsCommon.Get,
    "EVXLog",
    DefaultParameterSetName = "Channel")]
[OutputType(typeof(EventLogDetails))]
[OutputType(typeof(EventLogDetailsResult))]
[OutputType(typeof(EventLogFileInformation))]
public sealed class CmdletGetEVXLog : AsyncPSCmdlet {
    /// <summary>
    /// Name of the log to retrieve. Wildcards supported. Without a name, the command returns every log except analytic and debug logs, which need -Force.
    /// </summary>
    [Parameter(Position = 0, ParameterSetName = "Channel")]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    [Selection]
    public string[] LogName { get; set; } = new[] { "*" };

    /// <summary>
    /// Offline EVTX files whose native archive metadata should be read.
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Path")]
    [Alias("FilePath", "PSPath")]
    [FileSystemPath(AcceptsPatterns = true)]
    [Selection]
    public string[] Path { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Target machines to query.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    [Alias("ComputerName", "Cn", "ServerName")]
    [Selection(LeaveOutTo = "use this computer")]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>Credentials for remote channel enumeration.</summary>
    [Credential]
    [Parameter(ParameterSetName = "Channel")]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for remote channel enumeration.</summary>
    [Parameter(ParameterSetName = "Channel")]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>
    /// Returns a result for every log, also for missing and unreadable ones, instead of an error.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    public SwitchParameter AsResult { get; set; }

    /// <summary>
    /// Session-open timeout in milliseconds.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    [Alias("SessionTimeoutMs")]
    [ValidateRange(1, int.MaxValue)]
    public int TimeoutMs { get; set; } = 3000;

    /// <summary>
    /// Reads the oldest and newest event timestamps using the same session. This adds two indexed reads per log.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    public SwitchParameter IncludeEventTimes { get; set; }

    /// <summary>Includes analytic and debug channels when LogName contains wildcards.</summary>
    [Parameter(ParameterSetName = "Channel")]
    public SwitchParameter Force { get; set; }

    /// <summary>One missing file must not hide the information about the others.</summary>
    private IEnumerable<string> ExpandPath(string path) {
        try {
            return string.IsNullOrWhiteSpace(path) ? Array.Empty<string>() : PowerShellEventFiles.Expand(SessionState, new[] { path }, nameof(Path));
        } catch (Exception exception) when (exception is ItemNotFoundException or PSArgumentException) {
            WriteError(new ErrorRecord(exception, "EVXLogFileNotFound", ErrorCategory.ObjectNotFound, path));
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Queries the log information.
    /// </summary>
    protected override Task ProcessRecordAsync() {
        if (ParameterSetName == "Path") {
            foreach (string path in Path
                         .SelectMany(ExpandPath)
                         .Distinct(FileSystemPathIdentity.Comparer)) {
                try {
                    WriteObject(EventLogArchive.GetInformation(path));
                } catch (Exception exception) when (exception is not OutOfMemoryException) {
                    WriteError(EventReadError.ForSource(exception, "EVXLogFileUnreadable", path, null));
                }
            }
            return Task.CompletedTask;
        }

        IReadOnlyList<string?> machines = EventLogCommandTargets.Computers(MachineName, Credential);
        foreach (string? machine in machines) {
            foreach (EventLogDetailsResult result in
                     EventLogCatalog.DisplayEventLogResults(
                         LogName,
                         machine,
                         TimeoutMs,
                         IncludeEventTimes,
                         Credential?.GetNetworkCredential(),
                         Authentication,
                         Force,
                         CancelToken)) {
                if (AsResult) {
                    WriteObject(result);
                } else {
                    if (result.Details == null) {
                        WriteError(new ErrorRecord(new InvalidOperationException(result.DiagnosticMessage), "EVXLogUnavailable", result.Status switch {
                            EventLogDetailsStatus.Timeout => ErrorCategory.OperationTimeout,
                            EventLogDetailsStatus.AccessDenied => ErrorCategory.PermissionDenied,
                            EventLogDetailsStatus.LogConfigurationUnavailable => ErrorCategory.ObjectNotFound,
                            EventLogDetailsStatus.HostUnavailable or EventLogDetailsStatus.SessionUnavailable => ErrorCategory.ConnectionError,
                            _ => ErrorCategory.ReadError
                        }, EventLogCommandTargets.Describe(result.LogName, machine)));
                        continue;
                    }
                    if (result.HasDiagnosticFailure) {
                        WriteWarning(result.DiagnosticMessage);
                    }
                    WriteObject(result.Details);
                }
            }
        }

        return Task.CompletedTask;
    }
}

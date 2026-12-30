using System.Diagnostics.Eventing.Reader;

namespace PSEventViewer;

/// <summary>Changes the settings of event logs.</summary>
/// <para>Turns a log on or off, and sets its maximum size, what happens when it is full, its file and its permissions. Returns a result for each log.</para>
/// <example>
///   <summary>Increase Security and System logs to 1 GB</summary>
///   <code>Set-EVXLog -LogName Security,System -MaximumSizeMB 1024</code>
///   <para>Applies the same policy through the shared EventViewerX channel-policy service.</para>
/// </example>
/// <example>
///   <summary>Enable an operational channel</summary>
///   <code>Set-EVXLog -LogName 'Microsoft-Windows-TaskScheduler/Operational' -Enabled $true</code>
///   <para>Returns which properties were applied, skipped, or failed.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Get-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">New-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Clear-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md">Remove-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Set, "EVXLog", SupportsShouldProcess = true)]
[OutputType(typeof(ChannelPolicyApplyResult))]
public sealed class CmdletSetEVXLog : AsyncPSCmdlet {
    /// <summary>Channel names to update.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Target computers. Omit for the local computer.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true)]
    [Alias("ComputerName", "ServerName")]
    [ValidateNotNullOrEmpty]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>Credentials for remote channel-policy sessions.</summary>
    [Credential]
    [Parameter]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for remote channel-policy sessions.</summary>
    [Parameter]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Maximum time for remote RPC preflight and session establishment.</summary>
    [Parameter]
    [Alias("SessionTimeoutMs")]
    [ValidateRange(1, int.MaxValue)]
    public int TimeoutMs { get; set; } = 5000;

    /// <summary>Enables or disables the channel.</summary>
    [Parameter]
    public bool? Enabled { get; set; }

    /// <summary>Maximum channel size in megabytes.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int? MaximumSizeMB { get; set; }

    /// <summary>Maximum channel size in bytes.</summary>
    [Parameter]
    [Alias("MaximumSizeInBytes")]
    [ValidateRange(1, long.MaxValue)]
    public long? MaximumSizeBytes { get; set; }

    /// <summary>Circular, AutoBackup, or Retain channel mode.</summary>
    [Parameter]
    [Alias("LogMode")]
    public EventLogMode? Mode { get; set; }

    /// <summary>Backing log file path.</summary>
    [Parameter]
    public string? LogFilePath { get; set; }

    /// <summary>Channel access-control descriptor in SDDL form.</summary>
    [Parameter]
    public string? SecurityDescriptor { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (MaximumSizeMB.HasValue &&
            MaximumSizeBytes.HasValue) {
            throw new PSArgumentException(
                "MaximumSizeMB and MaximumSizeBytes are mutually exclusive.");
        }
        if (!Enabled.HasValue &&
            !MaximumSizeMB.HasValue &&
            !MaximumSizeBytes.HasValue &&
            !Mode.HasValue &&
            string.IsNullOrWhiteSpace(LogFilePath) &&
            string.IsNullOrWhiteSpace(SecurityDescriptor)) {
            throw new PSArgumentException(
                "Specify at least one channel policy property to update.");
        }

        long? bytes = MaximumSizeBytes ?? (MaximumSizeMB.HasValue ? MaximumSizeMB.Value * 1024L * 1024L : null);
        string change = "Set " + string.Join(", ", new[] {
            Enabled.HasValue ? $"enabled to {Enabled}" : null,
            bytes.HasValue ? $"maximum size to {bytes.Value / 1048576d:0.##} MB" : null,
            Mode.HasValue ? $"mode to {Mode}" : null,
            string.IsNullOrWhiteSpace(LogFilePath) ? null : $"log file to '{LogFilePath}'",
            string.IsNullOrWhiteSpace(SecurityDescriptor) ? null : $"security descriptor to '{SecurityDescriptor}'"
        }.Where(static item => item != null));
        IReadOnlyList<string?> machines = EventLogCommandTargets.Computers(MachineName, Credential);
        foreach (string logName in EventLogCommandTargets.Names(LogName, nameof(LogName))) {
            foreach (string? machine in machines) {
                CancelToken.ThrowIfCancellationRequested();
                string target = EventLogCommandTargets.Describe(logName, machine);
                if (!ShouldProcess(target, change)) {
                    continue;
                }
                var policy = new ChannelPolicy {
                    LogName = logName,
                    MachineName = machine,
                    Credential = Credential?.GetNetworkCredential(),
                    Authentication = Authentication,
                    ConnectionTimeoutMilliseconds =
                        TimeoutMs,
                    IsEnabled = Enabled,
                    MaximumSizeInBytes = bytes,
                    Mode = Mode,
                    LogFilePath = string.IsNullOrWhiteSpace(LogFilePath)
                        ? null
                        : LogFilePath,
                    SecurityDescriptor =
                        string.IsNullOrWhiteSpace(SecurityDescriptor)
                            ? null
                            : SecurityDescriptor
                };
                ChannelPolicyApplyResult result =
                    EventLogChannelPolicyService.ApplyDetailed(
                        policy,
                        cancellationToken: CancelToken);
                WriteObject(result);
                if (!result.Success) {
                    foreach (string error in result.Errors) {
                        WriteError(new ErrorRecord(
                            new InvalidOperationException(error),
                            "EVXLogPolicyUpdateFailed",
                            ErrorCategory.WriteError,
                            target));
                    }
                }
            }
        }
        return Task.CompletedTask;
    }
}

using System.Diagnostics;
using System.Management.Automation;
using System.Threading.Tasks;
using EventViewerX;

namespace PSEventViewer;

/// <summary>Creates an event log, with its size and retention if you want.</summary>
/// <para>Creates only what is missing, and reports what was changed. If the log exists already, a size or overflow action that you give is applied to it.</para>
/// <example>
///   <summary>Create custom log</summary>
///   <code>New-EVXLog -LogName MyApp -ProviderName MyApp</code>
///   <para>Creates a new log and provider for application events.</para>
/// </example>
/// <example>
///   <summary>Set size and overwrite policy</summary>
///   <code>New-EVXLog -LogName MyApp -MaximumKilobytes 102400 -OverflowAction OverwriteAsNeeded</code>
///   <para>Limits the log to 100 MB and overwrites the oldest events when it is full.</para>
/// </example>
/// <example>
///   <summary>Create log on remote server</summary>
///   <code>New-EVXLog -LogName MyApp -ProviderName MyApp -MachineName SRV01</code>
///   <para>Creates the log on SRV01.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Get-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Set-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Clear-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXLog.md">Remove-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.New, "EVXLog", SupportsShouldProcess = true)]
[OutputType(typeof(ClassicEventLogEnsureResult))]
public sealed class CmdletNewEVXLog : AsyncPSCmdlet {
    /// <summary>
    /// Name of the log to create.
    /// </summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string LogName { get; set; } = null!;

    /// <summary>
    /// Name of the provider associated with the log.
    /// </summary>
    [Alias("Source", "Provider")]
    [Parameter(Position = 1)]
    public string ProviderName { get; set; } = string.Empty;

    /// <summary>
    /// Target computers. Omit for the local computer. You need access to the registry and the Event Log service of each one, even for
    /// an existing log.
    /// </summary>
    [Alias("ComputerName", "ServerName")]
    [Parameter]
    [ValidateNotNullOrEmpty]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Maximum log size in kilobytes. The Event Log service raises anything below 1028 KB to that size.
    /// </summary>
    [Parameter]
    public long? MaximumKilobytes { get; set; }

    /// <summary>
    /// Overflow behavior when the log is full. Windows no longer overwrites events by age: with OverwriteOlder and
    /// DoNotOverwrite a full log refuses new events until it is cleared, unless automatic backup is on for that log.
    /// </summary>
    [Parameter]
    public OverflowAction? OverflowAction { get; set; }

    /// <summary>
    /// Minimum days to retain events when using OverwriteOlder policy. Windows stores the value but does not use it to
    /// overwrite older events.
    /// </summary>
    [Parameter]
    public int? RetentionDays { get; set; }

    /// <summary>
    /// Creates the event log with the specified options.
    /// </summary>
    protected override Task ProcessRecordAsync() {
        string log = EventLogCommandTargets.Names(new[] { LogName }, nameof(LogName))[0];
        string provider = string.IsNullOrWhiteSpace(ProviderName) ? log : ProviderName.Trim();
        string settings = $"Create event log with source '{provider}'" +
            (MaximumKilobytes.HasValue ? $", maximum size {MaximumKilobytes} KB" : string.Empty) +
            (OverflowAction.HasValue ? $", when full: {OverflowAction}" : string.Empty) +
            (RetentionDays.HasValue ? $", retention {RetentionDays} days" : string.Empty);
        foreach (string? machine in EventLogCommandTargets.Computers(MachineName)) {
            CancelToken.ThrowIfCancellationRequested();
            string target = EventLogCommandTargets.Describe(log, machine);
            if (!ShouldProcess(target, settings)) { continue; }
            try {
                WriteObject(ClassicEventLogManager.EnsureLog(new ClassicEventLogConfiguration {
                    LogName = log,
                    SourceName = provider,
                    MachineName = machine,
                    MaximumKilobytes = MaximumKilobytes,
                    OverflowAction = OverflowAction,
                    RetentionDays = RetentionDays
                }));
            } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                WriteError(EventLogCommandTargets.Error(exception, "NewEVXLogFailed", target, machine));
            }
        }
        return Task.CompletedTask;
    }
}

namespace PSEventViewer;

/// <summary>Registers an event source for a classic event log.</summary>
/// <para>Message, parameter and category files can be given too. The command says whether it created the source or found it already there.</para>
/// <example>
///   <summary>Register a source for an application log</summary>
///   <code>New-EVXSource -SourceName MyApp -LogName Application</code>
///   <para>Needs administrator rights once. Afterwards Write-EVXEvent can use the source without them.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXSource.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXLog.md">Get-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXLog.md">New-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXLog.md">Set-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Clear-EVXLog.md">Clear-EVXLog</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.New, "EVXSource", SupportsShouldProcess = true)]
[OutputType(typeof(bool))]
public sealed class CmdletNewEVXSource : AsyncPSCmdlet {
    /// <summary>Names of the sources to register.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [Alias("Source", "Provider", "ProviderName")]
    public string[] SourceName { get; set; } = Array.Empty<string>();

    /// <summary>Classic log that owns the source.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    public string LogName { get; set; } = null!;

    /// <summary>Target computers. Omit for the local computer.</summary>
    [Parameter]
    [Alias("ComputerName", "Cn", "ServerName")]
    [ValidateNotNullOrEmpty]
    public string[] MachineName { get; set; } = Array.Empty<string>();

    /// <summary>Optional provider message resource DLL.</summary>
    [Parameter]
    public string? MessageResourceFile { get; set; }

    /// <summary>Optional provider parameter resource DLL.</summary>
    [Parameter]
    public string? ParameterResourceFile { get; set; }

    /// <summary>Optional provider category resource DLL.</summary>
    [Parameter]
    public string? CategoryResourceFile { get; set; }

    /// <summary>Number of categories in CategoryResourceFile.</summary>
    [Parameter]
    [ValidateRange(0, int.MaxValue)]
    public int CategoryCount { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        foreach (string source in EventLogCommandTargets.Names(SourceName, nameof(SourceName))) {
            foreach (string? machine in EventLogCommandTargets.Computers(MachineName)) {
                CancelToken.ThrowIfCancellationRequested();
                string target = EventLogCommandTargets.Describe(source, machine);
                if (!ShouldProcess(target, $"Register event source for log '{LogName}'")) { continue; }
                try {
                    WriteObject(ClassicEventLogManager.EnsureSource(new ClassicEventSourceConfiguration {
                        SourceName = source,
                        LogName = LogName,
                        MachineName = machine,
                        MessageResourceFile = MessageResourceFile,
                        ParameterResourceFile = ParameterResourceFile,
                        CategoryResourceFile = CategoryResourceFile,
                        CategoryCount = CategoryCount
                    }));
                } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                    WriteError(EventLogCommandTargets.Error(exception, "NewEVXSourceFailed", target, machine));
                }
            }
        }
        return Task.CompletedTask;
    }
}

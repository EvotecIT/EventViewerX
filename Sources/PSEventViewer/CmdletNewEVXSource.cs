namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Registers a classic Windows Event Log source explicitly.</para>
/// <para type="description">Creates only the requested source registration and supports provider message, parameter, and category resource files. The command reports whether it created anything.</para>
/// </summary>
/// <example>
///   <summary>Register a source for an application log</summary>
///   <code>New-EVXSource -SourceName MyApp -LogName Application</code>
///   <para>Registers MyApp explicitly so later Write-EVXEvent calls do not need administrative configuration behavior.</para>
/// </example>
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
    [Alias("ComputerName", "ServerName")]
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

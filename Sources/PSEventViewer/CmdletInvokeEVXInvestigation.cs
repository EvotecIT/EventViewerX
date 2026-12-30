namespace PSEventViewer;

/// <summary>Runs a saved investigation again.</summary>
/// <para>Uses the events and rules that Export-EVXInvestigation saved, and leaves them unchanged. Compare the result with the saved findings to see whether they appear again.</para>
/// <example>
///   <summary>Run a saved investigation again</summary>
///   <code>Open-EVXInvestigation -Path .\Case-001 | Invoke-EVXInvestigation</code>
///   <para>Uses the saved events and rules, so the result does not depend on this computer.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXInvestigation.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXInvestigation.md">Export-EVXInvestigation</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Open-EVXInvestigation.md">Open-EVXInvestigation</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Investigations.md">Investigations guide</seealso>
[Cmdlet(VerbsLifecycle.Invoke, "EVXInvestigation", DefaultParameterSetName = "Events", SupportsShouldProcess = true)]
[OutputType(typeof(EventDetectionExecutionResult), typeof(EventEndpointAnalysis))]
public sealed class CmdletInvokeEVXInvestigation : AsyncPSCmdlet {
    /// <para>Session returned by Open-EVXInvestigation or Export-EVXInvestigation.</para>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public EventInvestigationSession Session { get; set; } = null!;
    /// <para>Allows comparative replay with a different engine build and marks resulting coverage incomplete.</para>
    [Parameter]
    public SwitchParameter AllowDifferentEngine { get; set; }
    /// <para>Replays captured endpoint evidence. The default replays native Windows-event detection.</para>
    [Parameter(Mandatory = true, ParameterSetName = "Endpoint")]
    public SwitchParameter Endpoint { get; set; }
    /// <para>HTML report to create, outside the folder of the investigation. An existing file is not replaced.</para>
    [Parameter(ParameterSetName = "Endpoint")]
    public string? HtmlPath { get; set; }
    /// <para>Includes raw messages and DSRegCmd fields in the presentation export. The report remains sensitive even when raw evidence is omitted.</para>
    [Parameter(ParameterSetName = "Endpoint")]
    public SwitchParameter IncludeSensitiveEvidence { get; set; }
    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (Endpoint) {
            EventEndpointAnalysis analysis = Session.ReplayEndpoint(AllowDifferentEngine, CancelToken);
            if (HtmlPath != null) {
                string destination = System.IO.Path.GetFullPath(FileSystemPathAttribute.Resolve(SessionState, HtmlPath));
                if (destination.StartsWith(Session.DirectoryPath.TrimEnd(System.IO.Path.DirectorySeparatorChar) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) {
                    throw new PSArgumentException("Write presentation exports outside the immutable investigation directory.");
                }
                if (ShouldProcess(destination, "Write the report")) {
                    using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    using var writer = new StreamWriter(output, new UTF8Encoding(false));
                    writer.Write(EventEndpointHtmlRenderer.Render(analysis, IncludeSensitiveEvidence));
                }
            }
            WriteObject(analysis, false);
        } else { WriteObject(Session.Replay(AllowDifferentEngine, CancelToken), false); }
        return Task.CompletedTask;
    }
}

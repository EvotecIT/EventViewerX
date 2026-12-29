namespace PSEventViewer;

/// <summary>Opens an investigation after checking every file that its manifest lists. The manifest itself is not signed, so a change to it is not noticed.</summary>
/// <example>
///   <summary>Check the files of a saved investigation</summary>
///   <code>Open-EVXInvestigation -Path .\Case-001</code>
///   <para>Fails when a file that the manifest lists is missing or was changed.</para>
/// </example>
[Cmdlet(VerbsCommon.Open, "EVXInvestigation")]
[OutputType(typeof(EventInvestigationSession))]
public sealed class CmdletOpenEVXInvestigation : AsyncPSCmdlet {
    /// <para>Directory containing manifest.json and its retained evidence.</para>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public string Path { get; set; } = string.Empty;
    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        WriteObject(EventInvestigationSession.Open(FileSystemPathAttribute.Resolve(SessionState, Path), CancelToken), false);
        return Task.CompletedTask;
    }
}

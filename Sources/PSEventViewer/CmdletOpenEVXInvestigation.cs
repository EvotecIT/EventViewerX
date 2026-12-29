namespace PSEventViewer;

/// <summary>Opens an investigation after verifying every retained input and output artifact.</summary>
/// <example>
///   <summary>Check that a saved investigation is unchanged</summary>
///   <code>Open-EVXInvestigation -Path .\Case-001</code>
///   <para>Fails when a file of the investigation is missing or was changed.</para>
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

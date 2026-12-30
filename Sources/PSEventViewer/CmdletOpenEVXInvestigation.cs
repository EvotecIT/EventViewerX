namespace PSEventViewer;

/// <summary>Opens a saved investigation after checking every file in it.</summary>
/// <para>Compares each file that the manifest lists with its checksum. The manifest itself is not signed, so a change to it is not noticed.</para>
/// <example>
///   <summary>Check the files of a saved investigation</summary>
///   <code>Open-EVXInvestigation -Path .\Case-001</code>
///   <para>Fails when a file that the manifest lists is missing or was changed.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Open-EVXInvestigation.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXInvestigation.md">Export-EVXInvestigation</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXInvestigation.md">Invoke-EVXInvestigation</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Investigations.md">Investigations guide</seealso>
[Cmdlet(VerbsCommon.Open, "EVXInvestigation")]
[OutputType(typeof(EventInvestigationSession))]
public sealed class CmdletOpenEVXInvestigation : AsyncPSCmdlet {
    /// <para>Folder of the investigation, with its manifest.json.</para>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true)]
    public string Path { get; set; } = string.Empty;
    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        WriteObject(EventInvestigationSession.Open(FileSystemPathAttribute.Resolve(SessionState, Path), CancelToken), false);
        return Task.CompletedTask;
    }
}

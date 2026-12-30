using System.Globalization;

namespace PSEventViewer;

/// <summary>Saves the message texts beside an exported EVTX file, so it can be read on other computers.</summary>
/// <para>Creates a LocaleMetaData folder beside the file. Copy that folder together with the file to computers that do not have the program that wrote the events.</para>
/// <example>
///   <summary>Archive English provider resources</summary>
///   <code>Update-EVXLogArchive -Path C:\Exports\Security.evtx -Culture en-US</code>
///   <para>Archives message resources through EvtArchiveExportedLog while preserving the exported log.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Update-EVXLogArchive.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Export-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(
    VerbsData.Update,
    "EVXLogArchive",
    SupportsShouldProcess = true)]
[OutputType(typeof(FileInfo))]
public sealed class CmdletUpdateEVXLogArchive : AsyncPSCmdlet {
    /// <summary>Exported EVTX files to update.</summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true)]
    [Alias("FullName")]
    [FileSystemPath]
    public string[] Path { get; set; } =
        Array.Empty<string>();

    /// <summary>Provider resource culture. Windows chooses a locale when omitted.</summary>
    [Parameter]
    public CultureInfo? Culture { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        foreach (string path in Path
                     .Select(static value =>
                         value?.Trim() ?? string.Empty)
                     .Where(static value =>
                         value.Length > 0)
                     .Distinct(
                         StringComparer.OrdinalIgnoreCase)) {
            string absolutePath =
                System.IO.Path.GetFullPath(
                    path.Trim('"', '\''));
            if (!ShouldProcess(
                    absolutePath,
                    "Archive companion provider resources")) {
                continue;
            }
            EventLogArchive.ArchiveResources(
                absolutePath,
                Culture,
                CancelToken);
            WriteObject(new FileInfo(absolutePath));
        }
        return Task.CompletedTask;
    }
}

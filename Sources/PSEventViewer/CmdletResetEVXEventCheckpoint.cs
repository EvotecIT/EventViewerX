using System.Management.Automation;
using System.Threading.Tasks;

namespace PSEventViewer;

/// <summary>Makes the next Get-EVXEvent run with a record ID file start from the beginning.</summary>
/// <para>Use it instead of deleting the file: the position is also kept in a .state.json file beside it, and a query that is still running could write its old position back.</para>
/// <example>
///   <summary>Reset every checkpoint in a file</summary>
///   <code>Reset-EVXEventCheckpoint -Path C:\State\security.json</code>
///   <para>Starts a new generation for every checkpoint key stored in the file.</para>
/// </example>
/// <example>
///   <summary>Reset one position and see its files</summary>
///   <code>Reset-EVXEventCheckpoint -Path C:\State\security.json -Key security-failures -PassThru</code>
///   <para>Resets only this key, and returns the paths of the files.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Reset-EVXEventCheckpoint.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Reset, "EVXEventCheckpoint", SupportsShouldProcess = true)]
[OutputType(typeof(EventCheckpointSnapshot))]
public sealed class CmdletResetEVXEventCheckpoint : AsyncPSCmdlet {
    /// <summary>Compatibility checkpoint path supplied to Get-EVXEvent as RecordIdFile.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    [Alias("RecordIdFile")]
    [ValidateNotNullOrEmpty]
    [FileSystemPath]
    public string Path { get; set; } = string.Empty;

    /// <summary>Optional checkpoint key. The exact key and its existing per-source derived keys start new generations. When omitted, every existing key starts a new generation.</summary>
    [Parameter(Position = 1)]
    [Alias("RecordIdKey")]
    [ValidateNotNullOrEmpty]
    public string? Key { get; set; }

    /// <summary>Returns the positions that are left, and the paths of the files.</summary>
    [Parameter]
    public SwitchParameter PassThru { get; set; }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        string target = Key == null ? Path : $"{Path} [{Key}]";
        if (!File.Exists(Path) && !File.Exists(EventCheckpointStore.GetStateFilePath(Path))) {
            WriteError(new ErrorRecord(new FileNotFoundException($"There is no checkpoint file '{Path}', so nothing was reset.", Path),
                "EVXEventCheckpointNotFound", ErrorCategory.ObjectNotFound, target));
            return Task.CompletedTask;
        }
        if (!ShouldProcess(target, "Reset event checkpoint generation")) {
            return Task.CompletedTask;
        }

        try {
            string? key = Key?.Trim();
            if (key != null && !EventCheckpointStore.Load(Path).Checkpoints.Keys.Any(name =>
                    name.Equals(key, StringComparison.OrdinalIgnoreCase) || name.StartsWith(key + "|", StringComparison.OrdinalIgnoreCase))) {
                WriteWarning($"'{Path}' has no checkpoint '{Key}' yet.");
            }
            EventCheckpointSnapshot snapshot = EventCheckpointStore.Reset(Path, Key);
            if (PassThru) {
                WriteObject(snapshot);
            }
        } catch (Exception ex) {
            WriteError(new ErrorRecord(
                ex,
                "ResetEVXEventCheckpointFailed",
                ex is UnauthorizedAccessException ? ErrorCategory.PermissionDenied : ErrorCategory.WriteError,
                target));
        }
        return Task.CompletedTask;
    }
}

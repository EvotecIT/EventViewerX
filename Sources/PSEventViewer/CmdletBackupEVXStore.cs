namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Creates a consistent validated EventViewerX store backup.</para>
/// <para type="description">Uses SQLite snapshot semantics, validates the generated database, and returns its size and SHA-256 checksum.</para>
/// </summary>
/// <example>
///   <summary>Create a portable backup</summary>
///   <code>Backup-EVXStore -Path C:\Data\events.db -Destination C:\Backups\events.db</code>
///   <para>Fails if the destination exists unless Force is supplied.</para>
/// </example>
[Cmdlet(VerbsData.Backup, "EVXStore", SupportsShouldProcess = true)]
[OutputType(typeof(EventStoreBackupResult))]
public sealed class CmdletBackupEVXStore : AsyncPSCmdlet {
    /// <summary>Live EventStore SQLite path.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    /// <summary>Destination backup database path.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    public string Destination { get; set; } = string.Empty;

    /// <summary>Atomically replaces an existing destination backup.</summary>
    [Parameter]
    public SwitchParameter Force { get; set; }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        string source = FileSystemPathAttribute.Resolve(SessionState, Path);
        string destination = FileSystemPathAttribute.Resolve(SessionState, Destination);
        new OutputFileGuard().Store("-Path", source).Output("-Destination", destination).Validate();
        if (Directory.Exists(destination)) {
            throw new PSArgumentException($"Destination '{destination}' is a folder. Add a file name.", nameof(Destination));
        }
        if (!ShouldProcess(destination, $"Back up event store '{source}'")) {
            return;
        }
        EventStoreBackupResult result = await new EventStore(source)
            .BackupAsync(destination, Force, CancelToken).ConfigureAwait(false);
        WriteObject(result, enumerateCollection: false);
    }
}

namespace PSEventViewer;

/// <summary>Backs up an event store while it is in use.</summary>
/// <para>Takes a consistent snapshot of the SQLite database, checks the copy, and returns its size and SHA-256 checksum. Collecting and reading can go on meanwhile.</para>
/// <example>
///   <summary>Create a portable backup</summary>
///   <code>Backup-EVXStore -Path C:\Data\events.db -Destination C:\Backups\events.db</code>
///   <para>Fails if the destination exists unless Force is supplied.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md">Get-EVXStoredEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md">Test-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md">Restore-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md">Invoke-EVXStoreRetention</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsData.Backup, "EVXStore", SupportsShouldProcess = true)]
[OutputType(typeof(EventStoreBackupResult))]
public sealed class CmdletBackupEVXStore : AsyncPSCmdlet {
    /// <summary>Live EventStore SQLite path.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    /// <summary>Destination backup database path.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    public string Destination { get; set; } = string.Empty;

    /// <summary>Replaces an existing backup. The old one stays until the new one is complete.</summary>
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

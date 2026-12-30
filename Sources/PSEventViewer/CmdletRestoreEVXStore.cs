namespace PSEventViewer;

/// <summary>Restores an event store from a backup.</summary>
/// <para>Checks the backup first, and puts the previous store back when the restored one does not work. A damaged store is renamed and kept. Stop everything that reads or writes the store before.</para>
/// <example>
///   <summary>Restore a known backup</summary>
///   <code>Restore-EVXStore -Path C:\Data\events.db -BackupPath C:\Backups\events.db</code>
///   <para>Prompts because the live history database is replaced.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md">Get-EVXStoredEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md">Test-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md">Backup-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md">Invoke-EVXStoreRetention</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsData.Restore, "EVXStore", SupportsShouldProcess = true, ConfirmImpact = ConfirmImpact.High)]
[OutputType(typeof(EventStoreIntegrityResult))]
public sealed class CmdletRestoreEVXStore : AsyncPSCmdlet {
    /// <summary>Live EventStore SQLite path to replace.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    /// <summary>Validated backup database path.</summary>
    [Parameter(Mandatory = true, Position = 1)]
    public string BackupPath { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        string target = FileSystemPathAttribute.Resolve(SessionState, Path);
        string backup = FileSystemPathAttribute.Resolve(SessionState, BackupPath);
        new OutputFileGuard().Input("-BackupPath", backup).Store("-Path", target).Validate();
        if (!ShouldProcess(target, $"Replace EventStore from '{backup}'")) {
            return;
        }
        EventStoreIntegrityResult result = await new EventStore(target)
            .RestoreAsync(backup, CancelToken).ConfigureAwait(false);
        if (result.DamagedStorePath != null) {
            WriteWarning($"The store was damaged and is kept as '{result.DamagedStorePath}'. Events added after the backup are not in the restored store.");
        }
        WriteObject(result, enumerateCollection: false);
    }
}

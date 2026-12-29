namespace PSEventViewer;

/// <summary>
/// <para type="synopsis">Restores an EventViewerX store from a validated backup.</para>
/// <para type="description">Validates the backup before replacement, uses an atomic recovery file, and restores the original database automatically when post-replacement validation fails. A damaged store is renamed and kept. Stop active readers and writers first.</para>
/// </summary>
/// <example>
///   <summary>Restore a known backup</summary>
///   <code>Restore-EVXStore -Path C:\Data\events.db -BackupPath C:\Backups\events.db</code>
///   <para>Prompts because the live history database is replaced.</para>
/// </example>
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

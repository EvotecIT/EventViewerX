namespace PSEventViewer;

/// <summary>Checks whether an event store is healthy.</summary>
/// <para>Runs the integrity check of SQLite and compares the structure of the store with what this version expects.</para>
/// <example>
///   <summary>Check a store before backup or analysis</summary>
///   <code>Test-EVXStore -Path C:\Data\events.db</code>
///   <para>Returns health, schema versions, row counts, database size, and any diagnostics.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md">Get-EVXStoredEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md">Backup-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md">Restore-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md">Invoke-EVXStoreRetention</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXStore")]
[OutputType(typeof(EventStoreIntegrityResult))]
public sealed class CmdletTestEVXStore : AsyncPSCmdlet {
    /// <summary>EventStore SQLite path.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        string resolved = FileSystemPathAttribute.Resolve(SessionState, Path);
        EventStoreIntegrityResult result = await new EventStore(resolved)
            .CheckIntegrityAsync(CancelToken).ConfigureAwait(false);
        WriteObject(result, enumerateCollection: false);
    }
}

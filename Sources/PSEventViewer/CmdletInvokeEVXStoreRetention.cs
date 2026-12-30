namespace PSEventViewer;

/// <summary>Deletes old events and findings from an event store.</summary>
/// <para>Events and findings have their own retention in days. With -Vacuum the file is made smaller afterwards.</para>
/// <example>
///   <summary>Retain 30 days of events and 90 days of findings</summary>
///   <code>Invoke-EVXStoreRetention -Path C:\Data\events.db -EventRetention 30 -FindingRetention 90 -Vacuum</code>
///   <para>Returns deleted row counts and database sizes before and after maintenance.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md">Get-EVXStoredEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md">Test-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md">Backup-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md">Restore-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsLifecycle.Invoke, "EVXStoreRetention", SupportsShouldProcess = true)]
[OutputType(typeof(EventStoreRetentionResult))]
public sealed class CmdletInvokeEVXStoreRetention : AsyncPSCmdlet {
    /// <summary>EventStore SQLite path.</summary>
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    /// <summary>Maximum age of events. A number means days. A shorter time can be given as hh:mm:ss.</summary>
    [Parameter]
    [Days]
    public TimeSpan? EventRetention { get; set; }

    /// <summary>Maximum age of findings. A number means days. A shorter time can be given as hh:mm:ss.</summary>
    [Parameter]
    [Days]
    public TimeSpan? FindingRetention { get; set; }

    /// <summary>Compacts free SQLite pages after rows are removed.</summary>
    [Parameter]
    public SwitchParameter Vacuum { get; set; }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        string resolved = FileSystemPathAttribute.Resolve(SessionState, Path);
        if (EventRetention == null && FindingRetention == null) {
            throw new PSArgumentException("Give EventRetention, FindingRetention or both.");
        }
        DateTime now = DateTime.UtcNow;
        string action = string.Join(" and ", new[] {
            EventRetention is TimeSpan events ? $"events before {(now - events).ToLocalTime():g}" : null,
            FindingRetention is TimeSpan findings ? $"findings before {(now - findings).ToLocalTime():g}" : null
        }.Where(static part => part != null));
        if (!ShouldProcess(resolved, $"Delete {action}")) {
            return;
        }
        EventStoreRetentionResult result = await new EventStore(resolved)
            .ApplyRetentionAsync(
                new EventStoreRetentionPolicy {
                    EventRetention = EventRetention,
                    FindingRetention = FindingRetention,
                    VacuumAfterPrune = Vacuum
                },
                now,
                CancelToken).ConfigureAwait(false);
        WriteObject(result, enumerateCollection: false);
    }
}

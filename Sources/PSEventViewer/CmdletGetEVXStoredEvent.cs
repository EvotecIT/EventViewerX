namespace PSEventViewer;

/// <summary>Reads events from an event store.</summary>
/// <para>Filters by type, computer, time and more, and returns each row as it is read, so a large history needs little memory. When MaxEvents or MaxCandidates ends the search early, the command says so.</para>
/// <example>
///   <summary>Read recent stored authentication events</summary>
///   <code>Get-EVXStoredEvent -Path C:\Data\events.db -Type ActiveDirectoryAuthentication -StartTime (Get-Date).AddDays(-1) -MaxEvents 1000</code>
///   <para>Returns at most 1000 events of the last day.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md">Test-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md">Backup-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md">Restore-EVXStore</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md">Invoke-EVXStoreRetention</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXStoredEvent")]
[OutputType(typeof(EventReportRow))]
public sealed class CmdletGetEVXStoredEvent : AsyncPSCmdlet {
    /// <summary>EventStore SQLite database path.</summary>
    [Alias("FromStore")]
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;

    /// <summary>Built-in event definitions to select.</summary>
    [Parameter]
    [Selection]
    public EventType[]? Type { get; set; }

    /// <summary>Stable built-in or custom definition names.</summary>
    [Parameter]
    [Selection]
    public string[]? DefinitionName { get; set; }

    /// <summary>Inclusive lower event-time boundary.</summary>
    [Alias("DateFrom")]
    [Parameter]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Inclusive upper event-time boundary.</summary>
    [Alias("DateTo")]
    [Parameter]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Named relative time range, such as Last24Hours.</summary>
    [Parameter]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>Exact event identifiers.</summary>
    [Alias("Id")]
    [Parameter]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>Record identifiers on the source computer.</summary>
    [Alias("RecordId")]
    [Parameter]
    [WholeNumbers]
    [Selection]
    public long[]? EventRecordId { get; set; }

    /// <summary>Provider names.</summary>
    [Alias("Source", "Provider")]
    [Parameter]
    [Selection]
    public string[]? ProviderName { get; set; }

    /// <summary>Computers that wrote the events.</summary>
    [Parameter]
    [Selection]
    public string[]? SourceComputer { get; set; }

    /// <summary>Original source channels. * and ? stand for any text.</summary>
    [Parameter]
    [Selection]
    public string[]? LogName { get; set; }

    /// <summary>Filter on the fields of the events: a simple script block, an EventPredicate, or JSON.</summary>
    [Parameter]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Where { get; set; }

    /// <summary>Maximum rows emitted; zero streams every match.</summary>
    [Parameter]
    public long MaxEvents { get; set; }

    /// <summary>Maximum candidate rows evaluated when managed filtering is needed.</summary>
    [Alias("MaxEventsScanned")]
    [Parameter]
    public long MaxCandidates { get; set; } = 100_000;

    /// <summary>Emit oldest rows first.</summary>
    [Parameter]
    public SwitchParameter Oldest { get; set; }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        string resolved = FileSystemPathAttribute.Resolve(SessionState, Path);
        var store = new EventStore(resolved);
        var query = new EventStoreQuery {
            Types = Type,
            DefinitionNames = DefinitionName,
            StartTime = StartTime,
            EndTime = EndTime,
            TimePeriod = TimePeriod,
            RecordIds = EventRecordId,
            Providers = ProviderName,
            SourceComputers = SourceComputer,
            EventIds = EventId,
            SourceLogs = LogName,
            Predicate = await StoredEventPredicate.ResolveAsync(store, Where, DefinitionName, StoredEventPredicate.BuilderFor(Type), CancelToken).ConfigureAwait(false),
            MaxEvents = MaxEvents,
            MaxCandidates = MaxCandidates,
            Oldest = Oldest.IsPresent
        };
        EventStoreRowReadResult result = await store
            .StreamRowsAsync(query, (row, _) => {
                WriteObjectWithBackpressure(row);
                return Task.CompletedTask;
            }, CancelToken).ConfigureAwait(false);
        if (!result.IsComplete) {
            WriteWarning(result.CompletenessDiagnostic ?? "The stored history read was incomplete.");
        }
    }
}

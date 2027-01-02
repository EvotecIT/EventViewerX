namespace PSEventViewer;

/// <summary>Shows which accounts and services are affected by the Kerberos RC4 hardening of domain controllers.</summary>
/// <para>Groups the events of the Key Distribution Center by domain controller, account and service, and keeps apart what will be blocked later, what is already blocked, and insecure defaults that somebody set. Only what was logged can be shown, so an empty result does not prove that a domain is ready.</para>
/// <example>
///   <summary>Assess stored KDC observations</summary>
///   <code>Get-EVXKerberosImpact -FromStore C:\Data\events.db -StartTime (Get-Date).AddDays(-7)</code>
///   <para>Reads the last seven days from an event store.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXKerberosImpact.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md">Get-EVXStoredEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Get, "EVXKerberosImpact", DefaultParameterSetName = "Store")]
[OutputType(typeof(KerberosRc4ImpactReport))]
public sealed class CmdletGetEVXKerberosImpact : AsyncPSCmdlet {
    /// <summary>EventStore SQLite database path.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Store")]
    [Selection(LeaveOutTo = "read the logs")]
    public string? FromStore { get; set; }

    /// <summary>Events from Get-EVXEvent -Type KerberosKdcRc4Audit, or a report that contains them.</summary>
    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "Report")]
    [Alias("InputObject")]
    public object? Report { get; set; }

    private readonly List<object> _events = new();

    /// <summary>Inclusive lower event-time boundary for stored history.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Inclusive upper event-time boundary for stored history.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Maximum stored rows examined; zero selects every match.</summary>
    [Parameter(ParameterSetName = "Store")]
    public long MaxEvents { get; set; }

    /// <summary>Maximum distinct impact groups retained.</summary>
    [Parameter]
    public int MaximumGroups { get; set; } = 10_000;

    /// <summary>How many event references to keep for each group.</summary>
    [Parameter]
    public int MaximumEvidencePerGroup { get; set; } = 25;

    private static readonly EventTypeProjectionPlan KdcAudit = EventTypeCatalog.CompileProjectionPlan(new[] { EventType.KerberosKdcRc4Audit });

    /// <inheritdoc />
    protected override Task EndProcessingAsync() {
        if (_events.Count > 0) {
            WriteObject(KerberosRc4ImpactEngine.Analyze(EventReportEngine.Create(_events), MaximumGroups, MaximumEvidencePerGroup), enumerateCollection: false);
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        if (ParameterSetName == "Report") {
            object? value = PowerShellEventInput.Unwrap(Report);
            if (value is EventReport report) {
                WriteObject(KerberosRc4ImpactEngine.Analyze(report, MaximumGroups, MaximumEvidencePerGroup), enumerateCollection: false);
            } else if (PowerShellEventInput.Source(value) != null) {
                // Plain events have no type yet, and only the typed ones are counted.
                _events.Add(value is EventObject plain ? EventTypeCatalog.CreateEventRule(plain, KdcAudit) ?? value : value!);
            } else {
                throw new PSArgumentException("Pipe events from Get-EVXEvent or a report from Show-EVXEvent -PassThru.", nameof(Report));
            }
            return;
        }
        string resolved = FileSystemPathAttribute.Resolve(SessionState, FromStore!);
        var query = new EventStoreQuery {
            Types = new[] { EventType.KerberosKdcRc4Audit },
            StartTime = StartTime,
            EndTime = EndTime,
            MaxEvents = MaxEvents
        };
        KerberosRc4ImpactAccumulator accumulator = KerberosRc4ImpactEngine.CreateAccumulator(
            MaximumGroups, MaximumEvidencePerGroup);
        EventStoreRowReadResult read = await new EventStore(resolved)
            .StreamRowsAsync(query, (row, _) => {
                accumulator.Add(row);
                return Task.CompletedTask;
            }, CancelToken).ConfigureAwait(false);
        WriteObject(accumulator.Complete(read.IsComplete, read.CompletenessDiagnostic), enumerateCollection: false);
    }
}

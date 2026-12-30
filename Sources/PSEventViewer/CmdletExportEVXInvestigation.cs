namespace PSEventViewer;

/// <summary>Saves the events, rules and results of an investigation together, so it can be checked and repeated later.</summary>
/// <para>Writes a copy of the input, the events that were evaluated, the rules in use and the findings to a new directory, with a manifest that lists every file and its checksum. The manifest also names the time range that was read, including the time before the incident that correlation rules need. Existing files are never overwritten.</para>
/// <example>
///   <summary>Keep the events of an incident together with the rules that were used</summary>
///   <code>Get-EVXEvent -Path .\Security.evtx -Oldest -ReadMode StructuredDataAndMessage | Export-EVXInvestigation -Path .\Case-001 -Manifest $manifest -Plan $plan -InputPath .\Security.evtx</code>
///   <para>The manifest names the time range and the query. The guide "Investigations" shows how to create it and the plan.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXInvestigation.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Open-EVXInvestigation.md">Open-EVXInvestigation</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXInvestigation.md">Invoke-EVXInvestigation</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Investigations.md">Investigations guide</seealso>
[Cmdlet(VerbsData.Export, "EVXInvestigation", SupportsShouldProcess = true, DefaultParameterSetName = "Events")]
[OutputType(typeof(EventInvestigationSession))]
public sealed class CmdletExportEVXInvestigation : AsyncPSCmdlet {
    private readonly List<EventObservation> _observations = new();
    private EventTypeProjectionPlan? _projection;
    private bool _warnedAboutFields;
    /// <para>Event from Get-EVXEvent, or observation, to save.</para>
    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "Events")]
    [Parameter(ValueFromPipeline = true, ParameterSetName = "Endpoint")]
    public object InputObject { get; set; } = null!;
    /// <para>New investigation directory.</para>
    [Parameter(Mandatory = true, Position = 0)]
    public string Path { get; set; } = string.Empty;
    /// <para>Source receipts, query identity, time range, parser versions, and execution limits.</para>
    [Parameter(Mandatory = true, ParameterSetName = "Events")]
    [Parameter(ParameterSetName = "Endpoint")]
    public EventInvestigationManifest? Manifest { get; set; }
    /// <para>Effective detection plan to retain and evaluate.</para>
    [Parameter(Mandatory = true, ParameterSetName = "Events")]
    [Parameter(ParameterSetName = "Endpoint")]
    public EventDetectionPlan? Plan { get; set; }
    /// <para>Original input files to copy and hash inside the session.</para>
    [Parameter(ParameterSetName = "Events")]
    public string[] InputPath { get; set; } = Array.Empty<string>();
    /// <para>Endpoint capture descriptors, intended join state, and finite evidence bounds. Originals are copied before parsing; commands are never executed.</para>
    [Parameter(Mandatory = true, ParameterSetName = "Endpoint")]
    public EventEndpointCapture EndpointCapture { get; set; } = null!;
    /// <para>Expected and observed collection coverage.</para>
    [Parameter]
    public EventDetectionCoverage? Coverage { get; set; }

    /// <inheritdoc />
    protected override Task BeginProcessingAsync() {
        _projection = PowerShellEventInput.Projection(Plan);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (InputObject == null) {
            if (ParameterSetName == "Endpoint") { return Task.CompletedTask; }
            throw new PSArgumentException("An event or observation is required.");
        }
        if (_observations.Count >= (Manifest?.Limits.MaximumObservations ?? 100_000)) { throw new PSArgumentException("Investigation observation limit exceeded."); }
        object? value = PowerShellEventInput.Unwrap(InputObject);
        if (!_warnedAboutFields && PowerShellEventInput.LacksFields(value)) {
            _warnedAboutFields = true;
            WriteWarning(PowerShellEventInput.WithoutFields);
        }
        _observations.Add(PowerShellEventInput.Observe(value, _projection));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override Task EndProcessingAsync() {
        string directory = FileSystemPathAttribute.Resolve(SessionState, Path);
        string[] inputs = InputPath.Select(path => FileSystemPathAttribute.Resolve(SessionState, path)).ToArray();
        if (ShouldProcess(directory, "Create reproducible event investigation")) {
            if (ParameterSetName == "Endpoint") {
                // Clone before resolving provider paths so the caller's capture object stays unchanged.
                var capture = new EventEndpointCapture {
                    Inputs = EndpointCapture.Inputs.Select(input => new EventEndpointInput { Path = FileSystemPathAttribute.Resolve(SessionState, input.Path),
                        Kind = input.Kind, Device = input.Device, ExecutionContext = input.ExecutionContext, CapturedAt = input.CapturedAt, UtcOffset = input.UtcOffset }).ToArray(),
                    ExpectedJoin = EndpointCapture.ExpectedJoin, MaximumRecords = EndpointCapture.MaximumRecords,
                    MaximumInputBytes = EndpointCapture.MaximumInputBytes, MaximumRecordBytes = EndpointCapture.MaximumRecordBytes
                };
                WriteObject(EventInvestigationSession.CreateEndpoint(directory, capture, Manifest, _observations, Plan, Coverage, CancelToken), false);
            } else { WriteObject(EventInvestigationSession.Create(directory, Manifest!, _observations, Plan!, inputs, Coverage, CancelToken), false); }
        }
        return Task.CompletedTask;
    }
}

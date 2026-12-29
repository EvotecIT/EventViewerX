namespace PSEventViewer;

/// <summary>Compares detection pack content or previews changes against bounded historical observations.</summary>
/// <example>
///   <summary>See which findings a changed pack adds or removes</summary>
///   <code>Get-EVXEvent -Path .\Security.evtx -ReadMode StructuredDataAndMessage | Compare-EVXDetectionPack -Previous $oldPack -Current $newPack -Historical</code>
///   <para>Runs both packs on the same events.</para>
/// </example>
[Cmdlet(VerbsData.Compare, "EVXDetectionPack")]
[OutputType(typeof(EventDetectionPackComparison))]
[OutputType(typeof(EventDetectionImpactPreview))]
public sealed class CmdletCompareEVXDetectionPack : AsyncPSCmdlet {
    private readonly List<EventObservation> _observations = new();
    private EventTypeProjectionPlan? _projection;
    private bool _warnedAboutFields;
    /// <para>Original version of the pack.</para>
    [Parameter(Mandatory = true)]
    public EventDetectionPack Previous { get; set; } = null!;
    /// <para>Proposed version of the pack.</para>
    [Parameter(Mandatory = true)]
    public EventDetectionPack Current { get; set; } = null!;
    /// <para>Evaluates both versions against the same historical sample instead of comparing definitions only.</para>
    [Parameter]
    public SwitchParameter Historical { get; set; }
    /// <para>Event from Get-EVXEvent, or observation, to compare both versions with.</para>
    [Parameter(ValueFromPipeline = true)]
    public object? InputObject { get; set; }
    /// <para>Maximum historical observations retained for comparison.</para>
    [Parameter]
    [ValidateRange(1, int.MaxValue - 1)]
    public int MaximumObservations { get; set; } = 10000;
    /// <para>Maximum findings retained from each plan.</para>
    [Parameter]
    [ValidateRange(1, int.MaxValue - 1)]
    public int MaximumFindings { get; set; } = 100000;
    /// <para>Coverage and evaluator bounds shared by both versions.</para>
    [Parameter]
    public EventDetectionEngineOptions? Options { get; set; }
    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        if (InputObject != null) {
            if (!Historical) { throw new PSArgumentException("Historical is required when supplying observations."); }
            if (_observations.Count > MaximumObservations) { return Task.CompletedTask; }
            object? value = PowerShellEventInput.Unwrap(InputObject);
            if (!_warnedAboutFields && PowerShellEventInput.LacksFields(value)) {
                _warnedAboutFields = true;
                WriteWarning(PowerShellEventInput.WithoutFields);
            }
            if (_observations.Count == 0) {
                // A rule can need other event types in the new version, so both versions count.
                EventType[] types = EventDetectionPlan.Compile(Previous.GetRules()).RequiredEventTypes
                    .Union(EventDetectionPlan.Compile(Current.GetRules()).RequiredEventTypes).ToArray();
                _projection = types.Length == 0 ? null : EventTypeCatalog.CompileProjectionPlan(types);
            }
            _observations.Add(PowerShellEventInput.Observe(value, _projection));
        }
        return Task.CompletedTask;
    }
    /// <inheritdoc />
    protected override Task EndProcessingAsync() {
        WriteObject(Historical ? EventDetectionEngine.PreviewChanges(_observations,
            EventDetectionPlan.Compile(Previous.GetRules()), EventDetectionPlan.Compile(Current.GetRules()),
            Options, MaximumObservations, MaximumFindings, CancelToken) : Previous.CompareTo(Current), false);
        return Task.CompletedTask;
    }
}

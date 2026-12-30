namespace PSEventViewer;

/// <summary>Compares two versions of a detection pack.</summary>
/// <para>Lists the rules that were added, removed or changed. With -Historical and events from the pipeline it also runs both versions on the same events and shows which findings would appear or disappear, so a change can be judged before it is used.</para>
/// <example>
///   <summary>See which findings a changed pack adds or removes</summary>
///   <code>Get-EVXEvent -Path .\Security.evtx -ReadMode StructuredDataAndMessage | Compare-EVXDetectionPack -Previous $oldPack -Current $newPack -Historical</code>
///   <para>Runs both packs on the same events.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md">Get-EVXDetectionCoverage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsData.Compare, "EVXDetectionPack")]
[OutputType(typeof(EventDetectionPackComparison))]
[OutputType(typeof(EventDetectionImpactPreview))]
public sealed class CmdletCompareEVXDetectionPack : AsyncPSCmdlet {
    private readonly List<EventObservation> _before = new();
    private readonly List<EventObservation> _after = new();
    private EventDetectionPlan? _previousPlan;
    private EventDetectionPlan? _currentPlan;
    private EventTypeProjectionPlan? _previousProjection;
    private EventTypeProjectionPlan? _currentProjection;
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
            if (_before.Count > MaximumObservations) { return Task.CompletedTask; }
            object? value = PowerShellEventInput.Unwrap(InputObject);
            if (!_warnedAboutFields && PowerShellEventInput.LacksFields(value)) {
                _warnedAboutFields = true;
                WriteWarning(PowerShellEventInput.WithoutFields);
            }
            if (_before.Count == 0) {
                CompilePlans();
                _previousProjection = PowerShellEventInput.Projection(_previousPlan);
                _currentProjection = PowerShellEventInput.Projection(_currentPlan);
            }
            // A rule can need another event type in the new version, and an event has only one.
            _before.Add(PowerShellEventInput.Observe(value, _previousProjection));
            _after.Add(PowerShellEventInput.Observe(value, _currentProjection));
        }
        return Task.CompletedTask;
    }
    /// <inheritdoc />
    protected override Task EndProcessingAsync() {
        if (Historical) {
            CompilePlans();
            WriteObject(EventDetectionEngine.PreviewChanges(_before, _after, _previousPlan!, _currentPlan!,
                Options, MaximumObservations, MaximumFindings, CancelToken), false);
        } else { WriteObject(Previous.CompareTo(Current), false); }
        return Task.CompletedTask;
    }

    private void CompilePlans() {
        _previousPlan ??= EventDetectionPlan.Compile(Previous.GetRules());
        _currentPlan ??= EventDetectionPlan.Compile(Current.GetRules());
    }
}

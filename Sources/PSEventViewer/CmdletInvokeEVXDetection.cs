namespace PSEventViewer;

/// <summary>Looks for suspicious activity in events, with built-in rules, your own rules or Sigma rules.</summary>
/// <para>Returns findings that say what was found, how serious it is, which events prove it and which rule found it. Some rules look at a single event, others at many together, such as one address that fails to sign in to many accounts.</para>
/// <para>Pipe events from Get-EVXEvent, or read them from an event store with FromStore. A store is optional.</para>
/// <example>
///   <summary>Run the built-in detections</summary>
///   <code>Get-EVXEvent -Type ActiveDirectoryAuthentication -TimePeriod Last24Hours -Oldest | Invoke-EVXDetection</code>
///   <para>Checks the sign-ins of the last day with all built-in rules and returns the findings.</para>
/// </example>
/// <example>
///   <summary>Look for activity in an event store</summary>
///   <code>Invoke-EVXDetection -FromStore C:\Data\events.db -StartTime (Get-Date).AddHours(-1)</code>
///   <para>Returns the findings of the last hour. Earlier events in the store are read too, because some rules need what happened before.</para>
/// </example>
/// <example>
///   <summary>Apply environment tuning</summary>
///   <code>$tuning = [EventViewerX.EventDetectionTuningBuilder]::new().Disable('EVX-AUTH-0003').Build(); Get-EVXEvent -Type ActiveDirectoryAuthentication -Oldest | Invoke-EVXDetection -Tuning $tuning</code>
///   <para>Disables a rule without changing the versioned pack content.</para>
/// </example>
/// <example>
///   <summary>Explain the effective plan</summary>
///   <code>Invoke-EVXDetection -Explain</code>
///   <para>Shows which events each rule reads and what it needs, without reading any.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md">Get-EVXDetectionCoverage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsLifecycle.Invoke, "EVXDetection")]
[OutputType(typeof(EventDetectionFinding))]
[OutputType(typeof(EventDetectionPlanExplanation))]
[OutputType(typeof(EventDecisionReportSnapshot))]
[OutputType(typeof(EventDetectionRuleTrace))]
public sealed partial class CmdletInvokeEVXDetection : AsyncPSCmdlet {
    private bool _warnedAboutFields;
    private readonly List<EventObject> _events = new();
    private EventDetectionInput? _input;
    private EventDetectionPlan? _plan;
    private List<EventDetectionPack> _packs = new();
    private EventTypeProjectionPlan? _projection;
    // Only these outputs show events that no rule matches.
    private bool NeedsEveryEvent => Explain || Trace || ReportKind.HasValue;

    /// <summary>Event from Get-EVXEvent to check.</summary>
    [Parameter(ValueFromPipeline = true)]
    public object? InputObject { get; set; }

    /// <summary>Optional EventStore database used as the historical source instead of pipeline input.</summary>
    [Parameter]
    [Selection(LeaveOutTo = "read the logs")]
    public string? FromStore { get; set; }

    /// <summary>UTC or local lower boundary for findings. Rules that count or connect events still use the earlier ones.</summary>
    [Parameter]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>UTC or local upper boundary for the events.</summary>
    [Parameter]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Your own rules. Without Rule and Pack, the built-in packs are used. Empty lists alone are an error unless IncludeBuiltIn is set.</summary>
    [Parameter]
    public IEventDetectionRule[] Rule { get; set; } = Array.Empty<IEventDetectionRule>();

    /// <summary>Packs to use, such as imported Sigma rules. Without Rule and Pack, the built-in packs are used. Empty lists alone are an error unless IncludeBuiltIn is set.</summary>
    [Parameter]
    public EventDetectionPack[] Pack { get; set; } = Array.Empty<EventDetectionPack>();

    /// <summary>Uses the built-in packs too when Rule or Pack is given.</summary>
    [Parameter]
    public SwitchParameter IncludeBuiltIn { get; set; }

    /// <summary>Environment-specific disables, severity changes, thresholds, and suppressions.</summary>
    [Parameter]
    public EventDetectionTuning? Tuning { get; set; }

    /// <summary>Expected and successfully collected source scope attached to every finding.</summary>
    [Parameter]
    public EventDetectionCoverage? Coverage { get; set; }

    /// <summary>Returns the effective compiled plan without evaluating input.</summary>
    [Parameter]
    public SwitchParameter Explain { get; set; }

    /// <summary>Returns a per-observation rule decision trace instead of findings.</summary>
    [Parameter]
    public SwitchParameter Trace { get; set; }

    /// <summary>Returns one decision-oriented report snapshot instead of individual findings.</summary>
    [Parameter]
    public EventDecisionReportKind? ReportKind { get; set; }

    /// <summary>Maximum observations evaluated. Zero is unlimited.</summary>
    [Parameter]
    [ValidateRange(0, long.MaxValue)]
    public long MaximumObservations { get; set; } = EventDetectionLimits.MaximumObservations;

    /// <summary>Maximum stored candidate rows inspected before exact evaluation.</summary>
    [Parameter]
    [Alias("MaxEventsScanned")]
    [ValidateRange(0, long.MaxValue)]
    public long MaximumCandidates { get; set; } = 1000000;

    /// <summary>Maximum active correlation groups.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumGroups { get; set; } = EventDetectionLimits.MaximumGroups;

    /// <summary>Maximum observations retained across correlation state.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumStateObservations { get; set; } = EventDetectionLimits.MaximumStateObservations;

    /// <summary>Maximum estimated correlation-state bytes.</summary>
    [Parameter]
    [ValidateRange(1, long.MaxValue)]
    public long MaximumStateBytes { get; set; } = EventDetectionLimits.MaximumStateBytes;

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        object? value = PowerShellEventInput.Unwrap(InputObject);
        if (!_warnedAboutFields && PowerShellEventInput.LacksFields(value)) {
            _warnedAboutFields = true;
            WriteWarning(PowerShellEventInput.WithoutFields);
        }
        if (Stream) {
            ProcessStreaming(value);
            return Task.CompletedTask;
        }
        EventObject? source = value is null ? null : PowerShellEventInput.Source(value) ??
            throw PowerShellEventInput.Unsupported(value);
        // Later events must not use up MaximumObservations. Earlier ones still count for rules that combine several events.
        if (source != null && EndTime.HasValue && source.TimeCreated.ToUniversalTime() > EndTime.Value.ToUniversalTime()) {
            return Task.CompletedTask;
        }
        if (source != null && !NeedsEveryEvent && string.IsNullOrWhiteSpace(FromStore)) {
            AddForRules(source);
        } else if (source != null && (MaximumObservations == 0 || _events.Count <= MaximumObservations)) {
            _events.Add(source);
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task EndProcessingAsync() {
        if (Stream) {
            CompleteStreaming();
            return;
        }
        (EventDetectionPlan plan, List<EventDetectionPack> packs) = _plan == null ? CompilePlan() : (_plan, _packs);
        if (Explain) {
            WriteObject(plan.Explain(), enumerateCollection: false);
            return;
        }
        await EvaluateMaterializedAsync(plan, packs).ConfigureAwait(false);
    }

    /// <summary>
    /// Refuses an empty list, for example of a rule set without a supported rule. The built-in packs would run instead.
    /// </summary>
    private void ValidateExplicitContent() {
        Rule ??= Array.Empty<IEventDetectionRule>();
        Pack ??= Array.Empty<EventDetectionPack>();
        bool isExplicit = MyInvocation.BoundParameters.ContainsKey(nameof(Rule)) ||
            MyInvocation.BoundParameters.ContainsKey(nameof(Pack));
        if (isExplicit && Rule.Length == 0 && Pack.Length == 0 && !IncludeBuiltIn) {
            throw new PSArgumentException(
                "Rule and Pack contain no detection rule. Omit both, or add IncludeBuiltIn, to run the built-in packs.");
        }
    }

    /// <summary>Keeps an event only when a rule can use it, so that a large input needs little memory.</summary>
    private void AddForRules(EventObject source) {
        if (_input == null) {
            (_plan, _packs) = CompilePlan();
            _projection = _plan.RequiredEventTypes.Count == 0 ? null : EventTypeCatalog.CompileProjectionPlan(_plan.RequiredEventTypes);
            _input = new EventDetectionInput(_plan, CreateOptions(Coverage ?? EventDetectionCoverage.Unknown()), keepAll: false);
        }
        _input.Add(source, _projection);
    }

    private EventDetectionEngineOptions CreateOptions(EventDetectionCoverage coverage) => new EventDetectionEngineOptions(
        maximumObservations: MaximumObservations,
        maximumGroups: MaximumGroups,
        maximumStateObservations: MaximumStateObservations,
        maximumStateBytes: MaximumStateBytes,
        coverage: coverage).WithAbsenceWindow(AbsenceWindow);

    private (EventDetectionPlan Plan, List<EventDetectionPack> Packs) CompilePlan() {
        var rules = new List<IEventDetectionRule>();
        var packs = new List<EventDetectionPack>();
        bool explicitContent = Rule.Length > 0 || Pack.Length > 0;
        if (!explicitContent || IncludeBuiltIn) {
            EventDetectionPack[] builtIn = EventDetectionCatalog.GetBuiltInPacks().ToArray();
            packs.AddRange(builtIn);
            rules.AddRange(builtIn.SelectMany(static pack => pack.GetRules()));
        }
        rules.AddRange(Rule);
        foreach (EventDetectionPack pack in Pack) {
            if (pack == null) {
                throw new PSArgumentException("Pack cannot contain null values.", nameof(Pack));
            }
            packs.Add(pack);
            rules.AddRange(pack.GetRules());
        }
        if (Tuning != null) {
            var known = new HashSet<string>(rules.Select(static rule => rule.Definition.RuleId), StringComparer.OrdinalIgnoreCase);
            string[] unknown = Tuning.DisabledRuleIds.Concat(Tuning.SeverityOverrides.Keys).Concat(Tuning.ThresholdOverrides.Keys)
                .Concat(Tuning.Suppressions.Select(static item => item.RuleId))
                .Where(id => !known.Contains(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (unknown.Length > 0) { WriteWarning($"Tuning names rules that are not used here: {string.Join(", ", unknown)}."); }
        }
        EventDetectionPlan plan = EventDetectionPlan.Compile(rules, Tuning);
        return (plan, packs);
    }

    private async Task EvaluateMaterializedAsync(EventDetectionPlan plan, List<EventDetectionPack> packs) {
        if (!string.IsNullOrWhiteSpace(FromStore) && _events.Count > 0) {
            throw new PSArgumentException("FromStore cannot be combined with pipeline InputObject values.", nameof(FromStore));
        }
        string? storePath = string.IsNullOrWhiteSpace(FromStore)
            ? null
            : FileSystemPathAttribute.Resolve(SessionState, FromStore!);
        EventDetectionCoverage effectiveCoverage = Coverage ?? (storePath == null
            ? EventDetectionCoverage.Unknown()
            : EventDetectionCoverage.Create(
                expectedTargets: new[] { storePath },
                observedTargets: new[] { storePath },
                failures: new[] {
                    "Stored history ingestion coverage was not supplied. Pass Coverage before treating an empty historical result as clean."
                }));
        EventDetectionEngineOptions options = CreateOptions(effectiveCoverage);
        EventDetectionExecutionResult execution = _input != null
            ? _input.Evaluate(effectiveCoverage, CancelToken).From(StartTime?.ToUniversalTime())
            : storePath == null
            ? EventDetectionEngine.Evaluate(_events, plan, options, CancelToken)
                .From(StartTime?.ToUniversalTime())
            : await new EventStore(storePath).EvaluateDetectionAsync(
                new EventStoreQuery {
                    StartTime = StartTime,
                    EndTime = EndTime,
                    MaxEvents = MaximumObservations,
                    MaxCandidates = MaximumCandidates,
                    Oldest = true
                },
                plan,
                options,
                CancelToken).ConfigureAwait(false);
        if (Trace) {
            if (ReportKind.HasValue) {
                throw new PSArgumentException("Trace and ReportKind are mutually exclusive.");
            }
            foreach (EventObservation observation in execution.Observations) {
                foreach (EventDetectionRuleTrace trace in EventDetectionEngine.Explain(
                             observation,
                             plan,
                             execution.Coverage)) {
                    WriteObject(trace, enumerateCollection: false);
                }
            }
            return;
        }
        if (ReportKind.HasValue) {
            EventDecisionReportSnapshot report = EventDecisionReportEngine.Create(
                ReportKind.Value,
                execution.Observations,
                execution.Findings,
                packs,
                new EventDetectionReportOptions(
                    queryOwner: storePath == null ? "PowerShell pipeline" : "EventStore historical query",
                    usedStorageHistory: storePath != null,
                    coverage: execution.Coverage));
            WriteObject(report, enumerateCollection: false);
            return;
        }
        foreach (EventDetectionFinding finding in execution.Findings) {
            WriteObject(finding, enumerateCollection: false);
        }
        if (execution.Findings.Count == 0 && storePath != null && Coverage == null) {
            WriteWarning("Nothing was found in the store. It can't tell whether all the events that the rules need were ever stored. Use -Coverage to state what was collected.");
        }
    }
}

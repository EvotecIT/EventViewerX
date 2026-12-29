namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddReadiness() {
        Add(static () => new ResultView<EventReadinessReport>("Readiness").AsList()
            .Verdict("Result", static x => x.IsReady ? ResultState.Good("Ready") : x.RequiredFailures.Count > 0 ? ResultState.Bad("Not ready") : ResultState.Warning("Not confirmed"))
            .Counting(static x => new ResultProblem[] {
                new(ResultTone.Bad, x.RequiredFailures.Count, "required check failed", "required checks failed"),
                new(ResultTone.Warning, x.UnknownRequiredChecks.Count, "not confirmed", "not confirmed")
            })
            .Text("Scenario", static x => x.Scenario == EventReadinessScenario.None ? null : x.Scenario)
            .Text("Event types", x => x.RequestedTypes, wide: true)
            .Text("Computers", static x => x.Targets.Select(static target => target.ComputerName), wide: true)
            .Detail("Took", static x => x.Duration)
            .Section("Checks", static x => x.Checks.OrderBy(static check => Order(check.Status)), "Nothing was checked."));
        Add(static () => new ResultView<EventReadinessCheckResult>("Check")
            .Verdict("Status", static x => x.Status switch {
                EventReadinessStatus.Pass => ResultState.Good("Pass"),
                EventReadinessStatus.Warning => ResultState.Warning("Warning"),
                // A check that is not required never stops anything.
                EventReadinessStatus.Fail => x.Required ? ResultState.Bad("Fail") : ResultState.Warning("Fail (optional)"),
                EventReadinessStatus.Unknown => ResultState.Warning("Unknown"),
                _ => ResultState.Quiet("Skipped")
            })
            .Text("Check", x => x.Check)
            .Text("Target", x => x.Target)
            .Text("Evidence", x => x.Evidence, wide: true)
            // Advice for a check that passed only hides the advice that matters.
            .Text("Remediation", static x => x.Status is EventReadinessStatus.Pass or EventReadinessStatus.Skipped ? null : x.Remediation, wide: true));
        Add(static () => new ResultView<CollectorReadinessStatus>("Event collector").AsList()
            .Verdict("Result", static x => ResultState.Of(x.IsReady, "Ready", "Not ready"))
            .Counting(static x => new ResultProblem[] { new(ResultTone.Bad, x.Issues.Count, "issue") })
            .Computer(x => x.MachineName)
            .Section("Checks", CollectorChecks)
            .Because(static x => x.Issues, "Issues"));
        Add(static () => new ResultView<EventForwardingCheckResult>("Computer")
            .Text("Name", x => x.Computer, wide: true)
            .Verdict("State", static x => x.State switch {
                EventForwardingState.Working => ResultState.Good("Working"),
                EventForwardingState.Problem => ResultState.Bad("Problem"),
                EventForwardingState.Waiting => ResultState.Warning("Waiting"),
                _ => ResultState.Warning("Unknown")
            })
            .Text("Last contact", static x => x.LastContact?.LocalDateTime)
            .Text("Last event", x => x.LastEvent)
            .Text("Events per hour", x => x.EventsPerHour)
            .Text("Problem", x => x.Problem, wide: true)
            .Text("Fix", x => x.Fix, wide: true)
            .Text("Subscription", x => x.Subscription));
        Add(static () => new ResultView<EventForwardingOverviewResult>("Computer")
            .Text("Computer", x => x.Computer, wide: true)
            .Text("Collector", x => x.Collector, wide: true)
            .Verdict("State", static x => x.State switch {
                EventForwardingState.Working => ResultState.Good("Working"),
                EventForwardingState.Problem => ResultState.Bad("Problem"),
                EventForwardingState.Waiting => ResultState.Warning("Waiting"),
                EventForwardingState.NotSetUp => ResultState.Quiet("Not set up"),
                _ => ResultState.Warning("Unknown")
            })
            .Text("Subscriptions", static x => string.Join(", ", x.Subscriptions))
            .Text("Since", x => x.SubscribedSince)
            .Text("Problem", x => x.Problem, wide: true)
            .Text("Fix", x => x.Fix, wide: true));
        Add(static () => new ResultView<EventForwardingChange>("Target")
            .Text("Target", x => x.Target, wide: true)
            .Verdict("Result", static x => x.Changed ? ResultState.Good("Changed") : ResultState.Quiet("No change needed"))
            .Text("Changes", static x => string.Join("; ", x.Changes), wide: true));
        Add(static () => new ResultView<CollectorCheck>("Check")
            .State("Status", static x => x.State)
            .Text("Check", static x => x.Name)
            .Text("Evidence", static x => x.Evidence, wide: true));
        Add(static () => new ResultView<EventTargetDiscoveryResult>("Targets", "Target searches").AsList()
            .Verdict("Result", static x => x.IsComplete ? ResultState.Good("Complete") : x.Targets.Count == 0 ? ResultState.Bad("Failed") : ResultState.Warning("Incomplete"))
            .Counting(static x => new ResultProblem[] { new(ResultTone.Bad, x.Failures.Count, "failure") })
            .Text("Scope", static x => EventViewText.Words(x.Scope.ToString()) + (string.IsNullOrEmpty(x.RequestedName) ? string.Empty : " " + x.RequestedName))
            .Detail("Took", static x => x.Duration)
            .Section("Failures", static x => x.Failures)
            .Section("Computers", static x => x.Targets, "No computers found."));
        Add(static () => new ResultView<EventTargetInfo>("Computer")
            .Text("Name", x => x.ComputerName, wide: true)
            .Text("Kind", static x => x.Kind)
            .Text("Domain", x => x.DomainName)
            .Text("Site", x => x.SiteName)
            .Text("Global catalog", static x => x.IsGlobalCatalog));
        Add(static () => new ResultView<EventTargetDiscoveryFailure>("Failure")
            .State("Problem", static x => ResultState.Bad(EventViewText.Words(x.Kind.ToString())))
            .Text("Scope", x => x.Scope)
            .Text("Stage", x => x.Stage)
            .Text("Message", x => x.Message, wide: true));
        Add(static () => new ResultView<EventTargetDomainResult>("Domain")
            .Text("Domain", x => x.DomainName, wide: true)
            .Verdict("Result", static x => ResultState.Of(x.Succeeded, "Complete", "Incomplete", ResultTone.Warning))
            .Text("Forest", x => x.ForestName)
            .Number("Computers", static x => x.Targets.Count)
            .Text("Failure", static x => x.Failures.FirstOrDefault()?.Message, wide: true));
        Add(static () => new ResultView<CollectorSubscriptionSnapshot>("Subscription")
            .Text("Name", x => x.SubscriptionName, wide: true)
            .Verdict("State", static x => x.IsEnabled == false ? ResultState.Quiet("Disabled")
                : x.RuntimeStatus is { } status ? status.IsHealthy ? ResultState.Good("Active") : ResultState.Bad(status.Status is "" or "Active" ? "Has errors" : EventViewText.Words(status.Status))
                : x.IsEnabled == true ? new ResultState("Enabled", ResultTone.Plain) : ResultState.Warning("Unknown"))
            .Number("Sources", static x => x.RuntimeStatus?.Sources.Count)
            .Number("Queries", x => x.QueryCount)
            .Text("Writes to", x => x.DestinationLog)
            .Text("Delivery", x => x.DeliveryMode)
            .Computer(x => x.MachineName)
            .Text("Last error", static x => x.RuntimeStatus?.ErrorMessage, wide: true)
            .Detail("Description", static x => x.Description)
            .Detail("Content", static x => x.ContentFormat)
            .Section("Sources", static x => x.RuntimeStatus?.Sources ?? Array.Empty<CollectorSubscriptionSourceRuntimeStatus>()));
        Add(static () => new ResultView<CollectorSubscriptionSourceRuntimeStatus>("Source")
            .Text("Computer", x => x.Address, wide: true)
            .Verdict("State", static x => x.IsHealthy ? ResultState.Good("Active") : ResultState.Bad(x.Status is "" or "Active" ? "Has errors" : EventViewText.Words(x.Status)))
            .Number("Events", x => x.EventsProcessed)
            .Time("Last heartbeat", static x => x.LastHeartbeatTime)
            .Text("Last error", x => x.ErrorMessage, wide: true));
        Add(static () => new ResultView<CollectorSubscriptionDefinition>("Subscription").AsList()
            .Text("Name", x => x.SubscriptionId, wide: true)
            .Verdict("State", static x => x.Enabled ? ResultState.Good("Enabled") : ResultState.Quiet("Disabled"))
            .Text("Type", static x => x.SubscriptionType)
            .Text("Sources", static x => x.Sources.Select(static source => source.Address), wide: true)
            .Text("Writes to", x => x.DestinationLog)
            .Text("Delivery", static x => x.DeliveryMode)
            .Detail("Existing events", static x => x.ReadExistingEvents ? "sent too" : "not sent")
            .Detail("Transport", static x => x.TransportName + (x.TransportPort > 0 ? " " + EventViewText.Number(x.TransportPort) : string.Empty))
            .Detail("Description", static x => x.Description));
        Add(static () => new ResultView<EventTypeRequirement>("Requirement")
            .Text("Type", x => x.Name)
            .Text("Logs", static x => Logs(x.Sources).Distinct())
            .Text("Audit policies", static x => Named(x.Prerequisites, EventRequirementKind.AuditPolicy), wide: true)
            .Text("Role", static x => Named(x.Prerequisites, EventRequirementKind.TargetRole))
            .Detail("Event IDs", static x => x.Sources.SelectMany(static source => source.EventIds).Distinct())
            .Detail("Includes", static x => x.IsComposite ? x.IncludedTypes : null)
            .Section("What it needs", static x => x.Prerequisites, "Works with the defaults of Windows."));
        Add(static () => new ResultView<EventPrerequisite>("Requirement")
            .Text("Kind", static x => x.Kind)
            .Text("Name", Named)
            .Text("Volume", static x => x.Volume == EventRequirementVolume.Unknown ? null : x.Volume)
            .Text("Description", x => x.Description, wide: true));
        Add(static () => new ResultView<EventSourceDefinition>("Source")
            .Text("Log", x => x.LogName)
            .Text("Event IDs", static x => x.EventIds.Count == 0 ? "all" : x.EventIds)
            .Text("Providers", static x => x.ProviderNames, wide: true));
    }

    private static int Order(EventReadinessStatus status) => status switch {
        EventReadinessStatus.Fail => 0,
        EventReadinessStatus.Warning => 1,
        EventReadinessStatus.Unknown => 2,
        EventReadinessStatus.Pass => 3,
        _ => 4
    };

    private static IEnumerable<CollectorCheck> CollectorChecks(CollectorReadinessStatus status) {
        static CollectorCheck Check(string name, bool good, string yes, string no, EventReadinessDiagnosticKind reason = EventReadinessDiagnosticKind.None) =>
            new(name, good ? yes : reason == EventReadinessDiagnosticKind.None ? no : no + " (" + EventViewText.Words(reason.ToString()).ToLowerInvariant() + ")", ResultState.Of(good, "Pass", "Fail"));
        return new[] {
            Check("Administrator", status.IsAdministrator, "This session is elevated", "This session is not elevated"),
            Check("Event Collector service", status.CollectorServiceRunning, "Running, start mode " + status.CollectorServiceStartMode,
                status.CollectorServiceInstalled ? "Not running, start mode " + status.CollectorServiceStartMode : "Not installed", status.CollectorServiceDiagnosticKind),
            Check("Windows Remote Management", status.WinRmServiceRunning, "Running", "Not running", status.WinRmDiagnosticKind),
            Check("WinRM listener", status.WinRmListenerAvailable, "Available", "Not available", status.WinRmListenerDiagnosticKind),
            Check("ForwardedEvents log", status.ForwardedEventsEnabled, "Enabled", status.ForwardedEventsExists ? "Disabled" : "Missing", status.ForwardedEventsDiagnosticKind)
        }.OrderBy(static check => check.State.Tone == ResultTone.Good);
    }

    private sealed class CollectorCheck {
        internal CollectorCheck(string name, string evidence, ResultState state) {
            Name = name;
            Evidence = evidence;
            State = state;
        }

        internal string Name { get; }
        internal string Evidence { get; }
        internal ResultState State { get; }
    }
}

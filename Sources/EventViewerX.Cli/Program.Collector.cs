using EventViewerX.Presentation;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static int CollectorSetup(CliArguments options) {
        bool preview = options.Has("what-if");
        string[] computers = options.GetMany("source");
        var changes = new List<EventForwardingChange>();
        bool complete = true;

        // A computer that can't be changed must not cost the others.
        bool Run(string target, Func<EventForwardingPlan> create, bool required = false) {
            try {
                EventForwardingPlan plan = create();
                if (!preview) { plan.Apply(); }
                if (!plan.IsSilent) { changes.Add(new EventForwardingChange(plan)); }
                return true;
            } catch (Exception exception) when (!required && exception is not OperationCanceledException) {
                Console.Error.WriteLine($"{target}: {exception.Message}");
                return complete = false;
            }
        }
        var workflow = new EventForwardingWorkflow((target, create) => Run(target, create), Console.Error.WriteLine);
        int Finish() {
            WriteResults(changes, options);
            return complete ? 0 : 2;
        }

        switch (options.Subcommand) {
            case "enable-forwarding":
                if (computers.Length == 0) { computers = [Environment.MachineName]; }
                string policy = CollectorSourcePolicy.BuildSubscriptionManagerValue(options.Require("collector-host"), options.Get("transport") ?? "HTTP", options.GetInt("port", 0));
                string[] logs = options.GetMany("log") is { Length: > 0 } given ? given : ["Security"];
                foreach (string computer in computers) { Run(computer, () => EventForwardingSourceManager.PlanEnable(computer, policy, logs)); }
                return Finish();
            case "forwarding":
                IReadOnlyList<EventForwardingOverviewResult> overview = EventForwardingOverview.Run(computers);
                WriteResults(overview, options);
                return overview.All(static result => result.State == EventForwardingState.Working) ? 0 : 2;
            case "disable-forwarding":
                if (computers.Length == 0) { computers = [Environment.MachineName]; }
                foreach (string computer in computers) { Run(computer, () => EventForwardingSourceManager.PlanDisable(computer, options.Get("collector-host"))); }
                return Finish();
        }

        string name = options.Require("name").Trim();
        switch (options.Subcommand) {
            case "enable" or "disable":
                Run(name, () => CollectorSubscriptionManager.PlanState(name, options.Subcommand == "enable"), required: true);
                return Finish();
            case "check":
                return WriteChecks(EventForwardingCheck.Run(name), options);
            case "add-source":
                workflow.Add(name, computers, options.Get("collector-host"), options.Has("subscription-only"));
                return Finish();
            case "remove-source":
                workflow.Remove(name, computers, options.Has("subscription-only"));
                return Finish();
            case "remove":
                // Removing one that is gone is no mistake, with or without --what-if.
                if (CollectorSubscriptionManager.GetCollectorSubscriptionSnapshot(name) != null) { Run(name, () => CollectorSubscriptionManager.PlanRemove(name), required: true); }
                return Finish();
            case "uninstall":
                workflow.Uninstall(name, options.Has("force"));
                return Finish();
        }

        string[] groups = options.GetMany("source-group");
        if (computers.Length + groups.Length == 0) {
            throw new ArgumentException("Name the computers that send events with --source, or a group with --source-group.");
        }
        EventType[] types = ParseTypes(options.GetMany("type"));
        string[] logNames = options.GetMany("log");
        if ((types.Length == 0) == (logNames.Length == 0)) { throw new ArgumentException("Use either --type or --log."); }
        if (types.Length > 0 && options.Has("event-id")) { throw new ArgumentException("--event-id is for --log. Event types choose their own event IDs."); }
        CollectorSubscriptionDefinition definition = EventForwardingSetup.CreateDefinition(
            name,
            types.Length > 0
                ? EventDefinitionCompiler.BuildQueryXml(types)
                : EventFilterCompiler.BuildChannelUnionQueryXml(logNames, EventFilterPartitioner.Partition(new EventFilter { EventIds = ParseInts(options.GetMany("event-id")) })),
            computers, groups, options.Get("collector-host"));
        definition.Description = options.Get("description");
        definition.ReadExistingEvents = options.Has("read-existing");
        definition.Validate();
        bool installed = workflow.Install(definition, computers, groups, options.Has("force"));
        if (preview || !installed) { return Finish(); }
        if (!Console.IsErrorRedirected) { Console.Error.WriteLine("Waiting for the computers to report..."); }
        IReadOnlyList<EventForwardingCheckResult> results = EventForwardingSetup.WaitForSources(name, TimeSpan.FromSeconds(options.GetInt("timeout", 120)));
        int status = WriteChecks(results, options);
        return complete ? status : 2;
    }

    private static void WriteResults<T>(IReadOnlyList<T> results, CliArguments options) where T : class {
        if (ShowsViews(options) && results.Count > 0) {
            WriteView(EventConsoleViews.Results(results.Cast<object>().ToArray()));
        } else {
            WriteJson(results);
        }
    }

    private static int WriteChecks(IReadOnlyList<EventForwardingCheckResult> results, CliArguments options) {
        WriteResults(results, options);
        return results.All(static result => result.State == EventForwardingState.Working) ? 0 : 2;
    }
}

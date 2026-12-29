using EventViewerX.Presentation;
using System.Xml.Linq;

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
                changes.Add(new EventForwardingChange(plan));
                return true;
            } catch (Exception exception) when (!required && exception is not OperationCanceledException) {
                Console.Error.WriteLine($"{target}: {exception.Message}");
                return complete = false;
            }
        }
        void Enable(string policy, IReadOnlyList<string> logs) {
            foreach (string computer in computers) { Run(computer, () => EventForwardingSourceManager.PlanEnable(computer, policy, logs)); }
        }
        // Returns the computers that need nothing more.
        string[] Disable(string name, IEnumerable<string> from) {
            string[] all = from.ToArray();
            IReadOnlyList<string> needed = EventForwardingSetup.FindStillNeeded(name, all);
            IReadOnlyList<string> collectors = CollectorSubscriptionManager.GetCollectorHostNames(name);
            return all.Where(computer => {
                if (needed.Contains(computer)) {
                    Console.Error.WriteLine($"{computer} still sends events for another subscription, so its settings stay.");
                    return true;
                }
                return Run(computer, () => EventForwardingSourceManager.PlanUndo(computer, collectors));
            }).ToArray();
        }
        int Finish() {
            WriteResults(changes, options);
            return complete ? 0 : 2;
        }

        switch (options.Subcommand) {
            case "enable-forwarding":
                if (computers.Length == 0) { computers = [Environment.MachineName]; }
                Enable(CollectorSourcePolicy.BuildSubscriptionManagerValue(options.Require("collector-host"), options.Get("transport") ?? "HTTP", options.GetInt("port", 0)), options.GetMany("log") is { Length: > 0 } logs ? logs : ["Security"]);
                return Finish();
            case "disable-forwarding":
                if (computers.Length == 0) { computers = [Environment.MachineName]; }
                foreach (string computer in computers) { Run(computer, () => EventForwardingSourceManager.PlanDisable(computer, options.Get("collector-host"))); }
                return Finish();
        }

        string name = options.Require("name");
        switch (options.Subcommand) {
            case "enable" or "disable":
                Run(name, () => CollectorSubscriptionManager.PlanState(name, options.Subcommand == "enable"), required: true);
                return Finish();
            case "check":
                return WriteChecks(EventForwardingCheck.Run(name), options);
            case "add-source":
                Run(name, () => CollectorSubscriptionManager.PlanSourceChange(name, add: computers, collectorHostName: options.Get("collector-host")), required: true);
                Enable(EventForwardingSetup.GetPolicyValue(name, options.Get("collector-host")), EventForwardingSetup.GetLogs(name));
                return Finish();
            case "remove-source":
                CollectorSubscriptionManager.PlanSourceChange(name, remove: computers);
                if (!options.Has("subscription-only")) { computers = Disable(name, computers); }
                if (computers.Length > 0) { Run(name, () => CollectorSubscriptionManager.PlanSourceChange(name, remove: computers), required: true); }
                return Finish();
            case "uninstall":
                if (CollectorSubscriptionManager.NeedsOnlyCollectorRemoval(name)) {
                    Run(Environment.MachineName, () => CollectorSubscriptionManager.PlanCollectorRemoval());
                    return Finish();
                }
                string[] listed = CollectorSubscriptionManager.GetSources(name).Where(static source => !source.IsGroup).Select(static source => source.Name).ToArray();
                string[] left = listed.Except(Disable(name, listed)).ToArray();
                if (left.Length > 0 && !options.Has("force")) {
                    Console.Error.WriteLine($"The subscription '{name}' stays, because {string.Join(", ", left)} could not be changed. Run the command again when that is solved, or use --force to remove it anyway.");
                    return Finish();
                }
                Run(name, () => CollectorSubscriptionManager.PlanRemove(name), required: true);
                Run(Environment.MachineName, () => CollectorSubscriptionManager.PlanCollectorRemoval([name]));
                return Finish();
        }

        string[] groups = options.GetMany("source-group");
        if (computers.Length + groups.Length == 0) {
            throw new ArgumentException("Name the computers that send events with --source, or a group with --source-group.");
        }
        EventType[] types = ParseTypes(options.GetMany("type"));
        string[] logNames = options.GetMany("log");
        if ((types.Length == 0) == (logNames.Length == 0)) { throw new ArgumentException("Use either --type or --log."); }
        CollectorSubscriptionDefinition definition = EventForwardingSetup.CreateDefinition(
            name,
            types.Length > 0
                ? EventDefinitionCompiler.BuildQueryXml(types)
                : EventFilterCompiler.BuildChannelUnionQueryXml(logNames, EventFilterPartitioner.Partition(new EventFilter { EventIds = ParseInts(options.GetMany("event-id")) })),
            computers, groups, options.Get("collector-host"));
        definition.Description = options.Get("description");
        definition.ReadExistingEvents = options.Has("read-existing");
        definition.Validate();
        Run(Environment.MachineName, () => CollectorSubscriptionManager.PlanCollectorSetup(), required: true);
        Run(name, () => CollectorSubscriptionManager.PlanInstall(definition, options.Has("force")), required: true);
        Enable(definition.SourceSubscriptionManagerValue!, EventForwardingCheck.LogsOf(XDocument.Parse(definition.ToXml())));
        if (groups.Length > 0) { Console.Error.WriteLine(EventForwardingSetup.DescribeGroupPolicy(definition, groups)); }
        if (preview) { return Finish(); }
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

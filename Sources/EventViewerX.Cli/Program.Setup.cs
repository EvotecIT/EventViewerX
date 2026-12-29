using System.Text.Json;
using EventViewerX.Providers;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static int Collector(CliArguments options) {
        if (options.Subcommand == "remove" && !options.Has("what-if")) {
            return WriteJson(CollectorSubscriptionManager.RemoveCollectorSubscription(options.Require("name")));
        }
        if (options.Subcommand == "readiness") {
            return WriteJson(CollectorSubscriptionManager.GetCollectorReadiness());
        }
        if (options.Subcommand == "runtime") {
            return WriteJson(CollectorSubscriptionManager.GetCollectorSubscriptionRuntimeStatus(options.Require("name")));
        }
        if (options.Subcommand == "initialize") {
            return WriteJson(CollectorSubscriptionManager.InitializeCollector(!options.Has("skip-winrm")));
        }
        if (options.Subcommand != "create") { return CollectorSetup(options); }
        EventType[] types = ParseTypes(options.GetMany("type"));
        string[] computers = options.GetMany("source");
        bool sourceInitiated = options.Has("source-initiated");
        if (!sourceInitiated && computers.Length == 0) {
            throw new ArgumentException("--source is required.");
        }
        if (sourceInitiated && computers.Length > 0) {
            throw new ArgumentException("--source cannot be used with --source-initiated; authorize source SIDs with --allowed-source-sddl.");
        }
        CollectorSubscriptionDeliveryMode deliveryMode = options.GetEnum("delivery",
            sourceInitiated ? CollectorSubscriptionDeliveryMode.Push : CollectorSubscriptionDeliveryMode.Pull);
        var definition = new CollectorSubscriptionDefinition {
            SubscriptionId = options.Require("name"),
            Description = options.Get("description") ?? $"EventViewerX {string.Join(", ", types.Select(static type => type.ToString()))}",
            Enabled = !options.Has("disabled"),
            SubscriptionType = sourceInitiated
                ? CollectorSubscriptionType.SourceInitiated
                : CollectorSubscriptionType.CollectorInitiated,
            QueryXml = EventDefinitionCompiler.BuildQueryXml(types),
            Sources = computers.Select(static computer => new CollectorSubscriptionSource(computer)).ToArray(),
            ReadExistingEvents = options.Has("read-existing"),
            DeliveryMode = deliveryMode,
            CollectorHostName = options.Get("collector-host"),
            AllowedSourceDomainComputersSddl = options.Get("allowed-source-sddl") ?? "O:NSG:NSD:(A;;GA;;;DC)(A;;GA;;;NS)",
            SourceRefreshIntervalSeconds = options.GetInt("source-refresh", 60)
        };
        definition.Validate();
        if (options.Get("output") is string output) {
            Console.WriteLine(CollectorSubscriptionManager.WriteCollectorSubscriptionDefinition(definition, output, options.Has("force")).FullName);
        }
        if (options.Has("apply")) {
            Console.WriteLine(JsonSerializer.Serialize(CollectorSubscriptionManager.ApplyCollectorSubscription(definition), JsonOptions));
        }
        if (!options.Has("apply") && options.Get("output") == null) {
            Console.WriteLine(definition.ToXml());
        }
        return 0;
    }

    private static int Provider(CliArguments options) {
        return options.Subcommand switch {
            "build" => ProviderBuild(options),
            "install" => WriteJson(EventProviderPackageManager.Install(options.Require("package"))),
            _ => WriteJson(EventProviderPackageManager.Uninstall(options.Require("name"), options.Has("remove-files")))
        };
    }

    private static int ProviderBuild(CliArguments options) {
        EventProviderDefinition definition = EventProviderDefinitionJson.Load(options.Require("definition"));
        EventProviderPackageBuildResult result = EventProviderPackageBuilder.Build(definition, options.Require("output"),
            new EventProviderPackageBuildOptions { Overwrite = options.Has("force"), BaselinePath = options.Get("baseline") ?? string.Empty });
        return WriteJson(result);
    }
}

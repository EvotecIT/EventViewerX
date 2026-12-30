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
            "messages" => SaveMessages(options),
            "compare-messages" => CompareMessages(options),
            _ => WriteJson(EventProviderPackageManager.Uninstall(options.Require("name"), options.Has("remove-files")))
        };
    }

    private static int SaveMessages(CliArguments options) {
        if (!OperatingSystem.IsWindows()) { throw new PlatformNotSupportedException("Message texts can only be saved on Windows. The file can be used everywhere."); }
        string output = options.Require("output");
        EventMessageFile file = File.Exists(output) ? EventMessageFile.Open(output) : new EventMessageFile();
        string[] machines = options.GetMany("machine");
        System.Globalization.CultureInfo? language = ParseLanguage(options.Get("language")).Language;
        int saved = 0;
        bool failed = false;
        foreach (string? machine in machines.Length == 0 ? new string?[] { null } : machines) {
            try {
                foreach (EventProviderMessages messages in EventMessageCapture.Read(options.GetMany("name"), new EventLogCatalogQuery { MachineName = machine, Culture = language })) {
                    foreach (string problem in messages.Diagnostics) { Console.Error.WriteLine($"{messages.ProviderName} on {messages.Computers[0]}: {problem}"); }
                    failed |= messages.Diagnostics.Count > 0;
                    if (messages.Events.Count == 0) { continue; }
                    Console.WriteLine($"{messages.ProviderName} on {messages.Computers[0]}: {messages.Events.Count} texts");
                    file.Add(messages);
                    saved++;
                }
            } catch (Exception exception) when (exception is EventLogSessionException or System.Diagnostics.Eventing.Reader.EventLogException or UnauthorizedAccessException or TimeoutException) {
                // The texts of the other computers are still saved.
                Console.Error.WriteLine($"{machine ?? Environment.MachineName}: {exception.Message}");
                failed = true;
            }
        }
        if (saved > 0) { file.Save(output); }
        return failed || saved == 0 ? 2 : 0;
    }

    private static int CompareMessages(CliArguments options) {
        IReadOnlyList<EventMessageChange> changes = EventMessageChange.Compare(
            EventMessageFile.Open(options.Require("previous")), EventMessageFile.Open(options.Require("current")), options.Get("previous-computer"), options.Get("current-computer"));
        WriteJson(changes);
        return changes.Count == 0 ? 0 : 1;
    }

    private static int ProviderBuild(CliArguments options) {
        EventProviderDefinition definition = EventProviderDefinitionJson.Load(options.Require("definition"));
        EventProviderPackageBuildResult result = EventProviderPackageBuilder.Build(definition, options.Require("output"),
            new EventProviderPackageBuildOptions { Overwrite = options.Has("force"), BaselinePath = options.Get("baseline") ?? string.Empty });
        return WriteJson(result);
    }
}

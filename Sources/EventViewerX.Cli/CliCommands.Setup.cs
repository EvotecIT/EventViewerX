using static EventViewerX.Cli.CliOption;

namespace EventViewerX.Cli;

internal static partial class CliCommands {
    private static readonly CliOption StorePath = File("path", "The event store.") with { IsRequired = true };

    private static CliCommand[] Store() => [
        new("store", "integrity", "Check an event store for damage.") {
            Usage = ["--path FILE"],
            Options = [StorePath],
            Examples = [("Check a store", "evx store integrity --path events.db")]
        },
        new("store", "backup", "Copy an event store while it is in use.") {
            Usage = ["--path FILE --output FILE [--force]"],
            Options = [StorePath, File("output", "The copy to write.") with { IsRequired = true }, Switch("force", "Replace an existing copy.")],
            Examples = [("Back up a store", "evx store backup --path events.db --output events-backup.db")]
        },
        new("store", "restore", "Replace an event store with a backup.") {
            Usage = ["--path FILE --backup FILE"],
            Options = [StorePath, File("backup", "The copy to restore.") with { IsRequired = true }],
            Examples = [("Restore a store", "evx store restore --path events.db --backup events-backup.db")]
        },
        new("store", "retention", "Delete events and findings that are too old.") {
            Usage = ["--path FILE [--events-for TIME] [--findings-for TIME] [--vacuum]"],
            Options = [
                StorePath, Duration("events-for", "Keep events for this time, such as 30d."), Duration("findings-for", "Keep findings for this time, such as 90d."),
                Switch("vacuum", "Give the freed space back to the disk.")
            ],
            Examples = [("Keep events for 30 days and findings for 90", "evx store retention --path events.db --events-for 30d --findings-for 90d --vacuum")]
        },
        new("store", "prune", "Delete events before a date.") {
            Usage = ["--path FILE --before DATE [--definition-name NAME[,NAME]]"],
            Options = [
                StorePath, Time("before", "Delete events before this date.") with { IsRequired = true },
                List("definition-name", "NAME", "Only events of these definitions.")
            ],
            Examples = [("Delete everything before 2026", "evx store prune --path events.db --before 2026-01-01T00:00:00Z")]
        },
        new("store", "checkpoints", "List the saved positions of query, watch and forward.") {
            Usage = ["--path FILE"],
            Options = [StorePath],
            Examples = [("See where each run stopped", "evx store checkpoints --path events.db")]
        },
        new("store", "reset-checkpoint", "Forget a saved position.") {
            Usage = ["--path FILE --consumer NAME --computer HOST --container LOG"],
            Notes = [
                "The events in the store stay. The next run starts as if it was the first one.",
                "A forward position with --level first continues from the one without --level, so remove that one too or name only the log.",
                "'evx store checkpoints' lists the positions. The exit code is 1 when none matches."
            ],
            Options = [
                StorePath, Text("consumer", "NAME", "Name given with --checkpoint or --checkpoint-consumer. Without that option it is evx-watch or evx-forward.") with { IsRequired = true },
                Text("computer", "HOST", "Computer or collector that was read.") with { IsRequired = true },
                Text("container", "LOG", "Log that was read. This removes its position for every filter. Give the whole container from the list to remove one.") with { IsRequired = true }
            ],
            Examples = [("Start a collection again", "evx store reset-checkpoint --path events.db --consumer ADChanges --computer WEC01 --container ForwardedEvents")]
        }
    ];

    private static readonly CliOption SubscriptionName = Text("name", "NAME", "Name of the subscription.") with { IsRequired = true };
    private static readonly CliOption WhatIf = Switch("what-if", "Show the changes without making them.");
    private static readonly CliOption CollectorHost = Text("collector-host", "HOST", "Name under which the computers reach this collector. Without it, its full name.");
    private static readonly string[] CollectorExitCode = ["The exit code is 2 when a computer could not be set up or does not report."];

    private static CliCommand[] Collector() => [
        new("collector", "install", "Collect events of other computers on this one.") {
            Usage = ["--name NAME (--type TYPE[,TYPE] | --log LOG[,LOG] [--event-id ID]) (--source HOST[,HOST] | --source-group GROUP) [options]"],
            Notes = ["Sets this computer up as a collector, creates the subscription, sets up the computers and waits until they report. Nothing has to be installed on them.", .. CollectorExitCode],
            Options = [
                SubscriptionName,
                EventTypes("Event types to collect. 'evx types' lists them."),
                List("log", "LOG", "Logs to collect, instead of --type."),
                List("event-id", "ID", "Event IDs to collect from --log."),
                List("source", "HOST", "Computers that send their events."),
                List("source-group", "GROUP", "Groups of computers that may send events. A group policy sets their computers up."),
                CollectorHost,
                Text("description", "TEXT", "Description of the subscription."),
                Switch("read-existing", "Collect events that are already in the logs too."),
                Number("timeout", "Seconds to wait until the computers report.") with { Default = "120" },
                Switch("force", "Replace an existing subscription of this name."),
                WhatIf,
                Json
            ],
            Examples = [
                ("See what would change", "evx collector install --name Logons --type ADUserLogonFailed --source DC01,DC02 --what-if"),
                ("Collect failed sign-ins of two domain controllers", "evx collector install --name Logons --type ADUserLogonFailed --source DC01,DC02")
            ]
        },
        new("collector", "check", "Find out why events do not arrive.") {
            Usage = ["--name NAME"], Notes = CollectorExitCode, Options = [SubscriptionName, Json],
            Examples = [("Check every computer of a subscription", "evx collector check --name Logons")]
        },
        new("collector", "add-source", "Add computers to a subscription.") {
            Usage = ["--name NAME --source HOST[,HOST] [--collector-host HOST] [--subscription-only] [--what-if] [--json]"],
            Options = [SubscriptionName, List("source", "HOST", "Computers to add.") with { IsRequired = true }, CollectorHost, Switch("subscription-only", "Leave the computers alone, when a group policy sets them up."), WhatIf, Json],
            Examples = [("Add a domain controller", "evx collector add-source --name Logons --source DC03")]
        },
        new("collector", "remove-source", "Remove computers from a subscription.") {
            Usage = ["--name NAME --source HOST[,HOST] [--subscription-only] [--what-if] [--json]"],
            Options = [SubscriptionName, List("source", "HOST", "Computers to remove.") with { IsRequired = true }, Switch("subscription-only", "Leave the computers alone, for those that are gone."), WhatIf, Json],
            Examples = [("Remove a domain controller", "evx collector remove-source --name Logons --source DC03")]
        },
        new("collector", "enable", "Turn a subscription on.") {
            Usage = ["--name NAME [--what-if] [--json]"], Options = [SubscriptionName, WhatIf, Json], Examples = [("Collect events again", "evx collector enable --name Logons")]
        },
        new("collector", "disable", "Turn a subscription off without deleting it.") {
            Usage = ["--name NAME [--what-if] [--json]"], Options = [SubscriptionName, WhatIf, Json], Examples = [("Stop collecting for a while", "evx collector disable --name Logons")]
        },
        new("collector", "uninstall", "Remove a subscription and everything that was set up for it.") {
            Usage = ["--name NAME [--force] [--what-if] [--json]"],
            Notes = ["Only changes that install and add-source made are undone. Collected events stay in the log.", "The subscription stays while a computer can not be reached, so that the command can be repeated."],
            Options = [SubscriptionName, Switch("force", "Remove the subscription even then, or when install did not create it. The next uninstall tries the computer again."), WhatIf, Json],
            Examples = [("Remove a subscription", "evx collector uninstall --name Logons")]
        },
        new("collector", "forwarding", "Show where computers send their events, and whether that works.") {
            Usage = ["[--source HOST[,HOST]] [--json]"],
            Notes = ["The exit code is 2 when a computer sends to no collector or has a problem."],
            Options = [List("source", "HOST", "Computers to look at. Without it, this one."), Json],
            Examples = [("Look at two domain controllers", "evx collector forwarding --source DC01,DC02")]
        },
        new("collector", "enable-forwarding", "Set computers up to send their events to a collector.") {
            Usage = ["--collector-host HOST [--source HOST[,HOST]] [--log LOG[,LOG]] [--transport HTTP|HTTPS] [--port N] [--what-if] [--json]"],
            Options = [
                Text("collector-host", "HOST", "Full name of the collector.") with { IsRequired = true },
                List("source", "HOST", "Computers to set up. Without it, this one."),
                List("log", "LOG", "Logs that the computers must be able to send.") with { Default = "Security" },
                Text("transport", "NAME", "HTTP or HTTPS.") with { Default = "HTTP" },
                Number("port", "Port of the collector, when it is not the usual one."),
                WhatIf,
                Json
            ],
            Examples = [("Send events of this computer", "evx collector enable-forwarding --collector-host wec01.contoso.com")]
        },
        new("collector", "disable-forwarding", "Stop computers from sending events to a collector.") {
            Usage = ["[--collector-host HOST] [--source HOST[,HOST]] [--what-if] [--json]"],
            Options = [
                Text("collector-host", "HOST", "The collector. Without it, all collectors."),
                List("source", "HOST", "Computers to change. Without it, this one."),
                WhatIf,
                Json
            ],
            Examples = [("Stop sending events of this computer", "evx collector disable-forwarding --collector-host wec01.contoso.com")]
        },
        new("collector", "create", "Write or apply a subscription.") {
            Usage = ["--name NAME --type TYPE[,TYPE] --source HOST[,HOST] [options]", "--name NAME --type TYPE[,TYPE] --source-initiated --collector-host HOST [options]"],
            Notes = ["Without --output and --apply, the subscription is only shown as XML."],
            Options = [
                Text("name", "NAME", "Name of the subscription.") with { IsRequired = true },
                EventTypes("Event types to collect. 'evx types' lists them.") with { IsRequired = true },
                List("source", "HOST", "Computers that the collector reads."),
                Switch("source-initiated", "Computers send their events themselves."),
                Text("collector-host", "HOST", "Collector that the computers send to."),
                Text("allowed-source-sddl", "SDDL", "Who may send events with --source-initiated. Without it, domain computers."),
                Choice<CollectorSubscriptionDeliveryMode>("delivery", "MODE", "Who opens the connection. Without it, Push with --source-initiated and Pull otherwise."),
                Number("source-refresh", "Seconds between two connections of a computer.") with { Default = "60" },
                Text("description", "TEXT", "Description of the subscription."),
                Switch("read-existing", "Collect events that are already in the logs too."),
                Switch("disabled", "Create the subscription without starting it."),
                File("output", "Write the subscription to this XML file."),
                Switch("force", "Replace an existing --output file."),
                Switch("apply", "Create the subscription on this computer.")
            ],
            Examples = [("Look at a subscription before you apply it", "evx collector create --name FailedLogons --type ADUserLogonFailed --source DC01,DC02")]
        },
        new("collector", "readiness", "Check whether this computer can collect events.") { Usage = [""], Examples = [("Check this computer", "evx collector readiness")] },
        new("collector", "runtime", "Show the state of a subscription and its computers.") {
            Usage = ["--name NAME"],
            Options = [Text("name", "NAME", "Name of the subscription.") with { IsRequired = true }],
            Examples = [("Show a subscription", "evx collector runtime --name FailedLogons")]
        },
        new("collector", "initialize", "Set this computer up as a collector.") {
            Usage = ["[--skip-winrm]"],
            Options = [Switch("skip-winrm", "Leave the Windows Remote Management service as it is.")],
            Examples = [("Set up the collector", "evx collector initialize")]
        },
        new("collector", "remove", "Delete a subscription from this computer.") {
            Usage = ["--name NAME [--what-if]"],
            Options = [Text("name", "NAME", "Name of the subscription.") with { IsRequired = true }, WhatIf],
            Examples = [("Delete a subscription", "evx collector remove --name FailedLogons")]
        }
    ];

    private static CliCommand[] Provider() => [
        new("provider", "build", "Build a provider package from a definition.") {
            Usage = ["--definition FILE --output FILE [--baseline FILE] [--force]"],
            Options = [
                File("definition", "The provider definition, a JSON file.") with { IsRequired = true },
                File("output", "The .evxprovider package to write.") with { IsRequired = true },
                File("baseline", "An earlier package that the new one has to stay compatible with."),
                Switch("force", "Replace an existing package.")
            ],
            Examples = [("Build a package", "evx provider build --definition Contoso.json --output Contoso.evxprovider")]
        },
        new("provider", "install", "Install a provider package.") {
            Usage = ["--package FILE"],
            Options = [File("package", "The .evxprovider package.") with { IsRequired = true }],
            Examples = [("Install a package", "evx provider install --package Contoso.evxprovider")]
        },
        new("provider", "uninstall", "Remove an installed provider.") {
            Usage = ["--name NAME [--remove-files]"],
            Options = [
                Text("name", "NAME", "Name of the provider.") with { IsRequired = true },
                Switch("remove-files", "Delete its files too. Its old events then lose their text.")
            ],
            Examples = [("Remove a provider", "evx provider uninstall --name Contoso-App")]
        },
        new("provider", "messages", "Save the message texts of providers, to read logs on other computers.") {
            Usage = ["--name NAME[,NAME] --output FILE [--machine HOST[,HOST]] [--language LANGUAGE]"],
            Notes = [
                "Adds to an existing file. 'evx query --path FILE --messages FILE' and the other commands with --messages then show the texts, on Linux and macOS too.",
                "Texts of older providers and codes such as %%2313 come from program files. On another computer that needs access to its administrative shares.",
                "The exit code is 2 when something could not be read."
            ],
            Options = [
                List("name", "NAME", "Providers, also with * and ?.") with { IsRequired = true },
                File("output", "The .evxmessages file to create or to add to.") with { IsRequired = true },
                List("machine", "HOST", "Computers that have the providers. Without it, this one."),
                Text("language", "LANGUAGE", "Language of the texts, such as de-DE. It has to be installed there.")
            ],
            Examples = [("Save the texts of a domain controller", "evx provider messages --name Microsoft-Windows-Security-Auditing --machine DC01 --output Contoso.evxmessages")]
        },
        new("provider", "compare-messages", "Show which message texts are new, gone or different.") {
            Usage = ["--previous FILE --current FILE [--previous-computer HOST] [--current-computer HOST]"],
            Notes = ["Only providers that are in both files are compared. The exit code is 1 when there are differences."],
            Options = [
                File("previous", "The earlier file.") with { IsRequired = true },
                File("current", "The later file.") with { IsRequired = true },
                Text("previous-computer", "HOST", "Computer to take from the earlier file. Without it, the newest texts."),
                Text("current-computer", "HOST", "Computer to take from the later file. Without it, the newest texts.")
            ],
            Examples = [("See what an update changed", "evx provider compare-messages --previous before.evxmessages --current after.evxmessages")]
        }
    ];

    private static CliCommand[] Evidence() {
        CliOption directory = Text("directory", "FOLDER", "Folder of the investigation.") with { IsRequired = true };
        CliOption html = File("html", "Write an HTML report. The file must not exist yet.");
        CliOption sensitive = Switch("include-sensitive", "Show sensitive values in the HTML report.");
        CliOption offset = Number("utc-offset-minutes", "Time zone of times without one, such as 60 or -300.", -1440, 1440);
        return [
            new("bundle", "verify", "Check the files and checksums of an evidence bundle.") {
                Usage = ["--path FILE [--max-bytes N]"],
                Options = [
                    File("path", "The bundle that 'evx report --bundle' wrote.") with { IsRequired = true },
                    Number("max-bytes", "Largest size of the content.", maximum: long.MaxValue) with { Default = "268435456" }
                ],
                Examples = [("Check a bundle", "evx bundle verify --path Evidence.zip")]
            },
            new("investigation", "create", "Copy endpoint logs to a folder and analyze them.") {
                Usage = ["--directory FOLDER [--log FILE] [--dsreg FILE] [--facts FILE] [--registry FILE] [--attachment FILE] [options]"],
                Options = [
                    directory with { Description = "New folder for the investigation." },
                    List("log", "FILE", "Diagnostic logs, such as those of Intune."),
                    List("dsreg", "FILE", "Output of dsregcmd /status."),
                    List("facts", "FILE", "Files with facts about the device."),
                    List("registry", "FILE", "Registry exports."),
                    List("attachment", "FILE", "Other files to keep."),
                    Text("device", "NAME", "Name of the device."),
                    Choice("context", "WHO", "Who ran the capture.", "User", "SYSTEM", "Unknown") with { Default = "Unknown" },
                    Text("captured-at", "DATE", "When the files were captured, with a time zone: 2026-10-09T10:00:00Z."),
                    Choice("expected-join", "STATE", "How the device should be joined.", "Entra", "Hybrid", "Domain", "Unjoined"),
                    offset, html, sensitive,
                    Number("max-records", "Most records to read.") with { Default = "25000" },
                    Number("max-input-bytes", "Largest size of all files.", maximum: long.MaxValue) with { Default = "268435456" },
                    Number("max-record-bytes", "Largest size of one record.", maximum: long.MaxValue) with { Default = "67108864" }
                ],
                Examples = [("Analyze two logs", "evx investigation create --directory Case-001 --log AppWorkload.log,AppActionProcessor.log --expected-join Hybrid --html Case-001.html")]
            },
            new("investigation", "inspect", "Show the saved result of an investigation.") {
                Usage = ["--directory FOLDER [--html FILE [--include-sensitive]]"],
                Options = [directory, html, sensitive],
                Examples = [("Show an investigation", "evx investigation inspect --directory Case-001")]
            },
            new("investigation", "replay", "Analyze the saved files of an investigation again.") {
                Usage = ["--directory FOLDER [--allow-different-engine] [--html FILE [--include-sensitive]]"],
                Options = [directory, Switch("allow-different-engine", "Analyze with this version although another one created the investigation."), html, sensitive],
                Examples = [("Analyze again", "evx investigation replay --directory Case-001 --html Case-001-replay.html")]
            },
            new("diagnostics", "read", "Read a diagnostic log as JSON.") {
                Usage = ["--path FILE [options]"],
                Options = [
                    File("path", "The log file.") with { IsRequired = true },
                    File("checkpoint", "Continue after the last run, and remember where this one ends."),
                    Switch("live", "The file is still being written, so keep an unfinished last record for the next run."),
                    offset,
                    Number("max-records", "Most records to read.") with { Default = "10000" },
                    Number("max-batch-bytes", "Most bytes to read.") with { Default = "8388608" },
                    Number("max-record-bytes", "Largest size of one record.") with { Default = "262144" }
                ],
                Examples = [("Read a log that is still growing", "evx diagnostics read --path AppWorkload.log --live --checkpoint AppWorkload.json")]
            },
            new("diagnostics", "code", "Explain an error code.") {
                Usage = ["--value NUMBER [--kind KIND]"],
                Options = [
                    Text("value", "NUMBER", "The code, decimal or hexadecimal.") with { IsRequired = true },
                    Choice<EventDiagnosticCodeKind>("kind", "KIND", "Where the code comes from.") with { Default = nameof(EventDiagnosticCodeKind.Unknown) }
                ],
                Examples = [("Explain a code", "evx diagnostics code --value 0x80070005 --kind HResult")]
            }
        ];
    }
}

using EventViewerX.Forwarding;
using static EventViewerX.Cli.CliOption;

namespace EventViewerX.Cli;

internal static partial class CliCommands {
    private static readonly CliOption OneMachine = Text("machine", "HOST", "Computer to read. Without it, this computer.") with { Aliases = ["machine-name", "computer-name"] };

    private static CliCommand Detect() => new("detect", string.Empty, "Look for suspicious activity with detection rules.") {
        Usage = [
            "--log LOG[,LOG] [options]", "--type TYPE[,TYPE] [options]", "--path FILE[,FILE] [options]", "--store FILE [options]",
            "--explain [--pack FILE] [--sigma FILE]", "--pack-coverage [--pack FILE]", "--test-fixtures"
        ],
        Notes = ["Exit code 2 says that something is missing, such as a log that the rules need. The output names it."],
        Options = [
            .. In(Source,
                Log, EventTypes("Event types. 'evx types' lists them."), Paths,
                File("store", "An event store that 'evx query --write-store' filled.") with { Aliases = ["from-store"] },
                Machines, Collectors),
            .. In(Filter,
                EventIds with { Description = "Event IDs, with --log, --path or --store. Without it, those that the rules need." },
                Providers, Since, Start, End, Max("100000")),
            .. In(SavedFiles, Portable, PortableExecutable),
            .. In(Rules,
                List("sigma", "FILE", "Sigma rules: files or folders. * and ? stand for any text."),
                Choice("sigma-profile", "PROFILE", "How the log sources of the Sigma rules map to Windows logs.", "strict", "windows-security", "windows-sysmon-powershell") with { Default = "strict" },
                Switch("sigma-require-all", "Stop when a Sigma rule can't run, instead of leaving it out."),
                File("sigma-skipped-jsonl", "Write the Sigma rules that were left out to this file."),
                List("pack", "FILE", "Detection packs."),
                Switch("include-built-in", "Use the built-in rules together with --sigma or --pack."),
                File("tuning", "Changes to rules, a JSON file."),
                Switch("explain", "Show the rules and what they need, without reading events."),
                Switch("dry-run", "The same as --explain."),
                Switch("pack-coverage", "Show what the detection packs cover, without reading events."),
                Switch("test-fixtures", "Test the built-in rules with their own examples.")),
            .. In(Output,
                Json, Browse,
                File("jsonl", "Write the findings to this file, one line of JSON each."),
                File("report-html", "Write an HTML report.") with { Aliases = ["html-path"] },
                File("report-excel", "Write an Excel workbook.") with { Aliases = ["excel-path"] },
                File("report-csv", "Write a CSV file.") with { Aliases = ["csv-path"] },
                Choice<EventDecisionReportKind>("report-kind", "KIND", "Limit the report to one question."),
                Title,
                File("write-findings-store", "Add the findings to this event store."),
                File("trace-jsonl", "Write why each rule matched or not, for every event."),
                File("coverage", "What --store contains, a JSON file.")),
            .. In(Advanced,
                Number("maximum-observations", "Most events to check.", maximum: long.MaxValue) with { Default = $"{EventDetectionLimits.MaximumObservations}" },
                Number("maximum-groups", "Most groups for rules that count.") with { Default = $"{EventDetectionLimits.MaximumGroups}" },
                Number("maximum-state-observations", "Most events to remember for rules that count.") with { Default = $"{EventDetectionLimits.MaximumStateObservations}" },
                Number("maximum-state-bytes", "Most memory for these events.", maximum: long.MaxValue) with { Default = $"{EventDetectionLimits.MaximumStateBytes}" }),
            .. ForwardTargetOptions.Options("Send the findings to")
        ],
        Examples = [
            ("Check the last day of a domain controller", "evx detect --log Security --machine DC01 --since 24h"),
            ("Check every saved file in a folder", "evx detect --path .\\Logs\\*.evtx --report-html Findings.html"),
            ("Use your own Sigma rules", "evx detect --log Security --sigma .\\Rules --sigma-profile windows-security --since 7d")
        ]
    };

    private static CliCommand Watch() => new("watch", string.Empty, "Show new events as they happen.") {
        Usage = ["--log LOG[,LOG] [options]", "--type TYPE[,TYPE] [options]", "--preset PRESET [options]", "--definition FILE [options]"],
        Notes = ["In a terminal a live view fills the screen until Ctrl+C. A file or another program gets one line of JSON for each event."],
        Options = [
            .. In(Source,
                Log, EventTypes("Event types. 'evx types' lists them."), Preset, Definition, OneMachine with { Description = "Computer to watch. Without it, this computer." },
                Text("collector", "HOST", "Collector to watch forwarded events on, instead of --machine.")),
            .. In(Filter,
                EventIds with { Description = "Event IDs, with --log." },
                Providers with { Description = "Event providers, with --log. * and ? stand for any text." },
                Levels with { Description = "Event levels, with --log." }),
            .. In("When to stop",
                Number("stop-after", "Stop after this many events. 0 keeps watching.") with { Default = "0", Aliases = ["max-events", "max"] },
                Duration("timeout", "Stop after this time, such as 30m or 24h.") with { Aliases = ["time-out"] }),
            .. In(Output,
                Json, Title with { Description = "Subject of the mail and title of the report.", Needs = ["mail-profile", "outbox"] },
                File("jsonl", "Write the events to this file, one line of JSON each. A watch that continues from --checkpoint-store adds to it."),
                File("ready-file", "Write this file when watching has started."),
                File("summary-file", "Write counts to this JSON file at the end.")),
            .. In("Continue after a restart",
                File("checkpoint-store", "Remember the last event in this event store."),
                Text("checkpoint-consumer", "NAME", "Name of the remembered position.") with { Needs = ["checkpoint-store"], Default = "evx-watch" },
                Switch("ignore-stale-bookmark", "Go on when the remembered event is no longer in the log.") with { Needs = ["checkpoint-store"] }),
            .. In(Mail, MailOptions()),
            .. In(Mail,
                Duration("interval", "Collect events for this time and send them together.") with { Needs = ["mail-profile", "outbox"] },
                Text("outbox", "FOLDER", "Keep mails here until they are delivered."),
                Number("dead-letter-after", "Give up a mail after this many attempts.", 1) with { Needs = ["outbox"], Default = "5" },
                Duration("retry-delay", "Wait before the second attempt.") with { Needs = ["outbox"], Default = "1m" },
                Duration("maximum-retry-delay", "Longest wait between attempts.") with { Needs = ["outbox"], Default = "1h" }),
            .. In(Advanced,
                Number("delivery-queue-capacity", "Most events that wait to be processed.", 1) with { Default = "4096" },
                Number("notification-buffer-capacity", "Most events that wait to be sent.", 1) with { Needs = ["mail-profile", "outbox"], Default = "4096" },
                Number("outbox-maximum-batch-bytes", "Largest mail in the outbox.", maximum: long.MaxValue) with { Needs = ["outbox"], Default = "67108864" },
                Number("outbox-maximum-bytes", "Largest size of the outbox. The oldest delivered mails are removed to stay below it.", maximum: long.MaxValue) with { Needs = ["outbox"], Default = "1073741824" },
                Number("outbox-maximum-pending-batches", "Most mails that wait in the outbox.") with { Needs = ["outbox"], Default = "10000" })
        ],
        Examples = [
            ("Lockouts and failed sign-ins on a domain controller", "evx watch --type ADUserLockouts,ADUserLogonFailed --machine DC01"),
            ("Errors in two logs", "evx watch --log System,Application --level Critical,Error"),
            ("Services that start or stop, for ten minutes", "evx watch --log System --event-id 7036,7040 --timeout 10m --jsonl Services.jsonl")
        ]
    };

    private static CliCommand Forward() => new("forward", string.Empty, "Send events to Splunk, Microsoft Sentinel or syslog.") {
        Usage = ["(--log LOG[,LOG] | --path FILE[,FILE]) --to splunk --url URL SECRET [options]",
            "(--log LOG[,LOG] | --path FILE[,FILE]) --to sentinel --url URL --rule-id ID --stream NAME --tenant ID --client-id ID SECRET [options]",
            "(--log LOG[,LOG] | --path FILE[,FILE]) --to syslog --server HOST[:PORT] [options]"],
        Notes = ["SECRET is --secret-env NAME or --secret-file FILE. It holds the Splunk token or the Entra client secret."],
        Options = [
            .. In(Source, Log with { Description = "Event logs." }, Paths, OneMachine),
            .. In(Filter, EventIds with { Description = "Event IDs." }, Providers with { Description = "Event providers." }, Levels with { Description = "Event levels." }, Since, Start, End, Max("0")),
            .. In(SavedFiles, Portable),
            .. ForwardTargetOptions.Options("Where to send").Select(static option => option.Name == "to" ? option with { IsRequired = true } : option),
            .. In("How to send",
                Switch("follow", "Keep sending new events until Ctrl+C."),
                Duration("interval", "Time between two looks at the logs with --follow.") with { Needs = ["follow"], Default = "5s" },
                Switch("include-xml", "Send the XML of each event too."),
                SummaryFile with { Description = "Write counts to this JSON file at the end." }),
            .. In("Continue after a restart",
                File("checkpoint-store", "Remember the last event in this event store."),
                Text("checkpoint-consumer", "NAME", "Name of the remembered position.") with { Needs = ["checkpoint-store"], Default = "evx-forward" },
                Switch("ignore-stale-bookmark", "Go on when the remembered event is no longer in the log.") with { Needs = ["checkpoint-store"] })
        ],
        Examples = [
            ("Send two logs to Splunk and keep going", "evx forward --log Security,System --follow --checkpoint-store forward.db --to splunk --url https://splunk.example.com:8088 --secret-env HEC_TOKEN"),
            ("Send saved files to a syslog server", "evx forward --path .\\Logs\\*.evtx --to syslog --server syslog.example.com")
        ]
    };
}

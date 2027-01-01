using EventViewerX.Reporting;
using EventViewerX.Storage;
using static EventViewerX.Cli.CliOption;

namespace EventViewerX.Cli;

/// <summary>Every command with its options. The command line is checked against this table, and the help is written from it.</summary>
internal static partial class CliCommands {
    private const string Source = "What to read";
    private const string Filter = "Which events";
    private const string Limits = "How much and how";
    private const string Output = "Output";
    private const string SavedFiles = "Saved files";
    private const string Repeats = "Repeated events";
    private const string Rules = "Rules";
    private const string Advanced = "Limits for large inputs";
    private const string Mail = "Mail";

    /// <summary>Commands with several parts, described once in the list of commands.</summary>
    internal static readonly (string Name, string Summary)[] Families = [
        ("store", "Check, back up, restore and clean up an event store."),
        ("collector", "Create and check event collector subscriptions."),
        ("provider", "Build and install custom event providers."),
        ("bundle", "Check an evidence bundle."),
        ("investigation", "Collect and replay endpoint logs."),
        ("diagnostics", "Read diagnostic logs and explain error codes.")
    ];

    // Created on first use, because the options below and in the other files have to exist before.
    internal static CliCommand[] All => _all ??= [Types(), Query(), Watch(), Detect(), Report(), Measure(), KerberosImpact(), Forward(),
        .. Store(), .. Collector(), .. Provider(), .. Evidence(),
        new("schemas", string.Empty, "Write the JSON schemas of the analysis contracts.") { Usage = [""], Examples = [("Save the schemas", "evx schemas > schemas.json")] },
        new("version", string.Empty, "Show the version.") { Usage = [""], Examples = [("Show the version", "evx version")] }];

    private static CliCommand[]? _all;

    /// <summary>First words, each once.</summary>
    internal static IEnumerable<string> Names => All.Select(static command => command.Name).Distinct().Append("help");

    /// <summary>Returns the command with this first word, or every part of a command that has several.</summary>
    internal static CliCommand[] Named(string name) {
        string wanted = name.ToLowerInvariant() is "--version" or "-v" ? "version" : name;
        return All.Where(command => string.Equals(command.Name, wanted, StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    private static CliOption[] In(string group, params CliOption[] options) => options.Select(option => option with { Group = group }).ToArray();

    private static CliOption EventTypes(string description) => List("type", "TYPE", description) with {
        Kind = CliOptionKind.Choice, Choices = Enum.GetNames<EventType>(), ChoiceType = typeof(EventType), ChoiceHint = "the event types that 'evx types' lists"
    };

    private static readonly CliOption Log = List("log", "LOG", "Event logs. * and ? stand for any text.") with { Aliases = ["log-name"] };
    private static readonly CliOption Paths = List("path", "FILE", "Saved .evtx files or folders. * and ? stand for any text.");
    private static readonly CliOption Preset = Choice<EventMonitoringPreset>("preset", "PRESET", "Event types and filters for a common question.");
    private static readonly CliOption Definition = File("definition", "Your own event definition, a JSON file.");
    private static readonly CliOption Machines = List("machine", "HOST", "Computers to read. Without it, this computer.") with { Aliases = ["machine-name", "computer-name"] };
    private static readonly CliOption Collectors = List("collector", "HOST", "Collectors to read forwarded events from, instead of --machine.");
    private static readonly CliOption EventIds = List("event-id", "ID", "Event IDs, with --log or --path.") with { Kind = CliOptionKind.Number };
    private static readonly CliOption Providers = List("provider", "NAME", "Event providers, with --log, --path or --store. * and ? work with --log.") with { Aliases = ["provider-name"] };
    private static readonly CliOption Levels = Choice<Level>("level", "LEVEL", "Event levels, with --log or --path.") with { IsList = true };
    private static readonly CliOption Since = Duration("since", "Only events of the last 30m, 24h, 7d or 1.12:00:00.");
    private static readonly CliOption Start = Time("start", "Only events from this date on, such as 2026-01-31T08:00:00Z.") with { Aliases = ["start-time"] };
    private static readonly CliOption End = Time("end", "Only events up to this date.") with { Aliases = ["end-time"] };
    private static readonly CliOption Portable = Switch("portable-evtx", "Read --path without the Windows event log. Used on Linux and macOS.");
    private static readonly CliOption PortableExecutable = File("portable-evtx-executable", "Read --path with this evtx_dump program.");
    private static readonly CliOption MessageTexts = File("messages", "Message texts from 'evx provider messages', for logs of other computers.");
    private static readonly CliOption Json = Switch("json", "Write JSON in a terminal too.");
    private static readonly CliOption Browse = Switch("browse", "Open the results in a full-screen list.");
    private static readonly CliOption Title = Text("title", "TEXT", "Title of the result.");
    private static readonly CliOption SummaryFile = File("summary-file", "Write counts and what was read to this JSON file.");

    private static CliOption Max(string? defaultValue = null) => Number("max", "Most events to return. 0 returns all.", maximum: long.MaxValue) with { Aliases = ["max-events"], Default = defaultValue };

    /// <summary>Sources, filters and limits that query, report and measure share.</summary>
    private static CliOption[] Reading() => [
        .. In(Source,
            Log, EventTypes("Event types. 'evx types' lists them."), Preset, Definition, Paths,
            File("store", "An event store that --write-store filled.") with { Aliases = ["from-store"] },
            List("definition-name", "NAME", "Definitions in --store."),
            Machines, Collectors),
        .. In(Filter,
            EventIds, Providers, Levels, Since, Start, End,
            List("record-id", "ID", "Record numbers.") with { Kind = CliOptionKind.Number, Maximum = long.MaxValue, Aliases = ["event-record-id"] },
            List("source", "HOST", "Computers that the events in --store come from.") with { Aliases = ["source-computer"] },
            Text("where", "FILTER", "A filter on the fields of --type, --preset, --definition or --store, as JSON or a file.")),
        .. In(Limits,
            Max("0"),
            Number("max-candidates", "Most events to look at for typed and stored events.", maximum: long.MaxValue) with { Aliases = ["max-events-scanned"] },
            Switch("oldest", "Start with the oldest event."),
            Number("concurrency", "Computers and logs to read at the same time.", 1, EventLogLimits.MaximumConcurrency) with { Default = "8", Aliases = ["max-concurrency"] },
            Choice("read-mode", "MODE", "How much of each event to read.", Enum.GetNames<EventReadMode>().Where(static mode => mode != nameof(EventReadMode.RawXml)).ToArray()) with {
                ChoiceType = typeof(EventReadMode), Default = nameof(EventReadMode.StructuredDataAndMessage)
            },
            Text("language", "LANGUAGE", "Language of the messages, such as de-DE. It has to be installed where they are written.") with { Aliases = ["message-culture"] },
            Switch("remote-message-text", "Take messages as the other computer writes them."),
            Switch("resolve-dns", "Look up the names of IP addresses.")),
        .. In(SavedFiles, Portable, PortableExecutable, MessageTexts),
        .. In(Repeats,
            Choice<EventDuplicateMode>("duplicates", "MODE", "Show copies of an event once.") with { Aliases = ["duplicate-mode"], Default = nameof(EventDuplicateMode.None) },
            Duration("occurrence-window", "Longest time between copies.") with { Default = "10s" },
            Number("maximum-occurrence-observations", "Most events to compare.") with { Default = "100000" },
            Number("maximum-occurrence-groups", "Most groups of copies.") with { Default = "25000" }),
        .. In("Group Policy history",
            File("context-store", "Keeps what --type GroupPolicyDirectoryAudit learned.") with { Aliases = ["context-store-path"] },
            Text("context-authorization", "TEXT", "Authorization context for --context-store."))
    ];

    private static CliCommand Types() => new("types", string.Empty, "List the event types, or the fields of one.") {
        Usage = ["[--type TYPE[,TYPE] | --definition FILE] [--json]"],
        Options = [EventTypes("Show the logs, event IDs and fields of these types."), Definition with { Description = "Show the fields of your own definition, a JSON file." }, Json],
        Examples = [
            ("List every event type", "evx types"),
            ("Show the fields to filter and group by", "evx types --type ADUserLogonFailed")
        ]
    };

    private static CliCommand Query() => new("query", string.Empty, "Read events from logs, saved files or a store.") {
        Usage = [
            "--log LOG[,LOG] [options]", "--type TYPE[,TYPE] [options]", "--preset PRESET [options]", "--definition FILE [options]",
            "--path FILE[,FILE] [options]", "--store FILE [options]"
        ],
        Notes = ["In a terminal the events appear as a table. A file or another program gets one line of JSON for each event."],
        Options = [
            .. Reading(),
            .. In(Output,
                Json, Browse, Title,
                Switch("stream", "Write each event as JSON as soon as it is read, also in a terminal. Files and other programs get them this way already."),
                File("write-store", "Add the events to this event store."),
                Text("checkpoint", "NAME", "Continue after the last run with this name. Needs --write-store and one --collector."),
                SummaryFile,
                Switch("require-complete", "Return exit code 2 when something could not be read."),
                Switch("explain", "Show how --where is evaluated, without reading events."))
        ],
        Examples = [
            ("Errors and warnings of the last day in two logs", "evx query --log System,Application --level Error,Warning --since 24h"),
            ("Failed sign-ins on two domain controllers", "evx query --type ADUserLogonFailed --machine DC01,DC02 --since 7d"),
            ("Locked accounts and where the wrong passwords came from", "evx query --preset AccountLockouts --machine DC01 --since 24h"),
            ("Who restarted a server, and why", "evx query --preset RestartHistory --machine SRV01 --since 7d"),
            ("Search saved files in a full-screen list", "evx query --path .\\Logs\\*.evtx --event-id 4624,4625 --browse")
        ]
    };

    private static CliCommand Report() => new("report", string.Empty, "Write events to HTML, Excel, CSV or mail.") {
        Usage = [
            "(--log LOG | --type TYPE | --preset PRESET | --definition FILE | --path FILE | --store FILE) (--html FILE | --excel FILE | --csv FILE | --email-html FILE | --bundle FILE | --mail-profile ID --mail-to ADDRESS) [options]"
        ],
        Options = [
            .. Reading(),
            .. In(Output,
                File("html", "Write an HTML report.") with { Aliases = ["html-path"] },
                File("excel", "Write an Excel workbook.") with { Aliases = ["excel-path"] },
                File("csv", "Write a CSV file, or a .zip with one CSV file for each event type.") with { Aliases = ["csv-path"] },
                File("bundle", "Write a .zip with the events, the reports and checksums."),
                Number("bundle-max-bytes", "Largest size of the bundle before compression.", maximum: long.MaxValue) with { Default = "268435456" },
                Title,
                Choice<EventStoreSummaryPeriod>("summary", "PERIOD", "Count the events in --store for each period.") with { Aliases = ["summary-period"] },
                File("write-store", "Add the events to this event store."),
                SummaryFile,
                Switch("require-complete", "Return exit code 2 when something could not be read.")),
            .. In(Mail,
                File("email-html", "Write the mail as HTML, with a text copy beside it."),
                Number("email-problems", "Most problems to describe in the mail.") with { Default = "3" }),
            .. In(Mail, MailOptions()),
            .. In("Privacy",
                Choice("privacy", "MODE", "Leave out event data, or replace it with keyed names.", "omit", "pseudonymize"),
                File("privacy-key-file", "The key for pseudonymize, a file of 32 bytes."),
                List("retain-fields", "FIELD", "Fields to keep."),
                List("pseudonymize-fields", "FIELD", "Fields to replace with keyed names."))
        ],
        Examples = [
            ("Report on sign-ins of the last day", "evx report --type ActiveDirectoryAuthentication --machine DC01 --since 24h --html Sign-ins.html"),
            ("Report on every saved file in a folder", "evx report --path .\\Logs --html Logs.html --excel Logs.xlsx"),
            ("Count stored events for each day", "evx report --store events.db --type ADUserLogonFailed --summary Day --html Days.html")
        ]
    };

    private static CliOption[] MailOptions() => [
        Text("mail-profile", "ID", "Send with this Mailozaurr profile."),
        List("mail-to", "ADDRESS", "Who gets the mail.") with { Needs = ["mail-profile"] },
        File("mail-profile-store", "The profiles.json of Mailozaurr, when it is not in the usual place.") with { Needs = ["mail-profile"] },
        Switch("mail-dry-run", "Check the profile and build the mail without sending it.") with { Needs = ["mail-profile"] }
    ];

    private static CliCommand Measure() => new("measure", string.Empty, "Count and group events.") {
        Usage = ["(--log LOG | --type TYPE | --preset PRESET | --definition FILE | --path FILE | --store FILE) [--group-by FIELD[,FIELD]] [--bucket PERIOD] [options]"],
        Options = [
            .. In("How to count",
                List("group-by", "FIELD", "Count for each value of these fields. 'evx types --type TYPE' lists the fields."),
                Choice<EventAggregationBucket>("bucket", "PERIOD", "Count for each period.") with { Default = nameof(EventAggregationBucket.None) },
                Text("timezone", "ID", "Time zone of the periods.") with { Aliases = ["time-zone-id"], Default = "UTC" },
                List("measure", "OPERATION:FIELD:NAME:TIME", "What to compute: Count, DistinctCount, FirstSeen, LastSeen or Rate. All after the operation is optional.") with { Default = "Count" },
                Number("top", "Only the largest groups. 0 returns all.") with { Default = "0" },
                Choice<EventAggregationTopScope>("top-scope", "SCOPE", "Find the largest groups overall or in each period.") with { Default = nameof(EventAggregationTopScope.GlobalGroup) },
                Text("ranking-measure", "NAME", "The measure that decides which groups are largest."),
                Time("window-start", "Start of the time that rates refer to."),
                Time("window-end", "End of the time that rates refer to.")),
            .. Reading(),
            .. In(Output,
                Json,
                File("html", "Write an HTML report.") with { Aliases = ["html-path"] },
                File("excel", "Write an Excel workbook.") with { Aliases = ["excel-path"] },
                File("csv", "Write a CSV file.") with { Aliases = ["csv-path"] },
                Title,
                Switch("require-complete", "Return exit code 2 when something could not be read."),
                Switch("explain", "Show how --store is counted, without reading events.")),
            .. In(Advanced,
                Number("maximum-groups", "Most groups to keep.") with { Default = "25000" },
                Number("maximum-distinct", "Most different values for DistinctCount.") with { Default = "100000", Aliases = ["maximum-distinct-values"] },
                Number("maximum-state-bytes", "Most memory for the groups.", maximum: long.MaxValue) with { Default = "67108864" })
        ],
        Examples = [
            ("Events for each provider and level", "evx measure --log System --since 7d --group-by Provider,Level --top 10"),
            ("Failed sign-ins for each account and hour", "evx measure --type ADUserLogonFailed --since 24h --group-by ObjectAffected --bucket Hour"),
            ("How many computers each account used", "evx measure --store events.db --type ADUserLogon --group-by ObjectAffected --measure DistinctCount:Computer:Computers")
        ]
    };

    private static CliCommand KerberosImpact() => new("kerberos-impact", string.Empty, "Show who still depends on Kerberos RC4.") {
        Usage = ["--store FILE [options]"],
        Notes = ["Reads the KDCsvc events 201 to 209 that 'evx query --type KerberosKdcRc4Audit --write-store FILE' collected."],
        Options = [
            File("store", "The event store with the collected events.") with { IsRequired = true, Aliases = ["from-store"] },
            Since, Start, End, Max("0"),
            Number("max-candidates", "Most stored events to look at.", maximum: long.MaxValue) with { Default = "100000", Aliases = ["max-events-scanned"] },
            Number("maximum-groups", "Most combinations of controller, account and service.") with { Default = "10000" },
            Number("maximum-evidence-per-group", "Most events to name for each combination.") with { Default = "25" },
            Json
        ],
        Examples = [("What the last 30 days show", "evx kerberos-impact --store events.db --since 30d")]
    };
}

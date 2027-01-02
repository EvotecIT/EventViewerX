#if NET10_0
using System.Text.Json;
using EventViewerX.Cli;
using EventViewerX.Reporting;
using EventViewerX.Storage;
using Mailozaurr;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestCliCommandLine {
    private static readonly string Logs = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs"));

    [Theory]
    [InlineData("query --log System --oldest false", "oldest", null)]
    [InlineData("query --log System --oldest", "oldest", "true")]
    [InlineData("collector create --name N --type OSCrash --apply false", "apply", null)]
    [InlineData("query --log System --max-events 5", "max", "5")]
    [InlineData("query --log-name=System", "log", "System")]
    [InlineData("query --log System,Application --log Setup", "log", "System|Application|Setup")]
    [InlineData("query --type aduserlogonfailed", "type", "ADUserLogonFailed")]
    [InlineData("diagnostics code --value -2147024891", "value", "-2147024891")]
    public void OptionsHaveTheValuesThatWereTyped(string commandLine, string option, string? expected) {
        var arguments = new CliArguments(commandLine.Split(' '));

        Assert.Equal(expected != null, arguments.Has(option));
        Assert.Equal(expected ?? string.Empty, string.Join('|', arguments.GetMany(option)));
    }

    [Theory]
    [InlineData("querry", "Did you mean query?")]
    [InlineData("store pruen", "Did you mean prune?")]
    [InlineData("query --log System --evnt-id 3", "Did you mean --event-id?")]
    [InlineData("query --log System -max 3", "Did you mean --max?")]
    [InlineData("report --log System --html", "--html needs a value")]
    [InlineData("query --path a.evtx --write-store --max 3", "--write-store needs a value")]
    [InlineData("query --json System", "Unexpected 'System'")]
    [InlineData("query --log System --oldest maybe", "Unexpected 'maybe'")]
    [InlineData("query --log System Application", "commas")]
    [InlineData("query --log System --level Eror", "Did you mean Error?")]
    [InlineData("detect --log System --report-kind foo", "--report-kind accepts")]
    [InlineData("query --log System --max many", "'many'")]
    [InlineData("query --log System --start 2026-01-01 --since 1h", "--start and --since")]
    [InlineData("store prune --path a.db", "needs --before")]
    [InlineData("store prune --path a.db --before 05/06/2026", "'05/06/2026'")]
    [InlineData("query --log System --start 05/06/2026", "such as 2026-01-31")]
    [InlineData("query --log System --end 30.12.2026", "such as 2026-01-31")]
    [InlineData("watch --log System --interval 5m", "--interval needs --mail-profile or --outbox")]
    [InlineData("watch --log System --mail-profile p --mail-to a@example.com --outbox-maximum-bytes 5", "--outbox-maximum-bytes needs --outbox")]
    [InlineData("forward --log System --to syslog --server localhost --ignore-stale-bookmark", "--ignore-stale-bookmark needs --checkpoint-store")]
    public void MistakesAreRefusedAndExplained(string commandLine, string expected) {
        var exception = Assert.Throws<CliUsageException>(() => new CliArguments(commandLine.Split(' ')));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("05/06/2026T08:00:00Z", "such as 2026-01-31T08:00:00Z")]
    [InlineData("2026-06-05T08:00:00", "explicit UTC offset")]
    public async Task AnUnclearCaptureTimeIsRefusedBeforeAnythingIsCreated(string time, string expected) {
        string folder = Path.Combine(Path.GetTempPath(), "evx-never-" + Guid.NewGuid().ToString("N"));

        (int exitCode, _, string error) = await TestCliDiagnostics.RunAsync(["investigation", "create", "--directory", folder, "--log", Path.Combine(Logs, "NamedFilterExamples.evtx"), "--captured-at", time]);

        Assert.Equal(1, exitCode);
        Assert.Contains(expected, error);
        Assert.False(Directory.Exists(folder));
    }

    [Theory]
    [InlineData("2026-06-05", true)]
    [InlineData("2026/06/05", true)]
    [InlineData("2026-06-05T10:00:00Z", true)]
    [InlineData("2026-06-05T10:00:00.123-05:00", true)]
    [InlineData("2026-06-05 10:00 -05:00", true)]
    [InlineData("5 Jun 2026", true)]
    [InlineData("08:30", true)]
    [InlineData("05/06/2026", false)]
    [InlineData("5-6-2026 10:00", false)]
    [InlineData("05/06", false)]
    [InlineData("05.06.26", false)]
    [InlineData("05  /  06/2026", false)]
    [InlineData("05 06 2026", false)]
    [InlineData("05,06,2026", false)]
    [InlineData("10:00 05 06 2026", false)]
    [InlineData("2026 06 05", true)]
    [InlineData("2026 / 06 / 05", true)]
    [InlineData("Jun 5 2026 10:00", true)]
    public void DatesMeanTheSameDayForEverybody(string value, bool isAccepted) =>
        Assert.Equal(isAccepted, CliValues.TryParseTime(value, out _));

    [Theory]
    [InlineData("30m", "00:30:00")]
    [InlineData("24h", "1.00:00:00")]
    [InlineData("7d", "7.00:00:00")]
    [InlineData("1d12h", "1.12:00:00")]
    [InlineData("1.5h", "01:30:00")]
    [InlineData("24:00:00", "1.00:00:00")]
    [InlineData("01:30", "01:30:00")]
    [InlineData("1.12:00:00", "1.12:00:00")]
    [InlineData("30.00:00:00", "30.00:00:00")]
    [InlineData("0", "00:00:00")]
    [InlineData("30", null)]
    [InlineData("-01:00:00", null)]
    [InlineData("5 parsecs", null)]
    public void DurationsMeanWhatTheySay(string value, string? expected) {
        bool isValid = CliValues.TryParseDuration(value, out TimeSpan duration);

        Assert.Equal(expected != null, isValid);
        if (expected != null) { Assert.Equal(expected, duration.ToString()); }
    }

    [Fact]
    public void HelpHasExamplesThatWorkAndOneMeaningForEachOption() {
        Assert.All(CliCommands.All, static command => {
            string[] names = command.Options.SelectMany(static option => option.Aliases.Prepend(option.Name)).ToArray();
            Assert.Equal(names.Distinct(StringComparer.OrdinalIgnoreCase), names);
            Assert.NotEmpty(command.Examples);
            Assert.All(command.Examples, static example => _ = new CliArguments(example.Code.Split('>')[0].Trim().Split(' ')[1..]));
        });
    }

    [Theory]
    [InlineData("--help", "kerberos-impact", "130")]
    [InlineData("help store", "store reset-checkpoint", "store prune")]
    [InlineData("watch -h", "--checkpoint-store FILE", "evx watch --log")]
    public async Task HelpIsShownInsteadOfRunningTheCommand(string commandLine, string first, string second) {
        (int exitCode, string output, string error) = await TestCliDiagnostics.RunAsync(commandLine.Split(' '));

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        Assert.Contains(first, output, StringComparison.Ordinal);
        Assert.Contains(second, output, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("query --store")]
    [InlineData("measure --store")]
    [InlineData("report --html missing.html --store")]
    [InlineData("detect --store")]
    [InlineData("kerberos-impact --store")]
    [InlineData("store prune --before 2020-01-01 --path")]
    [InlineData("store checkpoints --path")]
    [InlineData("store retention --events-for 30d --path")]
    [InlineData("store reset-checkpoint --consumer c --computer WEC01 --container ForwardedEvents --path")]
    public async Task MissingStoreIsAnErrorAndIsNotCreated(string commandLine) {
        string store = Path.Combine(Path.GetTempPath(), $"evx-{Guid.NewGuid():N}.db");

        (int exitCode, string output, string error) = await TestCliDiagnostics.RunAsync([.. commandLine.Split(' '), store]);

        Assert.Equal(1, exitCode);
        Assert.Empty(output);
        Assert.Equal($"The event store '{store}' does not exist.", error.Trim());
        Assert.False(File.Exists(store));
    }

    [Fact]
    public async Task QueryReadsFilesThatAPatternNamesWithMoreEventIdsThanOneFilterHolds() {
        string ids = string.Join(',', Enumerable.Range(1, 30).Append(7040));
        (int exitCode, string output, string error) = await TestCliDiagnostics.RunAsync(
            ["query", "--path", Path.Combine(Logs, "NamedFilterExampl??.evtx"), "--event-id", ids, "--level", "Informational"]);

        Assert.Equal(0, exitCode);
        Assert.Empty(error);
        int expected = EventLogEngine.ReadFile(new EventLogFileQuery(Path.Combine(Logs, "NamedFilterExamples.evtx")))
            .Count(static source => source.Id is (>= 1 and <= 30) or 7040 && source.Level == (byte)Level.Informational);
        Assert.True(expected > 0);
        Assert.Equal(expected, output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);
    }

    [Theory]
    [InlineData("query", "\"SourceLog\":\"Application\"")]
    [InlineData("measure --group-by SourceLog", "\"SourceLog\":\"Application\"")]
    public async Task ACommandOnSeveralLogsNamesTheOneThatCannotBeRead(string command, string expected) {
        string[] arguments = [.. command.Split(' '), "--log", "Application,EventViewerX-Missing", "--max", "1"];

        (int exitCode, string output, string error) = await TestCliDiagnostics.RunAsync([.. arguments, "--require-complete"]);

        Assert.Equal(2, exitCode);
        Assert.Contains(expected, output, StringComparison.Ordinal);
        Assert.Contains("EventViewerX-Missing", error, StringComparison.Ordinal);
        Assert.Equal(0, (await TestCliDiagnostics.RunAsync(arguments)).ExitCode);
    }

    [Fact]
    public async Task DetectReportsADamagedFileAndChecksTheOthers() {
        string folder = Directory.CreateTempSubdirectory("evx-detect-").FullName;
        try {
            string damaged = Path.Combine(folder, "a-damaged.evtx");
            File.WriteAllBytes(damaged, new byte[70000]);
            File.Copy(Path.Combine(Logs, "NamedFilterExamples.evtx"), Path.Combine(folder, "b-good.evtx"));
            string rule = Path.Combine(folder, "rule.yml");
            File.WriteAllText(rule, """
                title: Service start type changed
                id: 7a1d5f0e-3f55-4a43-9d1c-2f1f3a1c7040
                status: test
                logsource:
                    product: windows
                    service: system
                detection:
                    selection:
                        EventID: 7040
                    condition: selection
                level: low
                """);

            (int exitCode, string output, string error) = await TestCliDiagnostics.RunAsync(
                ["detect", "--path", folder, "--sigma", rule]);

            Assert.Equal(2, exitCode);
            Assert.Contains("Service start type changed", output, StringComparison.Ordinal);
            Assert.Contains(damaged, error, StringComparison.Ordinal);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task SavedPositionsAreListedAndRemovedByLogName() {
        string folder = Directory.CreateTempSubdirectory("evx-positions-").FullName;
        try {
            string path = Path.Combine(folder, "positions.db");
            var store = new EventStore(path);
            foreach (string container in new[] { "System|0A", "System|0B", "Security|0C" }) {
                await store.AdvanceCheckpointAsync(new EventStoreCheckpoint {
                    Consumer = "evx-watch", Computer = "WEC01.contoso.com", Container = container, RecordId = 7
                }, null);
            }
            string[] reset = ["store", "reset-checkpoint", "--path", path, "--consumer", "evx-watch", "--computer", "wec01.contoso.com.", "--container", "system"];

            (int exitCode, string output, _) = await TestCliDiagnostics.RunAsync(["store", "checkpoints", "--path", path]);
            Assert.Equal(0, exitCode);
            Assert.Equal(["Security", "System", "System"], JsonDocument.Parse(output).RootElement.EnumerateArray()
                .Select(static position => position.GetProperty("Log").GetString()));

            Assert.Equal(0, (await TestCliDiagnostics.RunAsync(reset)).ExitCode);
            Assert.Equal("Security|0C", Assert.Single(await store.GetCheckpointsAsync()).Container);
            Assert.Equal(1, (await TestCliDiagnostics.RunAsync(reset)).ExitCode);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    private sealed class ApplicationEventsFactAttribute : FactAttribute {
        public ApplicationEventsFactAttribute() {
            if (EventLogEngine.ReadChannel(new EventLogChannelQuery("Application") { ReadMode = EventReadMode.Metadata, MaxEvents = 6 }).Count() < 6) {
                Skip = "The Application log of this computer has fewer than six events.";
            }
        }
    }

    [ApplicationEventsFact]
    public async Task WatchWithAMailDryRunOnlySaysWhatItWouldSend() {
        const string log = "Application";
        string folder = Directory.CreateTempSubdirectory("evx-watch-").FullName;
        try {
            var profiles = new MailApplicationOptions();
            profiles.ProfileStore.DirectoryPath = folder;
            profiles.ProfileStore.FileName = "profiles.json";
            await new MailApplicationBuilder(profiles).Build().ProfileStore.SaveAsync(new MailProfile {
                Id = "alerts", DisplayName = "Alerts", Kind = MailProfileKind.Smtp, DefaultSender = "events@example.com",
                Settings = new Dictionary<string, string> { [MailProfileSettingsKeys.Server] = "127.0.0.1" }
            });
            // The watch starts after an event that is already followed by others, so it needs no new ones.
            EventObject[] recent = EventLogEngine.ReadChannel(new EventLogChannelQuery(log) {
                ReadMode = EventReadMode.Metadata, IncludeBookmark = true, MaxEvents = 6
            }).ToArray();
            EventObject start = recent.Last();
            var store = new EventStore(Path.Combine(folder, "positions.db"));
            await store.AdvanceCheckpointAsync(new EventStoreCheckpoint {
                Consumer = "evx-watch", Computer = Environment.MachineName, RecordId = start.RecordId, BookmarkXml = start.BookmarkXml,
                Container = Program.CreateWatchCheckpointContainer("APPLICATION", "APPLICATION\n" + string.Join('\n', Program.DescribeFilter(new EventFilter())))
            }, null);
            string outbox = Path.Combine(folder, "outbox");
            string summary = Path.Combine(folder, "summary.json");

            (int exitCode, _, string error) = await TestCliDiagnostics.RunAsync([
                "watch", "--log", log, "--stop-after", "3", "--timeout", "30s", "--summary-file", summary,
                "--mail-profile", "alerts", "--mail-to", "operations@example.com", "--mail-profile-store", Path.Combine(folder, "profiles.json"),
                "--mail-dry-run", "--outbox", outbox, "--checkpoint-store", store.Path]);

            Assert.True(exitCode == 0, error);
            Assert.Contains("would send", error, StringComparison.Ordinal);
            Assert.Contains("operations@example.com", error, StringComparison.Ordinal);
            Assert.False(Directory.Exists(outbox));
            JsonElement counts = JsonDocument.Parse(File.ReadAllText(summary)).RootElement;
            Assert.Equal(3, counts.GetProperty("Processed").GetInt32());
            Assert.Equal(0, counts.GetProperty("PendingNotifications").GetInt32());
            Assert.Equal(start.RecordId, Assert.Single(await store.GetCheckpointsAsync()).RecordId);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void EventTypesWithManyEventIdsHaveANameForTheirSavedPosition(bool collector) {
        foreach (EventType type in new[] {
            EventType.ActiveDirectoryChanges, EventType.ActiveDirectoryAccountLifecycle,
            EventType.GroupPolicyActivity, EventType.ClientGroupPoliciesApplication }) {
            foreach (var source in EventTypeCatalog.GetSources([type])) {
                Assert.NotEmpty(Program.DescribeSource(source.LogName, source.EventIds, source.ProviderNames, collector));
            }
        }
        // Positions saved by earlier versions are found by this text.
        Assert.Equal(
            EventDefinitionCompiler.BuildSourceXPath("System", [41, 6008], ["EventLog", "Microsoft-Windows-Kernel-Power"], collector),
            Program.DescribeSource("System", [6008, 41], ["Microsoft-Windows-Kernel-Power", "EventLog"], collector));
    }

    [ApplicationEventsFact]
    public async Task AMailDryRunDoesNotTakeThePositionOfAnotherWatch() {
        string folder = Directory.CreateTempSubdirectory("evx-watch-").FullName;
        try {
            var profiles = new MailApplicationOptions();
            profiles.ProfileStore.DirectoryPath = folder;
            profiles.ProfileStore.FileName = "profiles.json";
            await new MailApplicationBuilder(profiles).Build().ProfileStore.SaveAsync(new MailProfile {
                Id = "alerts", DisplayName = "Alerts", Kind = MailProfileKind.Smtp, DefaultSender = "events@example.com",
                Settings = new Dictionary<string, string> { [MailProfileSettingsKeys.Server] = "127.0.0.1" }
            });
            // A definition without a provider has the name that earlier versions used for the event type.
            string container = Program.CreateWatchCheckpointContainer("Security", EventDefinitionCompiler.BuildSourceXPath("Security", [4740], [], false));
            var store = new EventStore(Path.Combine(folder, "positions.db"));
            await store.AdvanceCheckpointAsync(new EventStoreCheckpoint {
                Consumer = "evx-watch", Computer = Environment.MachineName, RecordId = 1, Container = container
            }, null);

            // Without administrator rights the watch can't open the log. The position has to stay in both cases.
            await TestCliDiagnostics.RunAsync([
                "watch", "--type", "ADUserLockouts", "--timeout", "1s",
                "--mail-profile", "alerts", "--mail-to", "operations@example.com", "--mail-profile-store", Path.Combine(folder, "profiles.json"),
                "--mail-dry-run", "--checkpoint-store", store.Path]);

            Assert.Equal(container, Assert.Single(await store.GetCheckpointsAsync()).Container);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task MeasureSaysThatNoEventHasTheField() {
        (int exitCode, _, string error) = await TestCliDiagnostics.RunAsync(
            ["measure", "--path", Path.Combine(Logs, "NamedFilterExamples.evtx"), "--group-by", "Provder,Level"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("'Provder'", error, StringComparison.Ordinal);
        Assert.Contains("Did you mean Provider?", error, StringComparison.Ordinal);
        Assert.DoesNotContain("'Level'", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("param1", "Metadata", "None")]
    [InlineData("Message", "StructuredData", "None")]
    [InlineData("Message", "StructuredData", "Transport")]
    public async Task MeasureRefusesAReadModeWithoutTheFieldAndReadsItByDefault(string field, string mode, string duplicates) {
        string[] arguments = ["measure", "--path", Path.Combine(Logs, "NamedFilterExamples.evtx"),
            "--measure", $"DistinctCount:{field}:Values", "--duplicates", duplicates, "--json"];

        (int refused, string output, string error) = await TestCliDiagnostics.RunAsync([.. arguments, "--read-mode", mode]);
        (int accepted, string counted, _) = await TestCliDiagnostics.RunAsync(arguments);

        Assert.Equal(1, refused);
        Assert.Empty(output);
        Assert.Contains($"'{field}'", error, StringComparison.Ordinal);
        Assert.Equal(0, accepted);
        Assert.Contains($"\"Values\":{(field == "Message" ? 14 : 10)}", counted, StringComparison.Ordinal);
    }

    [Fact]
    public async Task MeasureSaysThatNoEventHasTheMeasuredField() {
        (int exitCode, _, string error) = await TestCliDiagnostics.RunAsync(
            ["measure", "--path", Path.Combine(Logs, "NamedFilterExamples.evtx"), "--measure", "DistinctCount:parm1"]);

        Assert.Equal(0, exitCode);
        Assert.Contains("--measure field 'parm1'", error, StringComparison.Ordinal);
    }

    [Fact]
    public void WatchedEventHasTheFieldsOfAQueriedEventAndTheNestedOnes() {
        EventObject source = EventLogEngine.ReadFile(new EventLogFileQuery(Path.Combine(Logs, "NamedFilterExamples.evtx")) { MaxEvents = 1 }).Single();
        EventReport report = EventReportEngine.Create([source]);
        IReadOnlyDictionary<string, object?> queried = EventReportJsonProjection.Project(report.Rows[0], report.Sections[0]);

        Dictionary<string, object?> watched = Program.ProjectWatched(source, []);

        Assert.Equal(JsonSerializer.Serialize(queried), JsonSerializer.Serialize(
            queried.Keys.ToDictionary(static name => name, name => watched[name])));
        Assert.Equal(report.Rows[0].Values.Keys, Assert.IsAssignableFrom<IReadOnlyDictionary<string, object?>>(watched["Values"]).Keys);
        Assert.Contains("NormalizedValues", watched.Keys);
    }

    [Theory]
    [InlineData(false, "{\"Id\":1}\n", "{\"Id\":3}\n")]
    [InlineData(true, "{\"Id\":1}\n", "{\"Id\":1}\n{\"Id\":3}\n")]
    [InlineData(true, "{\"Id\":1}\n{\"Id\":2,\"Mess", "{\"Id\":1}\n{\"Id\":3}\n")]
    [InlineData(true, "{\"Id\":1}\n{\"Id\":2}", "{\"Id\":1}\n{\"Id\":2}\n{\"Id\":3}\n")]
    [InlineData(true, "", "{\"Id\":3}\n")]
    public void AContinuedWatchKeepsItsEarlierLines(bool continues, string before, string expected) {
        string path = Path.Combine(Path.GetTempPath(), $"evx-{Guid.NewGuid():N}.jsonl");
        try {
            File.WriteAllText(path, before);
            using (var lines = new WatchJsonLines(path)) {
                lines.Begin(continues);
                lines.WriteLine("{\"Id\":3}");
                lines.Flush();
                using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
                Assert.Equal(expected, reader.ReadToEnd().Replace("\r\n", "\n"));
            }
        } finally {
            File.Delete(path);
        }
    }
}
#endif

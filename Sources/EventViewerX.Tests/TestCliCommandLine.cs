#if NET10_0
using System.Text.Json;
using EventViewerX.Cli;
using EventViewerX.Reporting;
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
    public void MistakesAreRefusedAndExplained(string commandLine, string expected) {
        var exception = Assert.Throws<CliUsageException>(() => new CliArguments(commandLine.Split(' ')));

        Assert.Contains(expected, exception.Message, StringComparison.Ordinal);
    }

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

    [Fact]
    public async Task QueryOfSeveralLogsNamesTheOneThatCannotBeRead() {
        (int exitCode, string output, string error) = await TestCliDiagnostics.RunAsync(
            ["query", "--log", "Application,EventViewerX-Missing", "--max", "1", "--require-complete"]);

        Assert.Equal(2, exitCode);
        Assert.Contains("\"SourceLog\":\"Application\"", output, StringComparison.Ordinal);
        Assert.Contains("EventViewerX-Missing", error, StringComparison.Ordinal);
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
}
#endif

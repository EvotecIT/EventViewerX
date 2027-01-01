#if NET10_0
using System.Diagnostics;
using EventViewerX.Cli;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestCliDiagnostics {
    [Theory]
    [InlineData(null)]
    [InlineData("--report-html")] // Keeps the events, so the findings are written elsewhere.
    public async Task DetectSaysWhatItCouldNotCheckWhenTheOutputIsRedirected(string? reportOption) {
        string log = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
        string report = Path.Combine(Path.GetTempPath(), $"evx-{Guid.NewGuid():N}.html");
        try {
            (int exitCode, _, string error) = await RunAsync(["detect", "--path", log, "--portable-evtx",
                .. reportOption == null ? Array.Empty<string>() : [reportOption, report]]);

            Assert.Equal(2, exitCode);
            Assert.Contains("Incomplete: The rules need logs that were not read: ", error);
        } finally {
            File.Delete(report);
        }
    }

    [Fact]
    public async Task ExplainRejectsUnavailableNativeTypesBeforeReturningAPredicatePlan() {
        (int exitCode, string output, string error) = await RunAsync(["query", "--type", "SqlDatabaseCreated", "--explain", "--where",
            EventPredicate.Compare("DatabaseName", EventPredicateOperator.Equal, "fixture").ToJson(indented: false)]);

        Assert.Equal(1, exitCode);
        Assert.Contains("SqlDatabaseCreated", error);
        Assert.Empty(output);
    }

    [Theory]
    [InlineData("--type ServiceFailure --log System", "--type and --log can't be combined")]
    [InlineData("--log System --path a.evtx", "--log and --path can't be combined")]
    [InlineData("--type ServiceFailure --where missing.json", "'missing.json' wasn't found")]
    public async Task AQueryThatCannotRunSaysWhy(string arguments, string expected) {
        (int exitCode, _, string error) = await RunAsync(["query", .. arguments.Split(' ')]);

        Assert.Equal(1, exitCode);
        Assert.Contains(expected, error);
    }

    [Theory]
    [InlineData("", "is empty")]
    [InlineData("a text file", "isn't an event log")]
    public async Task AFileThatIsNoEventLogIsNamed(string content, string expected) {
        string path = Path.Combine(Path.GetTempPath(), $"evx-{Guid.NewGuid():N}.evtx");
        try {
            File.WriteAllText(path, content);
            (_, _, string error) = await RunAsync(["query", "--path", path]);
            Assert.Contains(expected, error);
        } finally {
            File.Delete(path);
        }
    }

    [Fact]
    public async Task AStoreWithoutFieldsGivesAWarning() {
        string folder = Directory.CreateTempSubdirectory("evx-").FullName;
        try {
            string log = Path.GetFullPath(Path.Combine(
                AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
            (_, _, string error) = await RunAsync(["query", "--path", log, "--max", "1", "--read-mode", "Metadata", "--write-store", Path.Combine(folder, "events.db")]);
            Assert.Contains("without their fields", error);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    internal static async Task<(int ExitCode, string Output, string Error)> RunAsync(string[] arguments) {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
        };
        start.ArgumentList.Add(typeof(EventNotificationMailDelivery).Assembly.Location);
        foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("CLI process did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try {
            await process.WaitForExitAsync(deadline.Token);
            return (process.ExitCode, await output, await error);
        } finally {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }
    }
}
#endif
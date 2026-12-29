using System.Diagnostics;
using System.Text.Json;
using EventViewerX.Sigma;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestSigmaRuleSets : IDisposable {
    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"eventviewerx-sigma-{Guid.NewGuid():N}");

    public TestSigmaRuleSets() => Directory.CreateDirectory(Path.Combine(_folder, "sub"));

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public void FolderRunsSupportedRulesAndExplainsEverySkippedOne() {
        Write("a-supported.yml", Rule("Service changed", "service_changed"));
        Write("b-base.yml", Rule("Counted only", "counted_only"));
        Write("c-refused-correlation.yml", Correlation("Refused correlation", "counted_only", timespan: "1M"));
        Write("d-dependent-correlation.yaml", Correlation("Dependent correlation", "linux_rule"));
        Write("e-broken.yml", "title: Broken\ndetection: [");
        Write("sub/f-linux.yml", Rule("Linux rule", "linux_rule", "linux"));
        Write("notes.txt", "not a rule");

        SigmaCompilationResult result = SigmaRuleCompiler.Load(_folder);

        Assert.Equal("Service changed", Assert.Single(result.CompilePlan(tuning: null, requireAll: false).Rules).Title);
        Assert.Equal(
            [
                ("b-base.yml", "Counted only", "EVXSIGMA211", false),
                ("c-refused-correlation.yml", "Refused correlation", "EVXSIGMA207", false),
                ("d-dependent-correlation.yaml", "Dependent correlation", "EVXSIGMA210", false),
                ("e-broken.yml", "", "EVXSIGMA001", true),
                ("f-linux.yml", "Linux rule", "EVXSIGMA021", false)
            ],
            result.SkippedRules.Select(static rule => (Path.GetFileName(rule.Path)!, rule.Title, rule.Code, rule.IsMalformed)));
        Assert.Contains("'Linux rule', which is skipped. EVXSIGMA021", result.SkippedRules[2].Reason);
        Assert.Equal("1 of 6 Sigma rules can run. Skipped: 4 unsupported, 1 malformed.", result.Summary);
        Assert.False(result.IsSupported);
        Assert.Throws<InvalidDataException>(() => result.CompilePlan());
    }

    [Fact]
    public void SetWithoutARunnableRuleFailsAndSaysWhy() {
        Write("linux.yml", Rule("Linux rule", "linux_rule", "linux"));

        SigmaCompilationResult result = SigmaRuleCompiler.Load(Path.Combine(_folder, "*.yml"));

        InvalidDataException failure = Assert.Throws<InvalidDataException>(() => result.GetRules(requireAll: false));
        Assert.Contains("'Linux rule'. EVXSIGMA021", failure.Message);
    }

    [Fact]
    public void CorrelationDoesNotUseAnotherRuleThatSharesTheNameOfASkippedOne() {
        Write("a.yml", Rule("Supported", "shared_name"));
        Write("b.yml", Rule("Linux rule", "shared_name", "linux"));
        Write("c.yml", Correlation("Correlation", "shared_name"));

        SigmaCompilationResult result = SigmaRuleCompiler.Load(_folder);

        Assert.Empty(result.Rules);
        Assert.Equal(["EVXSIGMA211", "EVXSIGMA021", "EVXSIGMA210"], result.SkippedRules.Select(static rule => rule.Code));
    }

    [Theory]
    [InlineData("repeated_id", "EVXSIGMA210")]
    [InlineData("first_name", null)]
    public void CorrelationUsesTheFirstRuleOfADuplicatedIdOnlyWhenItNamesThatRule(string reference, string? code) {
        const string id = "81818181-8181-4181-8181-818181818181";
        Write("a.yml", Rule("First", "first_name", id: id));
        Write("b.yml", Rule("Repeated", "repeated_id", id: id));
        Write("c.yml", Rule("Other", "repeated_id"));
        Write("d.yml", Correlation("Correlation", reference));

        SigmaCompilationResult result = SigmaRuleCompiler.Load(_folder);

        Assert.Equal(code, result.SkippedRules.SingleOrDefault(static rule => rule.Title == "Correlation")?.Code);
    }

    [Fact]
    public void CorrelationDoesNotUseARuleWhoseNameIsADuplicatedId() {
        const string id = "81818181-8181-4181-8181-818181818181";
        const string wanted = "82828282-8282-4282-8282-828282828282";
        Write("a.yml", Rule("Unrelated", id, id: wanted));
        Write("b.yml", Rule("First", "first_name", id: id));
        Write("c.yml", Rule("Repeated", wanted, id: id));
        Write("d.yml", Correlation("Correlation", wanted));

        SigmaCompilationResult result = SigmaRuleCompiler.Load(_folder);

        Assert.Equal("EVXSIGMA210", result.SkippedRules.SingleOrDefault(static rule => rule.Title == "Correlation")?.Code);
    }

    [Theory]
    [InlineData("base_rule", "generate: []")]
    [InlineData("base_rule, {}", "generate: false")]
    public void MalformedCorrelationDoesNotLeaveItsBaseRuleRunning(string rules, string generate) {
        Write("a.yml", Rule("Base", "base_rule"));
        Write("b.yml", Correlation("Correlation", rules).Replace("generate: false", generate));

        Assert.Empty(SigmaRuleCompiler.Load(_folder).Rules);
    }

    [Theory]
    [InlineData("skipped", "skipped", false, true)]
    [InlineData("skipped", "skipped generate", true, false)]
    [InlineData("skipped generate", "skipped", true, false)]
    [InlineData("running", "skipped", false, false)]
    [InlineData("skipped", "running", false, false)]
    [InlineData("running", "skipped generate", true, false)]
    [InlineData("skipped generate", "running", true, false)]
    [InlineData("running generate", "skipped", true, false)]
    [InlineData("skipped", "running generate", true, false)]
    [InlineData("running", "running generate", true, false)]
    [InlineData("running generate", "running", true, false)]
    public void BaseRuleRunsWhenAnyOfItsCorrelationsGeneratesIt(string first, string second, bool runs, bool isReported) {
        Write("a.yml", Rule("Base", "base_rule"));
        Write("b.yml", CreateCorrelation("First", first));
        Write("c.yml", CreateCorrelation("Second", second));

        SigmaCompilationResult result = SigmaRuleCompiler.Load(_folder);

        Assert.Equal(runs, result.Rules.Any(static rule => rule.Definition.Title == "Base"));
        SigmaSkippedRule? skipped = result.SkippedRules.SingleOrDefault(static rule => rule.Title == "Base");
        Assert.Equal(isReported ? "Only skipped correlations use this rule: 'First', 'Second'." : null, skipped?.Reason);

        static string CreateCorrelation(string title, string kind) => Correlation(
            title,
            "base_rule",
            kind.StartsWith("skipped", StringComparison.Ordinal) ? "[TargetUserName, IpAddress]" : "[TargetUserName]",
            kind.EndsWith("generate", StringComparison.Ordinal));
    }

#if NET10_0
    [Theory]
    [InlineData(null)]
    [InlineData("--explain")]
    [InlineData("--sigma-require-all")]
    public async Task DetectReportsSkippedRulesInFindingsAndFile(string? option) {
        Write("a.yml", Rule("Service changed", "service_changed"));
        Write("b.yml", Rule("Linux rule", "linux_rule", "linux"));
        string skippedPath = Path.Combine(_folder, "skipped.jsonl");
        string log = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet") {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true
        };
        string[] arguments = [
            typeof(Cli.EventNotificationMailDelivery).Assembly.Location, "detect", "--path", log, "--portable-evtx", "--max", "0",
            "--sigma", _folder, "--sigma-skipped-jsonl", skippedPath, .. option == null ? Array.Empty<string>() : [option]
        ];
        foreach (string argument in arguments) { start.ArgumentList.Add(argument); }
        using Process process = Process.Start(start) ?? throw new InvalidOperationException("CLI process did not start.");
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        Task<string> error = process.StandardError.ReadToEndAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try {
            await process.WaitForExitAsync(deadline.Token);
        } finally {
            if (!process.HasExited) { process.Kill(entireProcessTree: true); await process.WaitForExitAsync(); }
        }

        const string summary = "1 of 2 Sigma rules can run. Skipped: 1 unsupported, 0 malformed.";
        Assert.Single((await error).Split('\n'), line => line.Contains(summary, StringComparison.Ordinal));
        using JsonDocument skipped = JsonDocument.Parse(Assert.Single(File.ReadAllLines(skippedPath)));
        Assert.Equal("Linux rule", skipped.RootElement.GetProperty("title").GetString());
        Assert.Equal("EVXSIGMA021", skipped.RootElement.GetProperty("code").GetString());
        string[] findings = (await output).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (option == "--sigma-require-all") {
            Assert.Equal(1, process.ExitCode);
            Assert.Empty(findings);
            return;
        }
        Assert.Equal(2, process.ExitCode);
        Assert.NotEmpty(findings);
        if (option == "--explain") {
            return;
        }
        using JsonDocument finding = JsonDocument.Parse(findings[0]);
        Assert.Contains(summary, finding.RootElement.GetProperty("coverage").GetProperty("failures")
            .EnumerateArray().Select(static item => item.GetString()));
    }
#endif

    private void Write(string name, string yaml) => File.WriteAllText(Path.Combine(_folder, name), yaml);

    private static string Rule(string title, string name, string product = "windows", string? id = null) => $$"""
        title: {{title}}
        id: {{id ?? Guid.NewGuid().ToString()}}
        name: {{name}}
        logsource:
          product: {{product}}
          service: system
        detection:
          selection:
            EventID: 7040
          condition: selection
        """;

    private static string Correlation(string title, string rule, string groupBy = "[TargetUserName]", bool generate = false, string timespan = "5m") => $$"""
        title: {{title}}
        id: {{Guid.NewGuid()}}
        correlation:
          type: event_count
          rules: [{{rule}}]
          group-by: {{groupBy}}
          timespan: {{timespan}}
          generate: {{(generate ? "true" : "false")}}
          condition:
            gte: 2
        """;
}

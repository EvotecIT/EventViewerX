using EventViewerX.Sigma;
using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestSigmaDetection {
    [Fact]
    public void ARuleReadsTheRecordedValueWhenATypeHasAFieldOfThatName() {
        // The failed sign-in type turns SubStatus into the name of the code.
        SigmaCompilationResult compilation = SigmaRuleCompiler.CompileYaml("""
            title: Wrong password
            id: 51515151-5151-4151-8151-515151515151
            logsource:
              product: windows
              service: security
            detection:
              selection:
                EventID: 4625
                SubStatus|contains: 'C000006A'
              condition: selection
            """);
        EventObject source = new SavedEventRecord {
            ProviderName = "Microsoft-Windows-Security-Auditing", Channel = "Security", EventId = 4625, Computer = "server-fixture",
            TimeCreatedUtc = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc),
            Data = new Dictionary<string, string> { ["TargetUserName"] = "alice", ["SubStatus"] = "0xc000006a" }
        }.ToEventObject("fixture", EventReadMode.StructuredData);

        EventDetectionPlan plan = EventDetectionPlan.Compile(compilation.Rules.Concat(EventDetectionCatalog.GetBuiltInRules()));
        Assert.Contains(EventDetectionEngine.Evaluate(new[] { source }, plan).Findings, static finding => finding.RuleId.Contains("51515151"));
    }

    [Theory]
    [InlineData("|contains", "alpha*omega", "prefix alpha middle omega suffix", true)]
    [InlineData("|startswith", "alpha*omega", "alpha middle omega suffix", true)]
    [InlineData("|startswith", "alpha*omega", "prefix alpha middle omega", false)]
    [InlineData("|endswith", "alpha*omega", "prefix alpha middle omega", true)]
    [InlineData("|endswith", "alpha*omega", "alpha middle omega suffix", false)]
    [InlineData("", @"alpha\*omega", "alpha*omega", true)]
    [InlineData("", @"alpha\*omega", "alpha middle omega", false)]
    [InlineData("", "alpha?omega", "alpha\nomega", true)]
    [InlineData("", "`alpha*omega", "`alpha middle omega", true)]
    [InlineData("|re", "^ALPHA$", "alpha", false)]
    [InlineData("|re", "^ALPHA$", "ALPHA", true)]
    [InlineData("|contains|cased", "ALPHA*omega", "alpha middle omega", false)]
    public void SigmaStringsPreserveWildcardEscapeAndCaseSemantics(string modifier, string value, string actual, bool matched) {
        string yaml = $"""
            title: Sigma string contract
            id: string-contract
            logsource:
              product: windows
              service: security
            detection:
              selection:
                EventID: 4624
                CommandLine{modifier}: '{value}'
              condition: selection
            """;
        SigmaCompilationResult compilation = SigmaRuleCompiler.CompileYaml(yaml);
        Assert.True(compilation.IsSupported);
        EventObject source = CreateEvent(4624, 1);
        source.Data["CommandLine"] = actual;
        EventDetectionExecutionResult result = EventDetectionEngine.Evaluate(new[] { source }, compilation.CompilePlan());
        Assert.Equal(matched ? 1 : 0, result.Findings.Count);
    }
}

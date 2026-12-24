using System.Text;
using EventViewerX.Sigma;
using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestSigmaDetection {
    [Fact]
    public void GeneratedSigmaIdentityStaysStableAcrossAliasesAndEmptyListItems() {
        const string yaml = """
            title: Sigma source identity
            status: test
            logsource:
              product: windows
              service: security
            detection:
              first: &shared
                EventID: 4624
                LogonType: '3'
                CommandLine|contains: ['', '-']
              second: *shared
              condition: first and second
            """;

        SigmaCompilationResult result = SigmaRuleCompiler.CompileYaml(yaml);

        Assert.True(result.IsSupported);
        EventDetectionRuleDefinition rule = Assert.Single(result.Rules).Definition;
        Assert.Equal("SIGMA-generated-f1a256dbce2b9c4b6856a08a", rule.RuleId);
        Assert.Equal("F1A256DBCE2B9C4B6856A08A493C62C129DFD6DE5CED9894E7D8160FFBCDA8E1", rule.SourceHash);
    }

    [Theory]
    [InlineData("EventID: 4624\nEventID: 4625", "EVXSIGMA001")]
    [InlineData("EventID: 4624\n'EventID': 4625", "EVXSIGMA001")]
    [InlineData("1: a\n'1': b", "EVXSIGMA001")]
    [InlineData("EventID: 4624\neventid: 4625", "EVXSIGMA004")]
    [InlineData("EventID: [4624", "EVXSIGMA001")]
    [InlineData("EventID: *missing", "EVXSIGMA001")]
    public void InvalidSigmaYamlProducesOneStructuredError(string selection, string code) {
        SigmaCompilationResult result = SigmaRuleCompiler.CompileYaml(CreateRuleWithSelection(selection));

        Assert.False(result.IsSupported);
        Assert.Empty(result.Rules);
        Assert.Equal(code, Assert.Single(result.Diagnostics).Code);
    }

    [Fact]
    public void DeeplyNestedSigmaYamlIsRejectedInsteadOfThrowing() {
        string nested = "Nested: " + new string('[', 70) + new string(']', 70);

        SigmaCompilationResult result = SigmaRuleCompiler.CompileYaml(CreateRuleWithSelection(nested));

        Assert.False(result.IsSupported);
        Assert.Equal("EVXSIGMA001", Assert.Single(result.Diagnostics).Code);
    }

    private static string CreateRuleWithSelection(string selection) {
        var yaml = new StringBuilder("title: Sigma YAML contract\nid: yaml-contract\nlogsource:\n  product: windows\n  service: security\ndetection:\n  selection:\n");
        foreach (string line in selection.Split('\n')) {
            yaml.Append("    ").Append(line).Append('\n');
        }
        return yaml.Append("  condition: selection\n").ToString();
    }
}

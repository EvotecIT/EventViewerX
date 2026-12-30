namespace PSEventViewer;

/// <summary>Runs the tests of the built-in detections.</summary>
/// <para>Every rule comes with sample events: some that must be found, some that must not, and some right at the limit.</para>
/// <example>
///   <summary>Validate all built-in detection content</summary>
///   <code>Test-EVXDetectionPack</code>
///   <para>Every returned result should have IsMatch set to true.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md">Get-EVXDetectionCoverage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXDetectionPack")]
[OutputType(typeof(EventDetectionFixtureResult))]
public sealed class CmdletTestEVXDetectionPack : PSCmdlet {
    /// <summary>Optional stable rule identifier wildcard.</summary>
    [Parameter(Position = 0)]
    public string[] RuleId { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        WildcardPattern[] patterns = RuleId
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(static value => new WildcardPattern(value.Trim(), WildcardOptions.IgnoreCase))
            .ToArray();
        foreach (EventDetectionFixtureResult result in EventDetectionCatalog.TestBuiltInFixtures()) {
            string ruleId = result.Name.Split(' ')[0];
            if (patterns.Length == 0 || patterns.Any(pattern => pattern.IsMatch(ruleId))) {
                WriteObject(result, enumerateCollection: false);
            }
        }
    }
}

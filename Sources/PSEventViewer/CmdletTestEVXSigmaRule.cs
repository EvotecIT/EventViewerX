namespace PSEventViewer;

/// <summary>Checks whether Sigma rules can run in EventViewerX.</summary>
/// <para>Returns the rules that work and a reason for each one that does not. Nothing is skipped silently, and no rule is run.</para>
/// <example>
///   <summary>Validate a Sigma rule file</summary>
///   <code>Test-EVXSigmaRule -Path .\rules\suspicious-logon.yml</code>
///   <para>Returns the compiled rules, diagnostics, and IsSupported status.</para>
/// </example>
/// <example>
///   <summary>List the rules of a folder that do not run</summary>
///   <code>(Test-EVXSigmaRule -Path .\rules -TelemetryProfile WindowsSecurity).SkippedRules | Export-Csv .\skipped.csv -NoTypeInformation</code>
///   <para>SkippedRules holds the file, title, ID and reason of each skipped rule. Rules holds the ones that can run.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXSigmaRule.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsDiagnostic.Test, "EVXSigmaRule")]
[OutputType(typeof(SigmaCompilationResult))]
public sealed class CmdletTestEVXSigmaRule : PSCmdlet {
    private readonly List<string> _resolvedPaths = new();
    private readonly HashSet<string> _resolvedPathIdentities = new(FileSystemPathIdentity.Comparer);

    /// <summary>One or more Sigma YAML files to validate. A folder is read with its subfolders.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [Alias("FullName")]
    [SupportsWildcards]
    public string[] Path { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Explicit telemetry assumptions used for category-only Sigma log sources.
    /// Strict is lossless and rejects categories without exact native selectors.
    /// WindowsSecurity runs process creation rules on Security event 4688 and rejects rules that need fields the event does not hold.
    /// WindowsSysmonAndPowerShell reads Sysmon and PowerShell operational events.
    /// </summary>
    [Parameter]
    [ValidateSet("Strict", "WindowsSecurity", "WindowsSysmonAndPowerShell")]
    public string TelemetryProfile { get; set; } = "Strict";

    /// <inheritdoc />
    protected override void ProcessRecord() {
        foreach (string path in SigmaPathResolver.Resolve(SessionState, Path, nameof(Path))) {
            if (_resolvedPathIdentities.Add(path)) {
                _resolvedPaths.Add(path);
            }
        }
    }

    /// <inheritdoc />
    protected override void EndProcessing() {
        SigmaCompilationResult result = SigmaRuleCompiler.Load(
            _resolvedPaths,
            SigmaTelemetryProfile.Resolve(TelemetryProfile));
        WriteObject(result, enumerateCollection: false);
    }

}

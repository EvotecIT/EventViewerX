namespace PSEventViewer;

/// <summary>Loads Sigma rules, so that Invoke-EVXDetection can run them.</summary>
/// <para>Imported rules run in the same engine as the built-in ones.</para>
/// <para>Rules that EventViewerX does not support, and malformed files, are skipped with a warning that names the file, the rule and the reason. The import fails when no rule can run. Use RequireAll to fail when any rule is skipped, and Test-EVXSigmaRule to get the skipped rules as objects.</para>
/// <example>
///   <summary>Run imported Sigma rules over queried events</summary>
///   <code>$rules = Import-EVXSigmaRule -Path .\rules\*.yml; Get-EVXEvent -LogName Security -ReadMode StructuredDataAndMessage | Invoke-EVXDetection -Rule $rules</code>
///   <para>Compiles each file once and evaluates it with the shared EventViewerX detection engine.</para>
/// </example>
/// <example>
///   <summary>Import a rule folder only when every rule is supported</summary>
///   <code>Import-EVXSigmaRule -Path .\rules -TelemetryProfile WindowsSecurity -RequireAll</code>
///   <para>Reads the folder with its subfolders and fails when any rule is unsupported or any file is malformed.</para>
/// </example>
/// <example>
///   <summary>Create a versioned EventViewerX pack</summary>
///   <code>Import-EVXSigmaRule -Path .\rule.yml -AsPack -PackId contoso.windows -Version 1.0.0</code>
///   <para>Wraps supported Sigma rules in an integrity-protected native pack.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Import-EVXSigmaRule.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsData.Import, "EVXSigmaRule", DefaultParameterSetName = "Rule")]
[OutputType(typeof(IEventDetectionRule), ParameterSetName = new[] { "Rule" })]
[OutputType(typeof(EventDetectionPack), ParameterSetName = new[] { "Pack" })]
public sealed class CmdletImportEVXSigmaRule : PSCmdlet {
    private readonly List<string> _resolvedPaths = new();
    private readonly HashSet<string> _resolvedPathIdentities = new(FileSystemPathIdentity.Comparer);

    /// <summary>One or more Sigma YAML files to import. A folder is read with its subfolders.</summary>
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

    /// <summary>Fails when any rule is unsupported or any file is malformed, instead of skipping it with a warning.</summary>
    [Parameter]
    public SwitchParameter RequireAll { get; set; }

    /// <summary>Returns one versioned EventViewerX pack instead of individual rules.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Pack")]
    public SwitchParameter AsPack { get; set; }

    /// <summary>Stable pack identifier used with AsPack.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Pack")]
    public string? PackId { get; set; }

    /// <summary>Version of the pack that AsPack returns.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Pack")]
    public string? Version { get; set; }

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
        foreach (SigmaDiagnostic diagnostic in result.Diagnostics) {
            if (diagnostic.Severity == SigmaDiagnosticSeverity.Warning) {
                WriteWarning($"{diagnostic.Code}: {diagnostic.Message}");
            } else if (diagnostic.Severity == SigmaDiagnosticSeverity.Information) {
                WriteVerbose($"{diagnostic.Code}: {diagnostic.Message}");
            }
        }
        if (RequireAll && result.SkippedRules.Count > 0) {
            throw new PSArgumentException(
                $"Sigma import failed. {result.Summary} {string.Join(" ", result.SkippedRules)}",
                nameof(Path));
        }
        if (result.SkippedRules.Count > 0) {
            foreach (SigmaSkippedRule rule in result.SkippedRules) {
                WriteWarning(rule.ToString());
            }
            WriteWarning(result.Summary);
        }
        IReadOnlyList<IEventDetectionRule> rules;
        try {
            rules = result.GetRules(requireAll: false);
        } catch (InvalidDataException exception) {
            throw new PSArgumentException("Sigma import failed. " + exception.Message, nameof(Path));
        }
        if (!AsPack) {
            foreach (IEventDetectionRule rule in rules) {
                WriteObject(rule, enumerateCollection: false);
            }
            return;
        }
        EventDetectionPack pack = EventDetectionPack.Create(
            PackId!,
            Version!,
            rules.Select(static rule => rule.Definition));
        WriteObject(pack, enumerateCollection: false);
    }

}

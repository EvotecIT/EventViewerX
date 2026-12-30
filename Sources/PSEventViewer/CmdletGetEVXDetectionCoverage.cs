namespace PSEventViewer;

/// <summary>Shows what the built-in detections need in order to find something.</summary>
/// <para>Returns the logs, event IDs, event types, audit policies, computer roles and settings that each pack depends on. An empty detection result means little when these are missing.</para>
/// <example>
///   <summary>Inspect authentication evidence prerequisites</summary>
///   <code>Get-EVXDetectionCoverage -PackId '*authentication*'</code>
///   <para>Check this before you take an empty detection result for a clean environment.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsCommon.Get, "EVXDetectionCoverage")]
[OutputType(typeof(EventDetectionPackCoverage))]
public sealed class CmdletGetEVXDetectionCoverage : PSCmdlet {
    /// <summary>Optional stable pack identifier wildcard.</summary>
    [Parameter(Position = 0)]
    public string[] PackId { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        WildcardPattern[] patterns = PackId
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(static value => new WildcardPattern(value.Trim(), WildcardOptions.IgnoreCase))
            .ToArray();
        foreach (EventDetectionPack pack in EventDetectionCatalog.GetBuiltInPacks()) {
            if (patterns.Length == 0 || patterns.Any(pattern => pattern.IsMatch(pack.PackId))) {
                WriteObject(pack.GetCoverage(), enumerateCollection: false);
            }
        }
    }
}

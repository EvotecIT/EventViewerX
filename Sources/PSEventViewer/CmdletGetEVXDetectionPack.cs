namespace PSEventViewer;

/// <summary>Lists the built-in detection packs and their rules.</summary>
/// <para>Each pack shows its version, content hash, license, the origin of its rules and their MITRE ATT&amp;CK techniques.</para>
/// <example>
///   <summary>List every built-in detection pack</summary>
///   <code>Get-EVXDetectionPack</code>
///   <para>Returns the native EventViewerX detection packs without loading Storage or Reporting.</para>
/// </example>
/// <example>
///   <summary>Select authentication packs</summary>
///   <code>Get-EVXDetectionPack -PackId '*authentication*'</code>
///   <para>Uses PowerShell wildcard matching against stable pack identifiers.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionCoverage.md">Get-EVXDetectionCoverage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsCommon.Get, "EVXDetectionPack")]
[OutputType(typeof(EventDetectionPack))]
public sealed class CmdletGetEVXDetectionPack : PSCmdlet {
    /// <summary>Optional stable pack identifier wildcard.</summary>
    [Parameter(Position = 0)]
    public string[] PackId { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        WildcardPattern[] patterns = PackId
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .Select(static value => new WildcardPattern(value.Trim(), WildcardOptions.IgnoreCase))
            .ToArray();
        foreach (string name in PackId.Where(static value => !string.IsNullOrWhiteSpace(value) && !WildcardPattern.ContainsWildcardCharacters(value))) {
            if (!EventDetectionCatalog.GetBuiltInPacks().Any(pack => string.Equals(pack.PackId, name.Trim(), StringComparison.OrdinalIgnoreCase))) {
                WriteError(new ErrorRecord(new ItemNotFoundException($"There is no detection pack '{name.Trim()}'. Get-EVXDetectionPack without a name lists them."), "EVXObjectNotFound", ErrorCategory.ObjectNotFound, name));
            }
        }
        foreach (EventDetectionPack pack in EventDetectionCatalog.GetBuiltInPacks()) {
            if (patterns.Length == 0 || patterns.Any(pattern => pattern.IsMatch(pack.PackId))) {
                WriteObject(pack, enumerateCollection: false);
            }
        }
    }
}

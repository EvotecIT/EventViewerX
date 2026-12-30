namespace PSEventViewer;

/// <summary>Returns the JSON schemas of findings, coverage and other analysis results.</summary>
/// <para>Use them to validate exported JSON in other tools. Schemas follow JSON Schema draft 2020-12 and carry a version.</para>
/// <example>
///   <summary>Export the finding schema</summary>
///   <code>Get-EVXAnalysisContract -Kind Finding | Select-Object -ExpandProperty JsonSchema</code>
///   <para>Use the schema to validate downstream JSON integrations.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXAnalysisContract.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXDetection.md">Invoke-EVXDetection</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXDetectionPack.md">Get-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXDetectionPack.md">Test-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Compare-EVXDetectionPack.md">Compare-EVXDetectionPack</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md">Sigma compatibility</seealso>
[Cmdlet(VerbsCommon.Get, "EVXAnalysisContract")]
[OutputType(typeof(EventAnalysisContractDescriptor))]
public sealed class CmdletGetEVXAnalysisContract : PSCmdlet {
    /// <summary>Which schemas to return. Without it, all of them.</summary>
    [Parameter(Position = 0)]
    public EventAnalysisContractKind[] Kind { get; set; } = Array.Empty<EventAnalysisContractKind>();

    /// <inheritdoc />
    protected override void ProcessRecord() {
        IReadOnlyList<EventAnalysisContractDescriptor> contracts = Kind.Length == 0
            ? EventAnalysisContractCatalog.GetContracts()
            : Kind.Distinct().Select(EventAnalysisContractCatalog.Get).ToArray();
        foreach (EventAnalysisContractDescriptor contract in contracts) {
            WriteObject(contract, enumerateCollection: false);
        }
    }
}

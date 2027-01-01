namespace PSEventViewer;

/// <summary>Declines a provider from the pipeline, whose text PowerShell would otherwise use as a log name instead of its ProviderName.</summary>
internal sealed class LogNameInputAttribute : ArgumentTransformationAttribute {
    public override object Transform(EngineIntrinsics engineIntrinsics, object inputData) {
        PSMemberInfoCollection<PSPropertyInfo>? properties = (inputData as PSObject)?.Properties;
        if (properties?["ProviderName"] != null && properties["LogName"] == null) {
            // PowerShell tries the other parameters after this exception.
            throw new ArgumentTransformationMetadataException("This object names a provider, not a log.", new PSInvalidCastException());
        }
        return inputData;
    }
}

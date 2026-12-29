using System.Xml;

namespace PSEventViewer;

/// <summary>Accepts an [xml] value where a command needs the text.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class XmlTextAttribute : ArgumentTransformationAttribute {
    /// <inheritdoc />
    public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) =>
        PowerShellEventInput.Unwrap(inputData) is XmlDocument document ? document.OuterXml : inputData;
}

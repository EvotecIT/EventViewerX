using System.Globalization;

namespace PSEventViewer;

/// <summary>Reads a plain number as days. PowerShell itself would read it as ticks, so 30 would mean 3 microseconds.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class DaysAttribute : ArgumentTransformationAttribute {
    /// <inheritdoc />
    public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
        object? value = inputData is PSObject wrapper ? wrapper.BaseObject : inputData;
        return value is byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal
            ? TimeSpan.FromDays(Convert.ToDouble(value, CultureInfo.InvariantCulture))
            : inputData;
    }
}

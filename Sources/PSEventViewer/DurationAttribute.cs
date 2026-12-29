namespace PSEventViewer;

/// <summary>
/// Reads 30s, 15m and 01:30:00. PowerShell reads the number 30 as 3 microseconds and the text "30" as 30 days, so a value without a unit is refused.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class DurationAttribute : ArgumentTransformationAttribute {
    /// <inheritdoc />
    public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
        object? value = inputData is PSObject wrapper ? wrapper.BaseObject : inputData;
        if (value is null or TimeSpan) { return value; }
        // Without quotes PowerShell itself reads 30d as a decimal and, from version 6, 30s as a short number.
        if (value is decimal days) { return TimeSpan.FromDays((double)days); }
        if (value is short seconds) { return TimeSpan.FromSeconds(seconds); }
        return value is string text && DurationText.TryParse(text, out TimeSpan duration)
            ? duration
            : throw new ArgumentTransformationMetadataException($"Use {DurationText.Forms}, not '{value}'.");
    }
}

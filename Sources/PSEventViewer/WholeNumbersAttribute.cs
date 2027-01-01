namespace PSEventViewer;

/// <summary>
/// Takes whole numbers only. PowerShell itself rounds 7040.4 to 7040 and reads the text '70,40' as 7040, which would select other
/// events than written.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class WholeNumbersAttribute : ArgumentTransformationAttribute {
    /// <summary>The parameter also takes names, such as those of event levels.</summary>
    public bool AcceptsNames { get; set; }

    /// <inheritdoc />
    public override object? Transform(EngineIntrinsics engineIntrinsics, object? inputData) {
        object? value = PowerShellEventInput.Unwrap(inputData);
        if (PowerShellEventInput.IsNull(value)) {
            return null;
        }
        if (value is string || value is not IEnumerable items) {
            return Read(value!);
        }
        return items.Cast<object?>().Select(item => Read(PowerShellEventInput.Unwrap(item))).ToArray();
    }

    private object Read(object? value) {
        if (AcceptsNames && (value is Enum || value is string name && name.IndexOf(',') < 0 && name.Any(char.IsLetter) && !WholeNumber.IsHexadecimal(name))) {
            return value;
        }
        return WholeNumber.TryRead(value, out long number) ? number
            : throw new ArgumentTransformationMetadataException(WholeNumber.Describe(value));
    }
}

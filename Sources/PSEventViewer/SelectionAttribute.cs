namespace PSEventViewer;

/// <summary>
/// Refuses a parameter that is given without a value, such as <c>-EventId @()</c>, or <c>-MachineName $null</c> after a search that
/// found nothing. Without this, the command would read everything, or this computer, instead of nothing.
/// </summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class SelectionAttribute : ValidateArgumentsAttribute {
    /// <summary>What the command does when the parameter is left out.</summary>
    public string LeaveOutTo { get; set; } = "include everything";

    /// <summary>The parameter names what to leave out, and an empty list leaves out nothing.</summary>
    public bool AllowEmpty { get; set; }

    /// <summary>Empty text is a value to look for.</summary>
    public bool AllowEmptyText { get; set; }

    /// <inheritdoc />
    protected override void Validate(object? arguments, EngineIntrinsics engineIntrinsics) {
        object? value = PowerShellEventInput.Unwrap(arguments);
        if (IsMissing(value)) {
            throw Missing("It has no value");
        }
        if (value is string || value is not IEnumerable items) {
            return;
        }
        bool empty = true;
        foreach (object? item in items) {
            empty = false;
            if (IsMissing(PowerShellEventInput.Unwrap(item))) {
                throw Missing("One of its values is empty");
            }
        }
        if (empty && !AllowEmpty) {
            throw Missing("It is empty");
        }
    }

    private bool IsMissing(object? value) => PowerShellEventInput.IsNull(value) ||
        !AllowEmptyText && value is string text && string.IsNullOrWhiteSpace(text);

    private ValidationMetadataException Missing(string problem) => new($"{problem}. To {LeaveOutTo}, leave the parameter out.");
}

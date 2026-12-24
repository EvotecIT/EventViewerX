namespace EventViewerX.Sigma;

/// <summary>Describes how a Sigma field value is written in the mapped Windows event field.</summary>
public enum SigmaFieldValueFormat {
    /// <summary>Both sides use the same text.</summary>
    Text,
    /// <summary>
    /// Sigma uses a decimal process ID and the event stores hexadecimal text, such as 0x2bc.
    /// Use <see cref="Text"/> for the numeric ProcessId that every event has.
    /// </summary>
    ProcessId,
    /// <summary>Sigma uses an integrity level name and the event stores its mandatory label SID.</summary>
    IntegrityLevel
}

/// <summary>Maps one Sigma field to the Windows event field that holds the same information.</summary>
public sealed class SigmaFieldMapping {
    /// <summary>Creates a validated field mapping.</summary>
    /// <param name="sigmaField">Field name used by Sigma rules.</param>
    /// <param name="eventField">Field name in the Windows event.</param>
    /// <param name="valueFormat">How the event writes the value.</param>
    /// <param name="requirement">Windows version or policy without which the event does not hold the value.</param>
    public SigmaFieldMapping(
        string sigmaField,
        string eventField,
        SigmaFieldValueFormat valueFormat = SigmaFieldValueFormat.Text,
        string? requirement = null) {

        if (string.IsNullOrWhiteSpace(sigmaField)) {
            throw new ArgumentException("Sigma field cannot be empty.", nameof(sigmaField));
        }
        if (string.IsNullOrWhiteSpace(eventField)) {
            throw new ArgumentException("Event field cannot be empty.", nameof(eventField));
        }
        if (!Enum.IsDefined(typeof(SigmaFieldValueFormat), valueFormat)) {
            throw new ArgumentOutOfRangeException(nameof(valueFormat));
        }
        if (valueFormat == SigmaFieldValueFormat.ProcessId &&
            string.Equals(eventField.Trim(), "ProcessId", StringComparison.OrdinalIgnoreCase)) {
            throw new ArgumentException(
                "The event field 'ProcessId' is a number, not hexadecimal text. Use the Text value format.",
                nameof(valueFormat));
        }
        SigmaField = sigmaField.Trim();
        EventField = eventField.Trim();
        ValueFormat = valueFormat;
        Requirement = requirement?.Trim() ?? string.Empty;
    }

    /// <summary>Gets the field name used by Sigma rules.</summary>
    public string SigmaField { get; }

    /// <summary>Gets the field name in the Windows event.</summary>
    public string EventField { get; }

    /// <summary>Gets how the event writes the value.</summary>
    public SigmaFieldValueFormat ValueFormat { get; }

    /// <summary>Gets the Windows version or policy needed for the value, or an empty string when every event holds it.</summary>
    public string Requirement { get; }
}

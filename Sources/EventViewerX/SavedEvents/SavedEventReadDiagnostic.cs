namespace EventViewerX;

/// <summary>Structured corruption, recovery, or fidelity diagnostic from a saved-event reader.</summary>
public sealed class SavedEventReadDiagnostic {
    /// <summary>Stable diagnostic code.</summary>
    public string Code { get; set; } = string.Empty;
    /// <summary>Diagnostic severity.</summary>
    public SavedEventReadDiagnosticSeverity Severity { get; set; }
    /// <summary>Actionable description.</summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>Full path of the file that was read, when it is known.</summary>
    public string? Path { get; set; }
    /// <summary>Optional byte offset in the saved container.</summary>
    public long? FileOffset { get; set; }
    /// <summary>Whether parsing continued after this condition.</summary>
    public bool Recovered { get; set; }
    /// <summary>
    /// Whether the diagnostic proves that one or more source records or regions were not represented
    /// in the returned sequence, so downstream reports and detections must disclose incomplete coverage.
    /// </summary>
    public bool AffectsCompleteness { get; set; }
}

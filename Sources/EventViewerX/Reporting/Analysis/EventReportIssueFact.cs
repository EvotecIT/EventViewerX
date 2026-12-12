namespace EventViewerX.Reporting;

/// <summary>One piece of evidence behind an issue, such as the faulting module or the failure reason.</summary>
public sealed class EventReportIssueFact {
    internal EventReportIssueFact(string label, string value) {
        Label = label;
        Value = value;
    }

    /// <summary>What was measured or recorded.</summary>
    public string Label { get; }
    /// <summary>The recorded value, with counts when the events disagree.</summary>
    public string Value { get; }
}
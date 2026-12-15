namespace EventViewerX.Reporting;

/// <summary>Says whether a group of events is something to fix or something that was changed.</summary>
public enum EventReportIssueKind {
    /// <summary>Something failed or needs attention.</summary>
    Problem,
    /// <summary>Someone or something changed the system; it may be expected and is worth confirming.</summary>
    Change
}
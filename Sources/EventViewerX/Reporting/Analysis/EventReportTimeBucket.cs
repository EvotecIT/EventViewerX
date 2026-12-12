namespace EventViewerX.Reporting;

/// <summary>Event counts for one step of the report's period. Steps without events are present with zero counts.</summary>
public sealed class EventReportTimeBucket {
    internal EventReportTimeBucket(DateTime startUtc) => StartUtc = startUtc;

    /// <summary>UTC start of the step.</summary>
    public DateTime StartUtc { get; }
    /// <summary>Events that belong to problems needing attention.</summary>
    public int Problems { get; internal set; }
    /// <summary>Events that belong to changes.</summary>
    public int Changes { get; internal set; }
    /// <summary>Every other event.</summary>
    public int Other { get; internal set; }
}
namespace EventViewerX.Reporting;

/// <summary>One time a computer went down, came back, or both.</summary>
public sealed class EventReportRestart {
    internal EventReportRestart(string computer, DateTime? downUtc, DateTime? upUtc, bool planned, string? actor, string? reason, IReadOnlyList<EventReportRow> rows) {
        Computer = computer;
        DownUtc = downUtc;
        UpUtc = upUtc;
        Planned = planned;
        Actor = actor;
        Reason = reason;
        Rows = rows;
    }

    /// <summary>The computer.</summary>
    public string Computer { get; }
    /// <summary>UTC time it went down, when recorded. After a crash this is the last time Windows noted it was running.</summary>
    public DateTime? DownUtc { get; }
    /// <summary>UTC time Windows started again, when recorded. Without a start event, the time Windows noted the crash, which it does right after starting.</summary>
    public DateTime? UpUtc { get; }
    /// <summary>How long it was down, when both ends were recorded.</summary>
    public TimeSpan? Downtime => DownUtc.HasValue && UpUtc.HasValue && UpUtc >= DownUtc ? UpUtc - DownUtc : null;
    /// <summary>Whether Windows shut down cleanly.</summary>
    public bool Planned { get; }
    /// <summary>Who asked for the restart, when recorded.</summary>
    public string? Actor { get; }
    /// <summary>The recorded reason.</summary>
    public string? Reason { get; }
    /// <summary>The events.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
}

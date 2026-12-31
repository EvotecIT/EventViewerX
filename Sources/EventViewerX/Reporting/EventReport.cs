namespace EventViewerX.Reporting;

/// <summary>Immutable, reusable result of one event query.</summary>
public sealed class EventReport {
    internal EventReport(string title, DateTime generatedAt, TimeSpan queryDuration,
        IReadOnlyList<EventReportRow> rows, IReadOnlyList<EventReportSection> sections,
        IReadOnlyList<EventReportCoverage> coverage, long scanned, bool scanLimitReached,
        string? completenessDiagnostic = null) {
        Title = title;
        GeneratedAt = generatedAt;
        QueryDuration = queryDuration;
        Rows = rows;
        Sections = sections;
        Coverage = coverage;
        EventsScanned = scanned;
        ScanLimitReached = scanLimitReached;
        CompletenessDiagnostic = completenessDiagnostic;
    }

    /// <summary>Report title.</summary>
    public string Title { get; }
    /// <summary>UTC generation timestamp.</summary>
    public DateTime GeneratedAt { get; }
    /// <summary>Time spent reading and projecting source events.</summary>
    public TimeSpan QueryDuration { get; }
    /// <summary>Normalized event rows.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
    /// <summary>Homogeneous generic or typed tables ready for presentation.</summary>
    public IReadOnlyList<EventReportSection> Sections { get; }
    /// <summary>Source coverage and failures.</summary>
    public IReadOnlyList<EventReportCoverage> Coverage { get; }
    /// <summary>Raw typed candidates evaluated.</summary>
    public long EventsScanned { get; }
    /// <summary>Whether the typed candidate cap was reached.</summary>
    public bool ScanLimitReached { get; }
    /// <summary>Specific reason the report is not exhaustive, when one is available.</summary>
    public string? CompletenessDiagnostic { get; }

    /// <summary>UTC start of the requested period, when the query had one.</summary>
    public DateTime? PeriodStartUtc { get; internal set; }
    /// <summary>UTC end of the requested period, when the query had one.</summary>
    public DateTime? PeriodEndUtc { get; internal set; }

    /// <summary>Creates a report with a new title while retaining the existing rows, sections and query evidence.</summary>
    /// <remarks>The new report shares the existing row, section and coverage collections.</remarks>
    public EventReport WithTitle(string title) {
        if (string.IsNullOrWhiteSpace(title)) { throw new ArgumentException("A report title is required.", nameof(title)); }
        return Copy(title.Trim(), CompletenessDiagnostic);
    }

    internal EventReport WithDiagnostic(string diagnostic) => Copy(Title, diagnostic);

    private EventReport Copy(string title, string? diagnostic) => new(title, GeneratedAt, QueryDuration, Rows, Sections,
        Coverage, EventsScanned, ScanLimitReached, diagnostic) {
        PeriodStartUtc = PeriodStartUtc,
        PeriodEndUtc = PeriodEndUtc
    };
}

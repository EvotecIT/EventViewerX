namespace EventViewerX.Reporting;

/// <summary>Repeated events that don't point to a problem, kept so the report accounts for everything it read.</summary>
public sealed class EventReportActivity {
    internal EventReportActivity(string title, string provider, int eventId, IReadOnlyList<EventReportRow> rows) {
        Title = title;
        Provider = provider;
        EventId = eventId;
        Rows = rows;
        ComputerCount = EventIssueContext.CountComputers(rows).Count;
        FirstSeenUtc = rows.Min(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        LastSeenUtc = rows.Max(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
    }

    /// <summary>What the events record.</summary>
    public string Title { get; }
    /// <summary>Event provider.</summary>
    public string Provider { get; }
    /// <summary>Event identifier.</summary>
    public int EventId { get; }
    /// <summary>Number of events.</summary>
    public int Count => Rows.Count;
    /// <summary>Number of computers that recorded them.</summary>
    public int ComputerCount { get; }
    /// <summary>UTC time of the first event.</summary>
    public DateTime FirstSeenUtc { get; }
    /// <summary>UTC time of the latest event.</summary>
    public DateTime LastSeenUtc { get; }
    /// <summary>The events.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
}
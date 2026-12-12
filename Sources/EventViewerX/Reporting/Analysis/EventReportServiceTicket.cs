namespace EventViewerX.Reporting;

/// <summary>Kerberos requests by one account for one service, from one place and with one result.</summary>
public sealed class EventReportServiceTicket {
    internal EventReportServiceTicket(string account, string service, string origin, bool? succeeded, string result, string? weakness, IReadOnlyList<EventReportRow> rows) {
        Account = account;
        Service = service;
        Origin = origin;
        Succeeded = succeeded == true;
        Refused = succeeded == false;
        Result = result;
        Weakness = weakness;
        Rows = rows;
        FirstSeenUtc = rows.Min(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        LastSeenUtc = rows.Max(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        Computers = EventIssueContext.CountComputers(rows);
    }

    /// <summary>The account that asked.</summary>
    public string Account { get; }
    /// <summary>The account the service runs as.</summary>
    public string Service { get; }
    /// <summary>Whether the service runs as a computer, whose long random password can't be guessed.</summary>
    public bool IsComputerService => Service.EndsWith("$", StringComparison.Ordinal);
    /// <summary>The address the request came from.</summary>
    public string Origin { get; }
    /// <summary>Whether a ticket was issued.</summary>
    public bool Succeeded { get; }
    /// <summary>Whether the request was refused. When this and <see cref="Succeeded"/> are both false, the events don't say how it ended.</summary>
    public bool Refused { get; }
    /// <summary>Why it was refused, or that it was issued.</summary>
    public string Result { get; }
    /// <summary>The outdated encryption the ticket uses, such as RC4; null when there was none.</summary>
    public string? Weakness { get; }
    /// <summary>Number of requests.</summary>
    public int Count => Rows.Count;
    /// <summary>UTC time of the first request.</summary>
    public DateTime FirstSeenUtc { get; }
    /// <summary>UTC time of the latest request.</summary>
    public DateTime LastSeenUtc { get; }
    /// <summary>The domain controllers that recorded them.</summary>
    public IReadOnlyList<EventReportComputerCount> Computers { get; }
    /// <summary>The events.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
}

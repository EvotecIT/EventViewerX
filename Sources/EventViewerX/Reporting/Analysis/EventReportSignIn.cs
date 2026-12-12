namespace EventViewerX.Reporting;

/// <summary>Sign-ins by one account, from one place, in one way and with one result.</summary>
public sealed class EventReportSignIn {
    internal EventReportSignIn(string account, string origin, string method, bool? succeeded, string result, string? weakness, IReadOnlyList<EventReportRow> rows) {
        Account = account;
        Origin = origin;
        Method = method;
        Succeeded = succeeded == true;
        Refused = succeeded == false;
        Result = result;
        Weakness = weakness;
        Rows = rows;
        FirstSeenUtc = rows.Min(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        LastSeenUtc = rows.Max(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        Computers = EventIssueContext.CountComputers(rows);
    }

    /// <summary>The account.</summary>
    public string Account { get; }
    /// <summary>Whether it is a computer account.</summary>
    public bool IsComputer => Account.EndsWith("$", StringComparison.Ordinal);
    /// <summary>The address or computer the sign-in came from.</summary>
    public string Origin { get; }
    /// <summary>How the account signed in, such as Remote Desktop, Kerberos or Wi-Fi and VPN.</summary>
    public string Method { get; }
    /// <summary>Whether the sign-in was accepted.</summary>
    public bool Succeeded { get; }
    /// <summary>Whether the sign-in was refused. When this and <see cref="Succeeded"/> are both false, the events don't say how it ended.</summary>
    public bool Refused { get; }
    /// <summary>Why it was refused, or that it was accepted.</summary>
    public string Result { get; }
    /// <summary>The outdated protection it relied on; null when there was none.</summary>
    public string? Weakness { get; }
    /// <summary>Number of sign-ins.</summary>
    public int Count => Rows.Count;
    /// <summary>UTC time of the first one.</summary>
    public DateTime FirstSeenUtc { get; }
    /// <summary>UTC time of the latest one.</summary>
    public DateTime LastSeenUtc { get; }
    /// <summary>The computers that recorded them.</summary>
    public IReadOnlyList<EventReportComputerCount> Computers { get; }
    /// <summary>The events.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
}

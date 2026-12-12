namespace EventViewerX.Reporting;

/// <summary>One account that listed the members of one group, or the groups of one user.</summary>
public sealed class EventReportGroupLookup {
    internal EventReportGroupLookup(string actor, string target, bool isGroup, bool isPrivileged, IReadOnlyList<EventReportRow> rows) {
        Actor = actor;
        Target = target;
        IsGroup = isGroup;
        IsPrivileged = isPrivileged;
        Rows = rows;
        FirstSeenUtc = rows.Min(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        LastSeenUtc = rows.Max(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        Computers = EventIssueContext.CountComputers(rows);
    }

    /// <summary>Who looked.</summary>
    public string Actor { get; }
    /// <summary>The group whose members were listed, or the user whose groups were listed.</summary>
    public string Target { get; }
    /// <summary>Whether the target is a group.</summary>
    public bool IsGroup { get; }
    /// <summary>Whether members of the group have administrative rights.</summary>
    public bool IsPrivileged { get; }
    /// <summary>Number of lookups.</summary>
    public int Count => Rows.Count;
    /// <summary>UTC time of the first lookup.</summary>
    public DateTime FirstSeenUtc { get; }
    /// <summary>UTC time of the latest lookup.</summary>
    public DateTime LastSeenUtc { get; }
    /// <summary>The computers that recorded them.</summary>
    public IReadOnlyList<EventReportComputerCount> Computers { get; }
    /// <summary>The events.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
}

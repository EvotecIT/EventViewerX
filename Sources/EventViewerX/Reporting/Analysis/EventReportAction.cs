namespace EventViewerX.Reporting;

/// <summary>One thing somebody did, however many events Windows recorded for it.</summary>
public sealed class EventReportAction {
    internal EventReportAction(EventReportArea area, EventReportActionKind kind, string target, EventReportRow row) {
        Area = area;
        Kind = kind;
        Target = target;
        Evidence.Add(row);
        TimeUtc = EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated);
        Computer = row.SourceComputer.Trim();
    }

    /// <summary>The part of the environment it belongs to.</summary>
    public EventReportArea Area { get; }
    /// <summary>What was done.</summary>
    public EventReportActionKind Kind { get; internal set; }
    /// <summary>UTC time of the first event that recorded it.</summary>
    public DateTime TimeUtc { get; internal set; }
    /// <summary>What it was done to, by the name an administrator knows.</summary>
    public string Target { get; internal set; }
    /// <summary>The distinguished name of the target, when recorded.</summary>
    public string? TargetPath { get; internal set; }
    /// <summary>The account added to or removed from a group.</summary>
    public string? Member { get; internal set; }
    /// <summary>Who did it, when recorded.</summary>
    public string? Actor { get; internal set; }
    /// <summary>The setting that changed.</summary>
    public string? Setting { get; internal set; }
    /// <summary>The value before, when recorded.</summary>
    public string? Before { get; internal set; }
    /// <summary>The value after, when recorded.</summary>
    public string? After { get; internal set; }
    /// <summary>Why it deserves a second look; null for an everyday change.</summary>
    public string? Concern { get; internal set; }
    /// <summary>The computer that recorded it, for directory changes a domain controller.</summary>
    public string Computer { get; }
    /// <summary>One sentence that says what happened.</summary>
    public string Summary => EventActionWording.Sentence(this);
    /// <summary>The events that recorded it.</summary>
    public IReadOnlyList<EventReportRow> Rows => Evidence;

    internal List<EventReportRow> Evidence { get; } = new();
    // What tells apart objects that share a display name; each is known only when the event recorded it.
    // The directory writes "Jamie Stone" where the account database writes "jamie.stone", but the database is always exact.
    internal string? AccountName { get; set; }
    internal string? MemberAccountName { get; set; }
    internal string? TargetSid { get; set; }
    internal string? TargetDomain { get; set; }
    internal string? MemberPath { get; set; }
    internal string? MemberSid { get; set; }
    internal string? Attribute { get; set; }
    internal bool IsRemoval { get; set; }
    internal string? Correlation { get; set; }
}

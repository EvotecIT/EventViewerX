namespace EventViewerX.Reporting;

/// <summary>Repeated events that describe one problem or change, with what it means and what to do next.</summary>
public sealed class EventReportIssue {
    internal EventReportIssue(string id, string ruleId, string area, EventReportIssueKind kind, bool isRecognized,
        EventIssueText text, EventIssueContext context) {

        Id = id;
        RuleId = ruleId;
        Area = area;
        Kind = kind;
        IsRecognized = isRecognized;
        Severity = text.Severity;
        Confidence = text.Confidence;
        Title = text.Title;
        Impact = text.Impact;
        LikelyCause = text.LikelyCause;
        NextSteps = text.NextSteps.ToArray();
        Evidence = text.Evidence.ToArray();
        Count = context.Count;
        Computers = context.Computers;
        FirstSeenUtc = context.FirstSeenUtc;
        LastSeenUtc = context.LastSeenUtc;
        Rows = context.Rows.Concat(context.RelatedRows).ToArray();
        RelatedCount = context.RelatedRows.Count;
    }

    /// <summary>Stable identifier within one report, suitable for links.</summary>
    public string Id { get; }
    /// <summary>Identifier of the rule that grouped the events.</summary>
    public string RuleId { get; }
    /// <summary>Area an administrator would look in, such as Applications or Storage.</summary>
    public string Area { get; }
    /// <summary>Whether this is a problem or a change.</summary>
    public EventReportIssueKind Kind { get; }
    /// <summary>Whether EventViewerX knows this event. An unrecognized one carries only what the event itself says.</summary>
    public bool IsRecognized { get; }
    /// <summary>How soon it deserves attention.</summary>
    public EventDetectionSeverity Severity { get; }
    internal int Confidence { get; }
    /// <summary>What happened, as a sentence that names the affected application, service, account or device.</summary>
    public string Title { get; }
    /// <summary>What it means for users or the system; empty when it isn't known.</summary>
    public string Impact { get; }
    /// <summary>The most likely cause the events support; empty when they don't support one.</summary>
    public string LikelyCause { get; }
    /// <summary>What to do next, in order.</summary>
    public IReadOnlyList<string> NextSteps { get; }
    /// <summary>Recorded values that support the conclusion.</summary>
    public IReadOnlyList<EventReportIssueFact> Evidence { get; }
    /// <summary>How many times it happened. Follow-up events about the same occurrence aren't counted again.</summary>
    public int Count { get; }
    /// <summary>Follow-up events kept as evidence but left out of <see cref="Count"/>.</summary>
    public int RelatedCount { get; }
    /// <summary>Affected computers, most affected first.</summary>
    public IReadOnlyList<EventReportComputerCount> Computers { get; }
    /// <summary>UTC time of the first occurrence.</summary>
    public DateTime FirstSeenUtc { get; }
    /// <summary>UTC time of the latest occurrence.</summary>
    public DateTime LastSeenUtc { get; }
    /// <summary>The events behind the issue, newest first, follow-up events last.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
    /// <summary>Whether it is a problem of at least medium severity.</summary>
    public bool NeedsAttention => Kind == EventReportIssueKind.Problem && Severity >= EventDetectionSeverity.Medium;
}
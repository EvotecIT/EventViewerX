namespace EventViewerX.Reporting;

/// <summary>The time one account was a member of a group, as far as the report can tell.</summary>
public sealed class EventReportAccessPeriod {
    internal EventReportAccessPeriod(string group, string member, EventReportAction? added, EventReportAction? removed) {
        Group = group;
        Member = member;
        Added = added;
        Removed = removed;
    }

    /// <summary>The group.</summary>
    public string Group { get; }
    /// <summary>The member.</summary>
    public string Member { get; }
    /// <summary>When and by whom the member was added; null when it happened before the report's period.</summary>
    public EventReportAction? Added { get; }
    /// <summary>When and by whom the member was removed; null when they still were a member at the end.</summary>
    public EventReportAction? Removed { get; }
    /// <summary>How long the member had the group's access, when both ends are known.</summary>
    public TimeSpan? Duration => Added != null && Removed != null ? Removed.TimeUtc - Added.TimeUtc : null;
    /// <summary>Why the membership deserves a second look; null for an everyday group.</summary>
    public string? Concern => Added?.Concern ?? Removed?.Concern;
}

namespace EventViewerX.Reporting;

/// <summary>A well-known Windows event: how its records are grouped and how the group is explained.</summary>
internal sealed class EventIssueDefinition {
    internal EventIssueDefinition(string id, string area, EventReportIssueKind kind, string provider, int[] eventIds,
        Action<EventIssueContext, EventIssueText> describe) {

        Id = id;
        Area = area;
        Kind = kind;
        Sources = new List<(string Provider, int EventId, bool Related)>();
        foreach (int eventId in eventIds) {
            Sources.Add((provider, eventId, false));
        }
        Describe = describe;
    }

    internal string Id { get; }
    internal string Area { get; }
    internal EventReportIssueKind Kind { get; }
    internal List<(string Provider, int EventId, bool Related)> Sources { get; }
    internal Action<EventIssueContext, EventIssueText> Describe { get; }
    /// <summary>Fields that name what the event is about; the first one with a value splits the groups.</summary>
    internal string[] SubjectFields { get; private set; } = Array.Empty<string>();
    /// <summary>The raw field that names the subject when its position depends on the event.</summary>
    internal Func<EventReportRow, string>? EventSubjectField { get; private set; }
    /// <summary>Turns the raw subject into the name a reader knows.</summary>
    internal Func<string, string>? SubjectName { get; private set; }
    /// <summary>Whether the same subject on two computers is two separate issues, such as disk 1.</summary>
    internal bool PerComputer { get; private set; }
    /// <summary>Keeps only the records the rule is about.</summary>
    internal Func<EventReportRow, bool>? Filter { get; private set; }

    internal EventIssueDefinition Also(string provider, params int[] eventIds) {
        foreach (int eventId in eventIds) {
            Sources.Add((provider, eventId, false));
        }
        return this;
    }

    /// <summary>Follow-up events about the same occurrence: evidence, but not another occurrence.</summary>
    internal EventIssueDefinition Related(string provider, params int[] eventIds) {
        foreach (int eventId in eventIds) {
            Sources.Add((provider, eventId, true));
        }
        return this;
    }

    /// <summary>How close a follow-up event is to its occurrence. Null when it can come any time later or cover a whole day.</summary>
    internal TimeSpan? RelatedWithin { get; private set; }

    internal EventIssueDefinition Within(TimeSpan time) {
        RelatedWithin = time;
        return this;
    }

    internal EventIssueDefinition GroupBy(params string[] fields) {
        SubjectFields = fields;
        return this;
    }

    internal EventIssueDefinition GroupByEvent(Func<EventReportRow, string> field) {
        EventSubjectField = field;
        return this;
    }

    internal EventIssueDefinition NameBy(Func<string, string> name) {
        SubjectName = name;
        return this;
    }

    internal EventIssueDefinition OnEachComputer() {
        PerComputer = true;
        return this;
    }

    internal EventIssueDefinition When(Func<EventReportRow, bool> filter) {
        Filter = filter;
        return this;
    }
}
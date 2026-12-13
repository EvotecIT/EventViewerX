using System.Globalization;

namespace EventViewerX.Reporting;

/// <summary>Groups a report's events into problems and changes and explains them, without reading any log again.</summary>
public static class EventReportAnalyzer {
    private const int MaximumTimelineSteps = 60;

    private static readonly TimeSpan[] TimelineSteps = {
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(15), TimeSpan.FromHours(1),
        TimeSpan.FromHours(3), TimeSpan.FromHours(6), TimeSpan.FromDays(1), TimeSpan.FromDays(7)
    };

    /// <summary>Analyzes the events already in a report.</summary>
    public static EventReportAnalysis Analyze(EventReport report) {
        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        var known = new Dictionary<string, KnownGroup>(StringComparer.OrdinalIgnoreCase);
        var remaining = new List<EventReportRow>();
        EventReportRow[] events = report.Rows.Where(IsEvent).ToArray();
        var accounts = new EventAccountNames(events);
        foreach (EventReportRow row in events) {
            if (row.Type == "DetectionFinding") {
                string rule = EventIssueContext.Field(row, nameof(EventDetectionFinding.RuleId)) ?? row.Message;
                Add(known, "detection\0" + rule + "\0" + EventIssueContext.Field(row, nameof(EventDetectionFinding.Status)),
                    EventIssueCatalog.DetectionFinding, rule, row, related: false);
                continue;
            }
            if (!EventIssueCatalog.TryFind(row, out EventIssueDefinition? definition, out bool related)
                // An attempt that Windows refused changed nothing.
                || definition!.Kind == EventReportIssueKind.Change && row.AuditSucceeded == false) {
                remaining.Add(row);
                continue;
            }
            string? subject = (definition!.SubjectFields == EventIssueCatalog.AffectedAccount ? accounts.Subject(row) : null) ??
                EventIssueContext.Field(row, definition.SubjectFields) ??
                (definition.EventSubjectField == null ? null : EventIssueContext.Field(row, definition.EventSubjectField(row)));
            if (subject != null && definition.SubjectName != null) {
                subject = definition.SubjectName(subject);
            }
            Add(known, definition.Id + "\0" + subject + "\0" + (definition.PerComputer ? row.SourceComputer : string.Empty),
                definition, subject, row, related);
        }

        var issues = new List<EventReportIssue>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KnownGroup group in known.Values) {
            PromoteUncovered(group);
            var context = new EventIssueContext(group.Subject, group.Rows, group.Related);
            var text = new EventIssueText();
            group.Definition.Describe(context, text);
            issues.Add(new EventReportIssue(ClaimId(ids, group.Definition.Id + "-" + group.Subject), group.Definition.Id,
                group.Definition.Area, group.Definition.Kind, isRecognized: true, text, context));
        }

        var activity = new List<EventReportActivity>();
        foreach (IGrouping<string, EventReportRow> group in remaining.GroupBy(static row =>
                     row.Provider + "\0" + row.EventId.ToString(CultureInfo.InvariantCulture) + "\0" + Level(row) + "\0" + row.Type + "\0" + EventIssueCatalog.ActivityName(row),
                     StringComparer.OrdinalIgnoreCase)) {
            EventReportRow[] rows = group.ToArray();
            if (Level(rows[0]) is { } level and (1 or 2 or 3)) {
                var context = new EventIssueContext(null, rows, Array.Empty<EventReportRow>());
                var text = new EventIssueText();
                EventIssueCatalog.DescribeUnrecognized(context, text, level, SectionName(report, rows[0]));
                issues.Add(new EventReportIssue(ClaimId(ids, "event-" + rows[0].Provider + "-" + rows[0].EventId), "unrecognized",
                    "Other events", EventReportIssueKind.Problem, isRecognized: false, text, context));
            } else {
                activity.Add(new EventReportActivity(
                    EventIssueCatalog.ActivityName(rows[0]) ?? SectionName(report, rows[0]) ?? EventIssueCatalog.FriendlyProvider(rows[0].Provider) + " event " + rows[0].EventId.ToString(CultureInfo.InvariantCulture),
                    rows[0].Provider, rows[0].EventId, rows));
            }
        }

        EventReportIssue[] ordered = issues
            .OrderByDescending(static issue => issue.Severity)
            .ThenByDescending(static issue => issue.IsRecognized)
            .ThenByDescending(static issue => issue.Computers.Count)
            .ThenByDescending(static issue => issue.Count)
            .ThenBy(static issue => issue.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        DateTime? first = events.Length == 0 ? null : events.Min(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        DateTime? last = events.Length == 0 ? null : events.Max(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated));
        DateTime? start = Earlier(report.PeriodStartUtc, first);
        // A period such as "today" ends in the future; nothing can have happened there yet.
        DateTime? requestedEnd = report.PeriodStartUtc.HasValue || report.PeriodEndUtc.HasValue
            ? Earlier(report.PeriodEndUtc, EventAggregationEngine.NormalizeDateTimeUtc(report.GeneratedAt))
            : null;
        DateTime? end = Later(requestedEnd, last);
        (EventReportTimeBucket[] timeline, TimeSpan step) = BuildTimeline(events, ordered, start, end);
        return new EventReportAnalysis(ordered,
            activity.OrderByDescending(static item => item.Count).ThenBy(static item => item.Title, StringComparer.OrdinalIgnoreCase).ToArray(),
            timeline, step, start, end, EventIssueContext.CountComputers(events), accounts, events);
    }

    // Timeline entries repeat the observations behind findings, and metrics aren't events.
    private static bool IsEvent(EventReportRow row) => row.Type is not ("IncidentTimeline" or "DecisionMetric");

    private static void Add(Dictionary<string, KnownGroup> groups, string key, EventIssueDefinition definition, string? subject,
        EventReportRow row, bool related) {

        if (!groups.TryGetValue(key, out KnownGroup? group)) {
            groups[key] = group = new KnownGroup(definition, subject);
        }
        (related ? group.Related : group.Rows).Add(row);
    }

    // A follow-up event stands for the occurrence on computers where the event it follows was not collected.
    private static void PromoteUncovered(KnownGroup group) {
        var covered = new HashSet<string>(group.Rows.Select(static row => row.SourceComputer), StringComparer.OrdinalIgnoreCase);
        group.Rows.AddRange(group.Related.Where(row => !covered.Contains(row.SourceComputer)));
        group.Related.RemoveAll(row => !covered.Contains(row.SourceComputer));
    }

    private static byte? Level(EventReportRow row) => row.LevelValue ?? row.Level?.Trim().ToLowerInvariant() switch {
        "critical" => 1,
        "error" => 2,
        "warning" => 3,
        _ => null
    };

    private static string? SectionName(EventReport report, EventReportRow row) => report.Sections.FirstOrDefault(section =>
        section.Kind != EventReportSectionKind.Generic && string.Equals(section.Name, row.Type, StringComparison.OrdinalIgnoreCase))?.DisplayName;

    private static (EventReportTimeBucket[] Timeline, TimeSpan Step) BuildTimeline(
        IReadOnlyList<EventReportRow> events, IReadOnlyList<EventReportIssue> issues, DateTime? start, DateTime? end) {

        if (events.Count == 0 || !start.HasValue || !end.HasValue) {
            return (Array.Empty<EventReportTimeBucket>(), TimeSpan.Zero);
        }
        TimeSpan length = end.Value - start.Value;
        TimeSpan step = TimelineSteps.FirstOrDefault(candidate => length.Ticks / candidate.Ticks < MaximumTimelineSteps);
        if (step == TimeSpan.Zero) {
            // Years of history: whole weeks, as many as keep the timeline readable.
            long week = TimeSpan.FromDays(7).Ticks;
            step = TimeSpan.FromTicks(week * (length.Ticks / week / (MaximumTimelineSteps - 1) + 1));
        }
        long origin = start.Value.Ticks - start.Value.Ticks % step.Ticks;
        int count = (int)((end.Value.Ticks - origin) / step.Ticks) + 1;
        EventReportTimeBucket[] buckets = Enumerable.Range(0, count)
            .Select(index => new EventReportTimeBucket(new DateTime(origin + index * step.Ticks, DateTimeKind.Utc)))
            .ToArray();
        var problems = new HashSet<EventReportRow>(issues.Where(static issue => issue.NeedsAttention).SelectMany(static issue => issue.Rows));
        var changes = new HashSet<EventReportRow>(issues.Where(static issue => issue.Kind == EventReportIssueKind.Change).SelectMany(static issue => issue.Rows));
        foreach (EventReportRow row in events) {
            EventReportTimeBucket bucket = buckets[(int)((EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated).Ticks - origin) / step.Ticks)];
            if (problems.Contains(row)) {
                bucket.Problems++;
            } else if (changes.Contains(row)) {
                bucket.Changes++;
            } else {
                bucket.Other++;
            }
        }
        return (buckets, step);
    }

    private static DateTime? Earlier(DateTime? requested, DateTime? observed) =>
        requested.HasValue && observed.HasValue ? (requested < observed ? requested : observed) : requested ?? observed;

    private static DateTime? Later(DateTime? requested, DateTime? observed) =>
        requested.HasValue && observed.HasValue ? (requested > observed ? requested : observed) : requested ?? observed;

    private static string ClaimId(HashSet<string> used, string value) {
        var slug = new StringBuilder("issue-");
        foreach (char character in value.ToLowerInvariant()) {
            if (character < 128 && char.IsLetterOrDigit(character)) {
                slug.Append(character);
            } else if (slug[slug.Length - 1] != '-') {
                slug.Append('-');
            }
            if (slug.Length >= 80) {
                break;
            }
        }
        string basis = slug.ToString().TrimEnd('-');
        string id = basis;
        for (int index = 2; !used.Add(id); index++) {
            id = basis + "-" + index.ToString(CultureInfo.InvariantCulture);
        }
        return id;
    }

    private sealed class KnownGroup {
        internal KnownGroup(EventIssueDefinition definition, string? subject) {
            Definition = definition;
            Subject = subject;
        }

        internal EventIssueDefinition Definition { get; }
        internal string? Subject { get; }
        internal List<EventReportRow> Rows { get; } = new();
        internal List<EventReportRow> Related { get; } = new();
    }
}
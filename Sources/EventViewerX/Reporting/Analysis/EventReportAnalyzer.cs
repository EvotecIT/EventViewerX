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
        EventReportRow[] events = report.Rows.Select(static row => row.Event).Where(IsEvent).ToArray();
        // A finding borrows the number of the event behind it, but doesn't record that event.
        EventReportRow[] recorded = events.Where(static row => row.Type != "DetectionFinding").ToArray();
        var accounts = new EventAccountNames(recorded);
        EventPasswordSpray[] sprays = EventPasswordSpray.Find(recorded, accounts);
        // The timeline of a detection report also holds the events no rule matched, so it knows the whole period.
        DateTime[] times = report.Rows.Select(static row => row.Event).Where(static row => IsEvent(row) || row.Type == "IncidentTimeline")
            .Select(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated)).ToArray();
        DateTime? first = times.Length == 0 ? null : times.Min();
        DateTime? last = times.Length == 0 ? null : times.Max();
        DateTime? start = Earlier(report.PeriodStartUtc, first);
        // A period such as "today" ends in the future; nothing can have happened there yet.
        DateTime? requestedEnd = report.PeriodStartUtc.HasValue || report.PeriodEndUtc.HasValue
            ? Earlier(report.PeriodEndUtc, EventAggregationEngine.NormalizeDateTimeUtc(report.GeneratedAt))
            : null;
        DateTime? end = Later(requestedEnd, last);
        EventReportRestart[] restarts = EventActivityBuilder.BuildRestarts(recorded);
        EventReportOutage[] outages = EventOutageBuilder.Build(recorded, restarts, end);
        var interruptions = new HashSet<EventReportRow>(outages.Where(EventIssueCatalog.IsInterruption).SelectMany(static outage => outage.Rows));
        // The attempts on each account and their consequences are one problem, not one for every account.
        var explained = new HashSet<EventReportRow>(sprays.SelectMany(static spray => spray.Failures.Concat(spray.FollowUps)));
        foreach (EventReportRow row in events) {
            if (explained.Contains(row)) {
                continue;
            }
            if (row.Type == "DetectionFinding") {
                string rule = EventIssueContext.Field(row, nameof(EventDetectionFinding.RuleId)) ?? row.Message;
                Add(known, "detection\0" + rule + "\0" + EventIssueContext.Field(row, nameof(EventDetectionFinding.Status)),
                    EventIssueCatalog.DetectionFinding, rule, row, related: false);
                continue;
            }
            if (interruptions.Contains(row)) {
                Add(known, EventIssueCatalog.ReplicationInterruption.Id, EventIssueCatalog.ReplicationInterruption, null, row, related: false);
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
        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (KnownGroup group in known.Values) {
            PromoteUncovered(group);
            var context = new EventIssueContext(group.Subject, group.Rows, group.Related);
            var text = new EventIssueText();
            group.Definition.Describe(context, text);
            if (EventIssueCatalog.HasOutages(group.Definition)) {
                var rows = new HashSet<EventReportRow>(group.Rows);
                EventIssueCatalog.DescribeOutages(group.Definition, outages.Where(outage => outage.Rows.Any(rows.Contains)).ToArray(), text);
            } else if (group.Definition == EventIssueCatalog.ReplicationInterruption) {
                EventIssueCatalog.DescribeInterruptions(outages.Count(EventIssueCatalog.IsInterruption), context, text);
            }
            issues.Add(new EventReportIssue(ClaimId(ids, group.Definition.Id + "-" + group.Subject), group.Definition.Id,
                group.Definition.Area, group.Definition.Kind, isRecognized: true, text, context));
        }

        foreach (EventPasswordSpray spray in sprays) {
            var context = new EventIssueContext(spray.Source, spray.Failures, spray.FollowUps);
            var text = new EventIssueText();
            EventIssueCatalog.DescribePasswordSpray(spray, context, text);
            issues.Add(new EventReportIssue(ClaimId(ids, "password-spray-" + spray.Source), "password-spray", EventIssueCatalog.SignInArea,
                EventReportIssueKind.Problem, isRecognized: true, text, context));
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
            // A rule that is often wrong shouldn't come first only because it matches more often.
            .ThenByDescending(static issue => issue.Confidence)
            .ThenByDescending(static issue => issue.Computers.Count)
            .ThenByDescending(static issue => issue.Count)
            .ThenBy(static issue => issue.Title, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        EventReportAction[] actions = EventActivityBuilder.BuildActions(recorded);
        (EventReportTimeBucket[] timeline, TimeSpan step) = BuildTimeline(events, ordered, actions, start, end);
        return new EventReportAnalysis(ordered,
            activity.OrderByDescending(static item => item.Count).ThenBy(static item => item.Title, StringComparer.OrdinalIgnoreCase).ToArray(),
            timeline, step, start, end, EventIssueContext.CountComputers(events), accounts, recorded, actions, restarts, outages);
    }

    // Timeline entries repeat the observations behind findings, and metrics aren't events.
    private static bool IsEvent(EventReportRow row) => row.Type == "DetectionFinding" || !EventReportRow.IsDerived(row.Type);

    private static void Add(Dictionary<string, KnownGroup> groups, string key, EventIssueDefinition definition, string? subject,
        EventReportRow row, bool related) {

        if (!groups.TryGetValue(key, out KnownGroup? group)) {
            groups[key] = group = new KnownGroup(definition, subject);
        }
        (related ? group.Related : group.Rows).Add(row);
    }

    // A follow-up event stands for the occurrence when the event it follows was not collected.
    private static void PromoteUncovered(KnownGroup group) {
        if (group.Related.Count == 0) {
            return;
        }
        Dictionary<string, DateTime[]> occurrences = group.Rows.GroupBy(static row => row.SourceComputer, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static rows => rows.Key, static rows => rows.Select(Time).OrderBy(static time => time).ToArray(), StringComparer.OrdinalIgnoreCase);
        ILookup<bool, EventReportRow> related = group.Related.ToLookup(IsCovered);
        group.Rows.AddRange(related[false]);
        group.Related.Clear();
        group.Related.AddRange(related[true]);

        bool IsCovered(EventReportRow row) {
            if (!occurrences.TryGetValue(row.SourceComputer, out DateTime[]? times)) {
                return false;
            }
            if (group.Definition.RelatedWithin is not { } within) {
                return true;
            }
            int next = Array.BinarySearch(times, Time(row));
            next = next < 0 ? ~next : next;
            return next < times.Length && times[next] - Time(row) <= within || next > 0 && Time(row) - times[next - 1] <= within;
        }

        static DateTime Time(EventReportRow row) => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated);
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
        IReadOnlyList<EventReportRow> events, IReadOnlyList<EventReportIssue> issues, IReadOnlyList<EventReportAction> actions, DateTime? start, DateTime? end) {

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
        var changes = new HashSet<EventReportRow>(issues.Where(static issue => issue.Kind == EventReportIssueKind.Change).SelectMany(static issue => issue.Rows)
            .Concat(actions.SelectMany(static action => action.Rows)));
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

    private static string ClaimId(Dictionary<string, int> used, string value) {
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
        while (used.ContainsKey(id)) {
            // Thousands of computers can share one basis, so the search goes on where it last ended.
            used[basis]++;
            id = basis + "-" + used[basis].ToString(CultureInfo.InvariantCulture);
        }
        used[id] = 1;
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
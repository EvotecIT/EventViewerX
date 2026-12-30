using System.Globalization;

namespace EventViewerX.Reporting;

/// <summary>The sentences the HTML report and the email share, so both say the same thing.</summary>
internal static class EventReportWording {
    internal static string Number(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    internal static string Plural(long count, string singular, string? plural = null) =>
        Number(count) + " " + (count == 1 ? singular : plural ?? singular + "s");

    internal static string Time(DateTime utc) => utc.ToString("d MMM yyyy, HH:mm", CultureInfo.InvariantCulture);

    internal static string ShortName(string computer) => EventIssueContext.ShortName(computer);

    internal static string Severity(EventDetectionSeverity severity) => severity switch {
        EventDetectionSeverity.Critical => "Critical",
        EventDetectionSeverity.High => "High",
        EventDetectionSeverity.Medium => "Medium",
        EventDetectionSeverity.Low => "Low",
        _ => "For information"
    };

    /// <summary>"1 Dec 2026, 00:00 to 7 Dec 2026, 23:59 UTC"; null without events or a requested period.</summary>
    internal static string? Period(EventReportAnalysis analysis) => analysis.PeriodStartUtc.HasValue && analysis.PeriodEndUtc.HasValue
        ? Range(analysis.PeriodStartUtc.Value, analysis.PeriodEndUtc.Value)
        : null;

    internal static string When(EventReportIssue issue) => Range(issue.FirstSeenUtc, issue.LastSeenUtc);

    /// <summary>"PC01 (14), PC02 (9) and 3 more".</summary>
    internal static string Where(EventReportIssue issue, int maximum = 5) {
        if (issue.Computers.Count == 0) {
            return "Not recorded";
        }
        if (issue.Computers.Count == 1) {
            return issue.Computers[0].Computer;
        }
        string text = string.Join(", ", issue.Computers.Take(maximum).Select(static item => ShortName(item.Computer) + " (" + Number(item.Count) + ")"));
        return issue.Computers.Count > maximum ? text + " and " + Number(issue.Computers.Count - maximum) + " more" : text;
    }

    internal static EventReportIssue[] NeedAttention(EventReportAnalysis analysis) =>
        analysis.Problems.Where(static issue => issue.NeedsAttention).ToArray();

    /// <summary>Changes the accounts, groups and policies pages don't tell, such as a new service or scheduled task.</summary>
    internal static EventReportIssue[] OtherChanges(EventReportAnalysis analysis) {
        var told = new HashSet<EventReportRow>(analysis.Actions.SelectMany(static action => action.Rows));
        return analysis.Changes.Where(issue => !issue.Rows.All(told.Contains)).ToArray();
    }

    /// <summary>How many times those changes happened. One entry can stand for several.</summary>
    internal static int CountOtherChanges(EventReportAnalysis analysis) {
        var told = new HashSet<EventReportRow>(analysis.Actions.SelectMany(static action => action.Rows));
        return OtherChanges(analysis).Sum(issue => Math.Min(issue.Count, issue.Rows.Count(row => !told.Contains(row))));
    }

    internal static IEnumerable<EventReportAction> ByRisk(IEnumerable<EventReportAction> actions) =>
        actions.OrderByDescending(ReviewWeight).ThenByDescending(static action => action.TimeUtc);

    // New administrative access and cleared logs come before changes that can only be misused later.
    internal static int ReviewWeight(EventReportAction action) => action.Concern == null ? 0
        : action.Kind is EventReportActionKind.MemberAdded or EventReportActionKind.Cleared ? 3
        : action.After == "Password never expires" ? 1
        : action.Kind is EventReportActionKind.Changed or EventReportActionKind.Deleted ? 2
        : 1;

    internal static int AffectedComputers(IEnumerable<EventReportIssue> issues) => issues
        .SelectMany(static issue => issue.Computers)
        .Select(static item => item.Computer)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .Count();

    internal static int FailedSources(EventReport report) => report.Coverage.Count(static source => !source.Succeeded && !IsUnconfirmed(source));

    /// <summary>Nobody said what the rules should have been able to read, or reading had trouble. No single source failed.</summary>
    internal static bool IsUnconfirmed(EventReportCoverage source) => source.Status == "Detection coverage failure";

    /// <summary>What the rules of a detection report need, as opposed to a computer and log that was queried.</summary>
    internal static bool IsRuleNeed(EventReportCoverage source) => source.MachineName == "Detection"
        && (source.Status.StartsWith("Observed ", StringComparison.Ordinal) || source.Status.StartsWith("Missing ", StringComparison.Ordinal));

    /// <summary>"2 of 5 sources couldn't be read".</summary>
    internal static string FailedText(EventReport report) => report.Coverage.Any(IsRuleNeed)
        ? Number(FailedSources(report)) + " of the " + Number(report.Coverage.Count(static source => !IsUnconfirmed(source))) + " computers, logs and event types the rules need weren't read"
        : report.Coverage.Count == 1 ? "The source couldn't be read"
        : Number(FailedSources(report)) + " of " + Plural(report.Coverage.Count, "source") + " couldn't be read";

    /// <summary>
    /// How many events the report shows. A detection report also holds its findings, a timeline that repeats them and
    /// its metrics; those aren't events.
    /// </summary>
    internal static int EventCount(EventReport report) => report.Rows.Count(static row => IsEvent(row.Event) || IsObservation(row.Event));

    /// <summary>What the report holds: events, or findings alone when they came without their events.</summary>
    internal static (string Label, int Count) Contents(EventReport report) {
        int events = EventCount(report);
        int findings = events > 0 ? 0 : report.Rows.Count(static row => row.Type == "DetectionFinding");
        return findings > 0 ? ("Findings", findings) : ("Events", events);
    }

    /// <summary>A row of its own, rather than something a detection report says about other events.</summary>
    internal static bool IsEvent(EventReportRow row) => row.Type is not ("DetectionFinding" or "IncidentTimeline" or "DecisionMetric");

    /// <summary>An event on the timeline of a detection report, as opposed to a finding there.</summary>
    internal static bool IsObservation(EventReportRow row) => row.Type == "IncidentTimeline"
        && EventIssueContext.Field(row, nameof(EventTimelineEntry.Kind)) == nameof(EventTimelineEntryKind.Observation);

    internal static string Verdict(EventReport report, EventReportAnalysis analysis) {
        EventReportIssue[] attention = NeedAttention(analysis);
        if (attention.Length > 0) {
            int affected = AffectedComputers(attention);
            string where = affected == 0 ? string.Empty
                : analysis.Computers.Count == 1 ? " on " + ShortName(analysis.Computers[0].Computer)
                : " on " + Number(affected) + " of " + Plural(analysis.Computers.Count, "computer");
            return Plural(attention.Length, "problem") + (attention.Length == 1 ? " needs" : " need") + " attention" + where;
        }
        if (analysis.Issues.Count > 0) {
            return "Nothing needs attention right away";
        }
        return report.Rows.Count == 0 ? "No matching events were found" : "No problems were found in these events";
    }

    internal static string VerdictDetail(EventReport report, EventReportAnalysis analysis) {
        EventReportIssue[] attention = NeedAttention(analysis);
        var parts = new List<string>();
        if (attention.Length > 0) {
            parts.Add("Start with this one: " + attention[0].Title + ".");
        } else if (analysis.Problems.Count > 0) {
            parts.Add(Plural(analysis.Problems.Count, "minor problem") + (analysis.Problems.Count == 1 ? " is" : " are") + " worth knowing about.");
        }
        if (Incomplete(report) is { } incomplete) {
            parts.Add(incomplete);
        } else if (report.Rows.Count == 0 && report.Coverage.Count > 0) {
            parts.Add(report.Coverage.Count == 1 ? "The source was read." : "All " + Plural(report.Coverage.Count, "source") + " were read.");
        }
        return string.Join(" ", parts);
    }

    /// <summary>The report got its events from the caller, who didn't say how completely the logs were read.</summary>
    internal static bool IsSupplied(EventReport report) => report.CompletenessDiagnostic == EventReportEngine.SuppliedEventsDiagnostic;

    /// <summary>Why the report can't claim to show everything; null when it can.</summary>
    internal static string? Incomplete(EventReport report) {
        if (EventReportSummary.Create(report).IsComplete) {
            return null;
        }
        int failed = FailedSources(report);
        if (failed > 0) {
            return FailedText(report) + ", so problems there aren't shown.";
        }
        if (report.Coverage.Any(static source => !source.Succeeded)) {
            return "It isn't certain that everything the rules need was read, so some problems may be missing.";
        }
        if (IsSupplied(report)) { return report.CompletenessDiagnostic; }
        return report.ScanLimitReached
            ? "The query stopped at its limit, so there may be more events than this report shows."
            : "The query didn't finish completely, so some events may be missing.";
    }

    private static string Range(DateTime start, DateTime end) {
        if (end - start < TimeSpan.FromMinutes(1)) {
            return Time(end) + " UTC";
        }
        return Time(start) + " to " + (start.Date == end.Date ? end.ToString("HH:mm", CultureInfo.InvariantCulture) : Time(end)) + " UTC";
    }
}

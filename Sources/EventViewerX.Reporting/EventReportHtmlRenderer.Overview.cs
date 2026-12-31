using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const int FirstLook = 5;
    private const int MaximumComputers = 8;
    private const int MaximumActivity = 8;

    private static void RenderOverview(AppPage page, EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention, int otherChanges,
        FindingRow[] findings, string problemsPage) {

        string detail = VerdictDetail(report, analysis);
        page.Summary = Verdict(report, analysis) + "." + (detail.Length == 0 ? string.Empty : " " + detail);
        RenderCounts(page, report, analysis, attention, findings.Length, problemsPage);
        RenderWhen(page, analysis, attention);
        ActionRow[] review = ActionRows(analysis.Actions).Where(static row => row.Action.Concern != null).ToArray();
        List<(string, Action<Content>)> breakdowns = Breakdowns(report, analysis, attention, findings);
        bool pages = analysis.Actions.Count + analysis.Lockouts.Count + analysis.SignIns.Count + analysis.ServiceTickets.Count
            + analysis.GroupLookups.Count + analysis.Restarts.Count + analysis.ReplicationOutages.Count + analysis.Problems.Count + otherChanges > 0;
        void InThisReport(Content section) => section.StatusList(list => RenderAreas(list, analysis, attention, otherChanges, findings, problemsPage));
        if (attention.Length + review.Length == 0) {
            if (pages) {
                breakdowns.Insert(0, ("In this report", InThisReport));
            }
            RenderSideBySide(page, breakdowns);
            return;
        }
        page.Columns(columns => columns
            .Column(main => {
                main.Span = 8;
                main.Tabs(tabs => {
                    tabs.Id = "overview-tabs";
                    tabs.Label = "Overview";
                    if (attention.Length > 0) {
                        tabs.Tab("Look at first", tab => {
                            tab.Badge = Number(attention.Length);
                            tab.BadgeTone = SeverityTone(attention[0].Severity);
                            RenderIssueQueue(tab, attention, FirstLook);
                        });
                    }
                    if (review.Length > 0) {
                        tabs.Tab("Changes to review", tab => {
                            tab.Badge = Number(review.Length);
                            tab.BadgeTone = Tone.Warning;
                            RenderReview(tab, review, AllActions);
                        });
                    }
                });
            })
            .Column(aside => {
                aside.Span = 4;
                if (findings.Length > 0) {
                    aside.Section("How serious the findings are", section => section.Distribution(distribution => {
                        foreach (IGrouping<EventDetectionSeverity, FindingRow> group in findings.GroupBy(static finding => finding.Severity).OrderByDescending(static group => group.Key)) {
                            distribution.Item(Severity(group.Key), group.Count(), item => {
                                item.Tone = SeverityTone(group.Key);
                                item.Target = FindingsWhere("severity", Severity(group.Key));
                            });
                        }
                    }));
                }
                aside.Section("In this report", InThisReport);
            }));
        RenderSideBySide(page, breakdowns);
    }

    /// <summary>One line per page, so a reader sees where something happened without opening each of them.</summary>
    private static void RenderAreas(StatusList list, EventReportAnalysis analysis, EventReportIssue[] attention, int otherChanges,
        FindingRow[] findings, string problemsPage) {

        void Add(string title, string count, string detail, Tone tone, string target) => list.Status(title, count, status => {
            status.Tone = tone;
            status.Detail = detail;
            status.Target = "#" + target;
        });
        if (findings.Length > 0) {
            int severe = findings.Count(static finding => finding.Severity >= EventDetectionSeverity.High);
            Add("Detections", Plural(findings.Length, "finding"), severe == 0 ? "None high or critical" : Number(severe) + " high or critical",
                severe == 0 ? Tone.Muted : Tone.Danger, DetectionsPage);
        }
        foreach (AreaPage area in Areas) {
            EventReportAction[] actions = analysis.Actions.Where(action => action.Area == area.Area).ToArray();
            if (actions.Length == 0) {
                continue;
            }
            int review = actions.Count(static action => action.Concern != null);
            Add(area.Title, Plural(actions.Length, "change"), review == 0 ? "Nothing stands out" : Number(review) + " to review",
                review == 0 ? Tone.Muted : Tone.Warning, area.Id);
        }
        if (analysis.Lockouts.Count > 0) {
            Add("Lockouts", Plural(analysis.Lockouts.Count, "account"), Plural(analysis.Lockouts.Sum(static item => item.Lockouts.Count), "lockout"), Tone.Danger, LockoutsPage);
        }
        if (analysis.SignIns.Count > 0) {
            int refused = analysis.SignIns.Where(static item => item.Refused).Sum(static item => item.Count);
            Add("Sign-ins", Number(refused) + " refused", "of " + Number(analysis.SignIns.Sum(static item => item.Count)) + " sign-ins", refused == 0 ? Tone.Muted : Tone.Warning, SignInsPage);
        }
        if (analysis.ServiceTickets.Count > 0) {
            int outdated = Distinct(analysis.ServiceTickets.Where(static item => item.Weakness != null), static item => item.Service);
            Add("Service tickets", Plural(Distinct(analysis.ServiceTickets, static item => item.Service), "service"),
                outdated == 0 ? "Nothing stands out" : Number(outdated) + " with outdated encryption", outdated == 0 ? Tone.Muted : Tone.Warning, TicketsPage);
        }
        if (analysis.GroupLookups.Count > 0) {
            Add("Membership lookups", Plural(analysis.GroupLookups.Sum(static item => item.Count), "lookup"),
                "by " + Plural(Distinct(analysis.GroupLookups, static item => item.Actor), "account"), Tone.Muted, LookupsPage);
        }
        if (analysis.ReplicationOutages.Count > 0) {
            int open = analysis.ReplicationOutages.Count(static item => item.State == EventReportOutageState.NotRecovered);
            Add("Replication", Number(open) + " not recovered", "of " + Plural(analysis.ReplicationOutages.Count, "outage or pause", "outages and pauses"), open == 0 ? Tone.Muted : Tone.Danger, ReplicationPage);
        }
        if (analysis.Restarts.Count > 0) {
            int unexpected = analysis.Restarts.Count(static item => !item.Planned);
            Add("Restarts and crashes", Number(unexpected) + " unexpected", "of " + Plural(analysis.Restarts.Count, "restart"), unexpected == 0 ? Tone.Muted : Tone.Danger, RestartsPage);
        }
        if (problemsPage == ProblemsPage && analysis.Problems.Count + otherChanges > 0) {
            string[] parts = { analysis.Problems.Count == 0 ? string.Empty : "of " + Plural(analysis.Problems.Count, "problem"), otherChanges == 0 ? string.Empty : Plural(otherChanges, "change") + " on computers" };
            Add("Problems", Number(attention.Length) + " need attention", string.Join(", ", parts.Where(static part => part.Length > 0)), attention.Length == 0 ? Tone.Muted : SeverityTone(attention[0].Severity), ProblemsPage);
        }
    }

    private static void RenderRoutine(Content content, EventReportAnalysis analysis) {
        content.Text("Events that don't point to a problem.", Quiet);
        // Several event IDs can record the same thing.
        var activity = analysis.Activity.GroupBy(static item => item.Title, StringComparer.OrdinalIgnoreCase).Select(static group => (
            Title: group.Key,
            Count: group.Sum(static item => item.Count),
            Computers: EventIssueContext.CountComputers(group.SelectMany(static item => item.Rows).ToArray()).Count,
            LastSeenUtc: group.Max(static item => item.LastSeenUtc))).OrderByDescending(static item => item.Count);
        content.Distribution(distribution => {
            foreach ((string title, int count, int computers, DateTime last) in activity.Take(MaximumActivity)) {
                distribution.Item(title, count, item => {
                    item.Detail = (computers == 0 ? string.Empty : Plural(computers, "computer") + ", ") + "last " + Time(last) + " UTC";
                    item.Target = DatasetView.ViewTarget(AllEvents, AllView, target => target.Filter("what", FilterOperator.Equal, title));
                });
            }
        });
    }

    private static void RenderCounts(AppPage page, EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention, int findings, string problemsPage) {
        int minor = analysis.Problems.Count - attention.Length;
        int failed = FailedSources(report);
        page.KpiStrip(kpis => {
            kpis.Kpi("Need attention", Number(attention.Length), kpi => {
                kpi.Lead = true;
                kpi.Tone = attention.Length == 0 ? Tone.Success : SeverityTone(attention[0].Severity);
                kpi.Detail = minor == 0 ? null : "and " + Number(minor) + " minor";
                kpi.Target = analysis.Problems.Count == 0 ? null : "#" + problemsPage;
            });
            if (findings > 0) {
                kpis.Kpi("Findings", Number(findings), static kpi => {
                    kpi.Detail = "matches of detection rules";
                    kpi.Target = DatasetView.ViewTarget(FindingGrid, AllView);
                });
            }
            if (analysis.Actions.Count > 0) {
                int review = analysis.Actions.Count(static action => action.Concern != null);
                kpis.Kpi("Changes to review", Number(review), kpi => {
                    kpi.Tone = review == 0 ? Tone.Success : Tone.Warning;
                    kpi.Detail = "of " + Number(analysis.Actions.Count);
                    kpi.Target = DatasetView.ViewTarget(AllActions, review == 0 ? AllView : "review");
                });
            }
            if (analysis.Lockouts.Count > 0) {
                kpis.Kpi("Accounts locked out", Number(analysis.Lockouts.Count), static kpi => {
                    kpi.Tone = Tone.Danger;
                    kpi.Target = "#" + LockoutsPage;
                });
            }
            kpis.Kpi("Computers affected", Number(AffectedComputers(attention)), kpi =>
                kpi.Detail = analysis.Computers.Count == 0 ? null : "of " + Number(analysis.Computers.Count) + " with events");
            (string label, int count) = Contents(report);
            // A report of findings already has a tile with their number.
            if (findings == 0 || label != "Findings") {
                kpis.Kpi(label, Number(count), kpi => kpi.Target = count == 0 || label != "Events" ? null : "#" + EventsPage);
            }
            if (report.Coverage.Any(static source => !IsUnconfirmed(source))) {
                kpis.Kpi(report.Coverage.Any(IsRuleNeed) ? "Needed, not read" : "Sources not read", Number(failed), kpi => {
                    kpi.Tone = failed > 0 ? Tone.Warning : Tone.None;
                    kpi.Detail = report.Coverage.Any(IsRuleNeed) ? "of " + Number(report.Coverage.Count(static source => !IsUnconfirmed(source))) + " the rules need" : "of " + Number(report.Coverage.Count);
                    kpi.Target = "#" + SourcesPage;
                });
            }
        });
    }

    /// <summary>The names that computers of different domains have in common.</summary>
    private static HashSet<string> SharedShortNames(EventReportAnalysis analysis) => new(analysis.Computers.GroupBy(static item => ShortName(item.Computer), StringComparer.OrdinalIgnoreCase)
        .Where(static group => group.Count() > 1).Select(static group => group.Key), StringComparer.OrdinalIgnoreCase);

    /// <summary>Problems and changes over the period. Routine events would hide them, so they are only counted.</summary>
    private static void RenderWhen(Content content, EventReportAnalysis analysis, EventReportIssue[] attention) {
        var problems = new HashSet<EventReportRow>(attention.SelectMany(static issue => issue.Rows));
        var changes = new HashSet<EventReportRow>(analysis.Changes.SelectMany(static issue => issue.Rows)
            .Concat(analysis.Actions.SelectMany(static action => action.Rows)).Where(row => !problems.Contains(row)));
        if (problems.Count + changes.Count == 0) {
            EventReportRow[] events = analysis.Problems.Where(static issue => !IsDetection(issue)).SelectMany(static issue => issue.Rows).Concat(analysis.Activity.SelectMany(static item => item.Rows)).ToArray();
            RenderTimeChart(content, analysis, "When it happened", events.Length > 0 ? "events" : "findings",
                new TimeSeries(events.Length > 0 ? "Events" : "Findings", OtherColor, (events.Length > 0 ? events : analysis.Problems.SelectMany(static issue => issue.Rows)).Select(RowTime)));
            return;
        }
        IEnumerable<DateTime> Problems(bool severe) => attention.SelectMany(static issue => issue.Rows.Select(row => (Row: row, Severity: IsDetection(issue) ? FindingSeverity(issue, row) : issue.Severity)))
            .Where(item => severe ? item.Severity >= EventDetectionSeverity.High : item.Severity == EventDetectionSeverity.Medium).Select(static item => RowTime(item.Row));
        // Minor findings are in the timeline with the routine events, but they aren't events.
        int minor = analysis.Problems.Where(IsDetection).SelectMany(static issue => issue.Rows.Select(row => FindingSeverity(issue, row))).Count(static severity => severity < EventDetectionSeverity.Medium);
        int routine = analysis.Timeline.Sum(static bucket => bucket.Other) - analysis.Problems.Except(attention).Where(IsDetection).Sum(static issue => issue.Rows.Count);
        RenderTimeChart(content, analysis, "When it happened", problems.Count == 0 ? "changes" : changes.Count == 0 ? attention.All(IsDetection) ? "findings" : "problem events" : "problem events and changes",
            routine == 0 && minor == 0 ? null : routine == 0 ? "The " + Plural(minor, "minor finding") + (minor == 1 ? " isn't" : " aren't") + " drawn."
                : "The other " + Plural(routine, "event") + (minor == 0 ? string.Empty : " and " + Plural(minor, "minor finding")) + (routine + minor == 1 ? " isn't" : " aren't") + " drawn.",
            new TimeSeries("High or critical", SevereColor, Problems(severe: true)),
            new TimeSeries("Medium", ProblemColor, Problems(severe: false)),
            new TimeSeries("Changes", ChangeColor, changes.Select(RowTime)));
    }

    private static List<(string, Action<Content>)> Breakdowns(EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention, FindingRow[] findings) {
        var sections = new List<(string, Action<Content>)>();
        if (analysis.Computers.Count > 1) {
            sections.Add(("Where it happened", section => RenderComputers(section, report, analysis, attention)));
        }
        (FindingRow Finding, string Account)[] accounts = findings.SelectMany(static finding => finding.Accounts.Select(account => (finding, account))).ToArray();
        EventReportSignIn[] refused = analysis.SignIns.Where(static item => item.Refused).ToArray();
        if (accounts.Length > 0) {
            sections.Add(("Accounts in findings", section => RenderCounted(section, accounts, static item => item.Account, Tone.Neutral, account => FindingsOf(findings, account))));
        } else if (refused.Length > 0) {
            sections.Add(("Refused sign-ins by account", section => RenderSignInBars(section, refused, "refused", "account", static item => item.Account, Tone.Danger)));
        } else if (analysis.Actions.Count > 0) {
            sections.Add(("Who made changes", section => RenderBars(section, People(ActionRows(analysis.Actions)), AllActions, "actor")));
        }
        if (analysis.Activity.Count > 0) {
            sections.Add(("Routine activity", section => RenderRoutine(section, analysis)));
        }
        return sections;
    }

    private static void RenderComputers(Content section, EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention) {
        var problems = new HashSet<EventReportRow>(attention.SelectMany(static issue => issue.Rows));
        var changes = new HashSet<EventReportRow>(analysis.Changes.SelectMany(static issue => issue.Rows));
        // A detection report has findings instead of its own event rows. With both, only the events count.
        bool recorded = report.Rows.Any(static row => IsEvent(row.Event));
        (string Computer, int Count, int Problems, int Changes)[] computers = report.Rows.Select(static row => row.Event)
            .Where(row => recorded ? IsEvent(row) : row.Type == "DetectionFinding").Where(static row => !string.IsNullOrWhiteSpace(row.SourceComputer))
            .GroupBy(static row => row.SourceComputer.Trim(), StringComparer.OrdinalIgnoreCase)
            .Select(group => (group.Key, group.Count(), group.Count(problems.Contains), group.Count(changes.Contains))).ToArray();
        // Short names fit a phone; the full name is only needed when two computers share the short one.
        HashSet<string> shared = SharedShortNames(analysis);
        if (computers.Length > MaximumComputers) {
            section.Text($"The {MaximumComputers} with the most {(problems.Count > 0 ? "problem events" : "events")}, of {Number(computers.Length)}.", Quiet);
        }
        section.Distribution(distribution => {
            foreach ((string computer, int count, int problemCount, int changeCount) in computers
                         .OrderByDescending(static item => item.Problems).ThenByDescending(static item => item.Count).Take(MaximumComputers)) {
                int issues = attention.Count(issue => issue.Computers.Any(item => string.Equals(item.Computer, computer, StringComparison.OrdinalIgnoreCase)));
                distribution.Item(shared.Contains(ShortName(computer)) ? computer : ShortName(computer), count, item => {
                    item.Unit = (recorded ? "event" : "finding") + (count == 1 ? string.Empty : "s");
                    item.Detail = issues == 0 ? "Nothing needs attention" : Plural(issues, "problem");
                    item.Target = recorded ? ComputerEvents(computer) : FindingsWhere("computer", computer);
                    item.Segment("Problems", problemCount, Tone.Danger)
                        .Segment("Changes", changeCount, Tone.Info)
                        .Segment("Everything else", count - problemCount - changeCount, Tone.Muted);
                });
            }
        });
    }
}

using System.Globalization;
using ChartForgeX;
using ChartForgeX.Core;
using ChartForgeX.Primitives;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;
using Tone = HtmlForgeX.Tone;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const int FirstLook = 5;
    private const int MaximumComputers = 8;
    private const int MaximumActivity = 10;

    // Mid tones that keep their contrast on both the light and the dark page.
    private static readonly ChartColor ProblemColor = ChartColor.FromHex("#D9534F");
    private static readonly ChartColor ChangeColor = ChartColor.FromHex("#3D84D6");
    private static readonly ChartColor OtherColor = ChartColor.FromHex("#93A1B0");

    private static void RenderOverview(AppPage page, EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention, int otherChanges) {
        string detail = VerdictDetail(report, analysis);
        page.Summary = Verdict(report, analysis) + "." + (detail.Length == 0 ? string.Empty : " " + detail);
        RenderCounts(page, report, analysis, attention);
        ActionRow[] review = ActionRows(analysis.Actions).Where(static row => row.Action.Concern != null).ToArray();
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
                    if (analysis.Timeline.Count > 1) {
                        tabs.Tab("When it happened", tab => RenderTimeline(tab, analysis));
                    }
                    if (analysis.Computers.Count > 1) {
                        tabs.Tab("Computers", tab => RenderComputers(tab, report, analysis, attention));
                    }
                    if (analysis.Activity.Count > 0) {
                        tabs.Tab("Routine activity", tab => RenderRoutine(tab, analysis));
                    }
                });
            })
            .Column(aside => {
                aside.Span = 4;
                if (analysis.Actions.Count + analysis.Lockouts.Count + analysis.SignIns.Count + analysis.ServiceTickets.Count
                    + analysis.GroupLookups.Count + analysis.Restarts.Count + analysis.Problems.Count + otherChanges > 0) {
                    aside.Section("In this report", section => section.StatusList(list => RenderAreas(list, analysis, attention, otherChanges)));
                }
            }));
    }

    /// <summary>One line per page, so a reader sees where something happened without opening each of them.</summary>
    private static void RenderAreas(StatusList list, EventReportAnalysis analysis, EventReportIssue[] attention, int otherChanges) {
        void Add(string title, string count, string detail, Tone tone, string target) => list.Status(title, count, status => {
            status.Tone = tone;
            status.Detail = detail;
            status.Target = "#" + target;
        });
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
        if (analysis.Restarts.Count > 0) {
            int unexpected = analysis.Restarts.Count(static item => !item.Planned);
            Add("Restarts and crashes", Number(unexpected) + " unexpected", "of " + Plural(analysis.Restarts.Count, "restart"), unexpected == 0 ? Tone.Muted : Tone.Danger, RestartsPage);
        }
        if (analysis.Problems.Count + otherChanges > 0) {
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
        content.Table(activity.Take(MaximumActivity), static table => {
            table.Label = "Routine activity";
            table.Column("Activity", static item => item.Title);
            table.Column("Events", static item => item.Count);
            table.Column("Computers", static item => item.Computers);
            table.Column("Latest (UTC)", static item => Time(item.LastSeenUtc));
        });
    }

    private static void RenderCounts(AppPage page, EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention) {
        int minor = analysis.Problems.Count - attention.Length;
        int failed = FailedSources(report);
        page.KpiStrip(kpis => {
            kpis.Kpi("Need attention", Number(attention.Length), kpi => {
                kpi.Lead = true;
                kpi.Tone = attention.Length == 0 ? Tone.Success : SeverityTone(attention[0].Severity);
                kpi.Detail = minor == 0 ? null : "and " + Number(minor) + " minor";
                kpi.Target = analysis.Problems.Count == 0 ? null : "#" + ProblemsPage;
            });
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
            kpis.Kpi("Events", Number(report.Rows.Count), kpi => kpi.Target = report.Rows.Count == 0 ? null : "#" + EventsPage);
            if (report.Coverage.Count > 0) {
                kpis.Kpi("Sources not read", Number(failed), kpi => {
                    kpi.Tone = failed > 0 ? Tone.Warning : Tone.None;
                    kpi.Detail = "of " + Number(report.Coverage.Count);
                    kpi.Target = "#" + SourcesPage;
                });
            }
        });
    }

    private static void RenderTimeline(Content section, EventReportAnalysis analysis) {
        section.Text("Events per " + Step(analysis.TimelineStep) + " in UTC, across the whole period.", Quiet);
        Chart chart = Chart.Create().Size(960, 260).XAxis(static axis => axis.TimeScale()).YAxis(static axis => axis.Min = 0)
            .Bars(static bars => bars.Stacked()).DataLabels(false);
        void Add(string name, Func<EventReportTimeBucket, int> count, ChartColor color) {
            if (analysis.Timeline.Any(bucket => count(bucket) > 0)) {
                chart.AddBar(name, analysis.Timeline.Select(bucket => new ChartPoint(bucket.StartUtc, count(bucket))), color);
            }
        }
        Add("Problems", static bucket => bucket.Problems, ProblemColor);
        Add("Changes", static bucket => bucket.Changes, ChangeColor);
        Add("Everything else", static bucket => bucket.Other, OtherColor);
        // Over several days the axis names each day once; hours alone wouldn't say which day they belong to.
        DateTime first = analysis.Timeline[0].StartUtc, last = analysis.Timeline[analysis.Timeline.Count - 1].StartUtc;
        double days = (last - first).TotalDays;
        if (analysis.TimelineStep < TimeSpan.FromDays(1) && days is >= 2 and <= 14) {
            chart.XLabels(Enumerable.Range(0, (int)days + 2).Select(day => first.Date.AddDays(day))
                .Where(day => day >= first && day <= last)
                .Select(static day => new ChartAxisLabel(day, day.ToString("ddd d MMM", CultureInfo.InvariantCulture))));
        }
        section.Chart(chart);
    }

    private static string Step(TimeSpan step) => step switch {
        { TotalDays: 7 } => "week",
        { TotalDays: > 7 } => Number((long)step.TotalDays / 7) + " weeks",
        { TotalDays: 1 } => "day",
        { TotalHours: 1 } => "hour",
        { TotalHours: > 1 } => Number((long)step.TotalHours) + " hours",
        { TotalMinutes: 1 } => "minute",
        _ => Number((long)step.TotalMinutes) + " minutes"
    };

    private static void RenderComputers(Content section, EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention) {
        var problems = new HashSet<EventReportRow>(attention.SelectMany(static issue => issue.Rows));
        var changes = new HashSet<EventReportRow>(analysis.Changes.SelectMany(static issue => issue.Rows));
        Dictionary<string, (int Problems, int Changes)> counts = report.Rows.Select(static row => row.Event)
            .GroupBy(static row => row.SourceComputer.Trim(), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(static group => group.Key, group => (group.Count(problems.Contains), group.Count(changes.Contains)), StringComparer.OrdinalIgnoreCase);
        // Short names fit a phone; the full name is only needed when two computers share the short one.
        var shared = new HashSet<string>(analysis.Computers.GroupBy(static item => ShortName(item.Computer), StringComparer.OrdinalIgnoreCase)
            .Where(static group => group.Count() > 1).Select(static group => group.Key), StringComparer.OrdinalIgnoreCase);
        if (analysis.Computers.Count > MaximumComputers) {
            section.Text($"The {MaximumComputers} with the most {(problems.Count > 0 ? "problem events" : "events")}, of {Number(analysis.Computers.Count)}.", Quiet);
        }
        section.Distribution(distribution => {
            foreach (EventReportComputerCount computer in analysis.Computers
                         .OrderByDescending(item => counts[item.Computer].Problems).ThenByDescending(static item => item.Count).Take(MaximumComputers)) {
                (int problemCount, int changeCount) = counts[computer.Computer];
                int issues = attention.Count(issue => issue.Computers.Any(item => string.Equals(item.Computer, computer.Computer, StringComparison.OrdinalIgnoreCase)));
                distribution.Item(shared.Contains(ShortName(computer.Computer)) ? computer.Computer : ShortName(computer.Computer), computer.Count, item => {
                    item.Unit = computer.Count == 1 ? "event" : "events";
                    item.Detail = issues == 0 ? "Nothing needs attention" : Plural(issues, "problem");
                    item.Target = ComputerEvents(computer.Computer);
                    item.Segment("Problems", problemCount, Tone.Danger)
                        .Segment("Changes", changeCount, Tone.Info)
                        .Segment("Everything else", computer.Count - problemCount - changeCount, Tone.Muted);
                });
            }
        });
    }
}

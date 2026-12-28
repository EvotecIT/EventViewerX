using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private static void RenderProblems(AppPage page, EventReportAnalysis analysis, EventReportIssue[] attention, EventReportIssue[] changes) {
        EventReportIssue[] minor = analysis.Problems.Except(attention).ToArray();
        page.Summary = (attention.Length > 0 ? Plural(attention.Length, "problem") + " to look into." : "Nothing needs attention right away.")
            + " Repeated events are grouped. Choose one for its cause, what to do and the evidence.";
        void Queues(Content main) => main.Tabs(tabs => {
            tabs.Id = "problems-tabs";
            tabs.Label = "Problems";
            void Add(string title, EventReportIssue[] issues, string? text) {
                if (issues.Length == 0) {
                    return;
                }
                tabs.Tab(title, tab => {
                    tab.Badge = Number(issues.Length);
                    tab.BadgeTone = issues == attention ? SeverityTone(issues[0].Severity) : Tone.Muted;
                    if (text != null) {
                        tab.Text(text, Quiet);
                    }
                    RenderIssueQueue(tab, issues, 12);
                });
            }
            Add("Needs attention", attention, null);
            Add("Minor", minor, "Worth knowing, but nothing to act on right away.");
            Add("Changes on computers", changes, "Normal when they were planned. Check the ones you don't recognise.");
        });
        if (analysis.Problems.Count < 4) {
            Queues(page);
            return;
        }
        page.Columns(columns => columns
            .Column(main => {
                main.Span = 8;
                Queues(main);
            })
            .Column(aside => {
                aside.Span = 4;
                aside.Section("How serious", section => section.Distribution(distribution => {
                    foreach (IGrouping<EventDetectionSeverity, EventReportIssue> group in analysis.Problems.GroupBy(static issue => issue.Severity).OrderByDescending(static group => group.Key)) {
                        distribution.Item(Severity(group.Key), group.Count(), item => {
                            item.Tone = SeverityTone(group.Key);
                            item.Unit = group.Count() == 1 ? "problem" : "problems";
                        });
                    }
                }));
                aside.Section("What they are about", section => RenderCounted(section, analysis.Problems, static issue => issue.Area, Tone.Neutral));
                HashSet<string> shared = SharedShortNames(analysis);
                (EventReportIssue Issue, string Computer)[] places = analysis.Problems.SelectMany(issue => issue.Computers
                    .Select(computer => (issue, shared.Contains(ShortName(computer.Computer)) ? computer.Computer : ShortName(computer.Computer)))).ToArray();
                if (places.Select(static place => place.Computer).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1) {
                    aside.Section("Computers with the most problems", section => RenderCounted(section, places, static place => place.Computer, Tone.Neutral));
                }
            }));
    }

    private static void RenderIssueQueue(Content content, EventReportIssue[] issues, int visible) => content.Queue(queue => {
        queue.KeepOrder = true;
        queue.Ranked = false;
        queue.Visible = visible;
        foreach (EventReportIssue issue in issues) {
            queue.Item(issue.Title, item => {
                if (issue.Impact.Length > 0) {
                    item.Detail = issue.Impact;
                } else if (!issue.IsRecognized) {
                    item.Detail = "There is no built-in explanation for this event; its own message is the best lead.";
                }
                item.Tone = SeverityTone(issue.Severity);
                item.Status = Severity(issue.Severity);
                // Detections have a page of their own, so there the badge would say the same on every line.
                item.Badge = IsDetection(issue) ? null : issue.Area;
                item.BadgeTone = Tone.Muted;
                item.Fact("Do next", issue.NextSteps[0]);
                if (IsDetection(issue) && issue.Evidence.FirstOrDefault(static fact => fact.Label is "Account" or "Accounts") is { } accounts) {
                    item.Fact(accounts.Label, accounts.Value);
                }
                item.Fact("Last seen", Time(issue.LastSeenUtc) + " UTC");
                item.Action = new NextStep { Label = "Cause and evidence", Target = "#" + issue.Id, Drawer = true };
            });
        }
    });
}

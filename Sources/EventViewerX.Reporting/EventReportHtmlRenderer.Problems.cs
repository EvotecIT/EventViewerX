using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private static void RenderProblems(AppPage page, EventReportAnalysis analysis, EventReportIssue[] attention, EventReportIssue[] changes) {
        EventReportIssue[] minor = analysis.Problems.Except(attention).ToArray();
        page.Summary = (attention.Length > 0 ? Plural(attention.Length, "problem") + " to look into." : "Nothing needs attention right away.")
            + " Repeated events are grouped. Choose one for its cause, what to do and the evidence.";
        page.Tabs(tabs => {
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
    }

    private static void RenderIssueQueue(Content content, EventReportIssue[] issues, int visible) => content.Queue(queue => {
        queue.KeepOrder = true;
        queue.Ranked = false;
        queue.Visible = visible;
        foreach (EventReportIssue issue in issues) {
            queue.Item(issue.Title, item => {
                item.Detail = issue.Impact.Length > 0 ? issue.Impact : "There is no built-in explanation for this event; its own message is the best lead.";
                item.Tone = SeverityTone(issue.Severity);
                item.Status = Severity(issue.Severity);
                item.Badge = issue.Area;
                item.BadgeTone = Tone.Muted;
                item.Fact("Do next", issue.NextSteps[0]);
                item.Fact("Last seen", Time(issue.LastSeenUtc) + " UTC");
                item.Action = new NextStep { Label = "Cause and evidence", Target = "#" + issue.Id, Drawer = true };
            });
        }
    });
}

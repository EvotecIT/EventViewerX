using HtmlForgeX;
using HtmlForgeX.Email;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

/// <summary>Creates event-report emails without choosing a mail transport.</summary>
/// <remarks>The email says what is wrong and what to do first. The events themselves belong in the HTML report or an export.</remarks>
public static class EventReportEmailRenderer {
    private const int MaximumListed = 5;

    /// <summary>Renders a short summary of the report: the verdict, the most serious problems and what changed.</summary>
    /// <param name="report">Report to summarize.</param>
    /// <param name="maximumProblems">How many problems to explain. The next ones are listed by title.</param>
    public static Task<EventEmailPackage> RenderAsync(EventReport report, int maximumProblems = 3) {
        if (maximumProblems < 0) {
            throw new ArgumentOutOfRangeException(nameof(maximumProblems));
        }
        return RenderAsync(report, new EventReportEmailOptions { MaximumProblems = maximumProblems });
    }

    /// <summary>Renders the summary of the report together with an introduction, a logo, a link to the full report or notes.</summary>
    /// <param name="report">Report to summarize.</param>
    /// <param name="options">What the email shows beside the summary.</param>
    public static async Task<EventEmailPackage> RenderAsync(EventReport report, EventReportEmailOptions options) {
        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        if (options == null) {
            throw new ArgumentNullException(nameof(options));
        }
        int maximumProblems = options.MaximumProblems;
        if (maximumProblems < 0) {
            throw new ArgumentOutOfRangeException(nameof(options), "MaximumProblems can't be negative.");
        }
        if (options.ReportUrl is { } url && !(url.IsAbsoluteUri && (url.Scheme == Uri.UriSchemeHttp || url.Scheme == Uri.UriSchemeHttps))) {
            throw new ArgumentException("The address of the report has to start with http or https.", nameof(options));
        }
        EventReportAnalysis analysis = EventReportAnalyzer.Analyze(report);
        EventReportIssue[] attention = NeedAttention(analysis);
        bool nothingToReport = report.Rows.Count == 0 && !string.IsNullOrWhiteSpace(options.NoEventsText);
        string verdict = nothingToReport ? options.NoEventsText!.Trim() : Verdict(report, analysis);
        var email = new Email {
            Subject = report.Title + ": " + (attention.Length == 1 ? attention[0].Title : char.ToLowerInvariant(verdict[0]) + verdict.Substring(1)),
            Preheader = attention.Length > 0 ? attention[0].Title : Plural(report.Rows.Count, "event") + " checked.",
            Theme = new Theme { Mode = ThemeMode.Auto }
        };
        if (options.Logo is { Length: > 0 } logo) {
            email.Images.Embedding = ImageEmbedding.ContentId;
            email.Images.Optimize = false;
            email.Header.Add(EmailLogo.Create(logo, report.Title));
        }
        email.Header.Add(new EmailText(Period(analysis) is { } period ? report.Title + " · " + period : report.Title) { Tone = Tone.Muted });
        if (!string.IsNullOrWhiteSpace(options.Intro)) {
            email.Body.Add(new EmailText(options.Intro!.Trim()));
        }
        email.Body.Add(CreateSummary(report, analysis, attention, verdict, options, nothingToReport));
        if (options.Notes.Count > 0) {
            email.Body.Add(CreateNotes(options.Notes));
        }
        EventReportIssue[] first = attention.Take(maximumProblems).ToArray();
        if (first.Length > 0) {
            email.Body.Add(CreateProblems(first));
        }
        if (attention.Length > first.Length) {
            email.Body.Add(CreateList("Also needs attention", attention.Skip(first.Length).Select(static issue => issue.Title).ToArray()));
        }
        EventReportAction[] review = ByRisk(analysis.Actions.Where(static action => action.Concern != null)).ToArray();
        if (review.Length > 0) {
            email.Body.Add(CreateList("Changes to review", review.Select(static action =>
                action.Summary + (action.Actor == null ? string.Empty : ", by " + action.Actor) + ". " + action.Concern).ToArray()));
        }
        EventReportIssue[] otherChanges = OtherChanges(analysis);
        if (otherChanges.Length > 0) {
            email.Body.Add(CreateList(analysis.Actions.Count == 0 ? "What changed" : "Changes on computers", otherChanges.Select(static change => change.Title).ToArray()));
        }
        RenderResult result = await email.RenderAsync().ConfigureAwait(false);
        return new EventEmailPackage(result);
    }

    private static EmailCard CreateSummary(EventReport report, EventReportAnalysis analysis, EventReportIssue[] attention, string verdict,
        EventReportEmailOptions options, bool nothingToReport) {
        int changes = analysis.Actions.Count + CountOtherChanges(analysis);
        int review = analysis.Actions.Count(static action => action.Concern != null);
        (string Label, int Count) contents = Contents(report);
        var card = new EmailCard();
        card.Add(new Heading(verdict) { Level = 2 });
        if (attention.Length == 0 && VerdictDetail(report, analysis) is { Length: > 0 } detail) {
            card.Add(new EmailText(detail));
        }
        if (!nothingToReport) {
            card.Add(new EmailKpiStrip {
                Items = {
                    new Kpi { Label = "Need attention", Value = Number(attention.Length), Tone = attention.Length == 0 ? Tone.Success : Tone.Danger, Lead = true },
                    new Kpi { Label = "Computers affected", Value = Number(AffectedComputers(attention)), Detail = "of " + Number(analysis.Computers.Count) },
                    new Kpi { Label = "Changes", Value = Number(changes), Detail = review == 0 ? null : Number(review) + " to review" },
                    new Kpi { Label = contents.Label, Value = Number(contents.Count) }
                }
            });
        }
        if (attention.Length > 0 && Incomplete(report) is { } incomplete) {
            card.Add(new Callout { Tone = Tone.Warning, Title = "This isn't the whole picture", Message = incomplete });
        }
        if (options.ReportUrl != null) {
            card.Add(new Button("Open the full report", options.ReportUrl.AbsoluteUri));
        }
        if (options.Attachments.Count > 0) {
            card.Add(new EmailText("Attached: " + string.Join(", ", options.Attachments)) { Tone = Tone.Muted });
        }
        return card;
    }

    // Unlike the other lists, this one is complete, because the full report doesn't have these lines.
    private static EmailCard CreateNotes(IReadOnlyList<string> notes) {
        var card = new EmailCard("Please note");
        var list = new List();
        foreach (string note in notes) {
            list.Item(note);
        }
        card.Add(list);
        return card;
    }

    private static EmailCard CreateProblems(EventReportIssue[] issues) {
        var card = new EmailCard("Look at these first");
        for (int index = 0; index < issues.Length; index++) {
            if (index > 0) {
                card.Add(new Divider { Height = 1 });
            }
            AddProblem(card, issues[index]);
        }
        return card;
    }

    private static void AddProblem(EmailCard card, EventReportIssue issue) {
        card.Add(new Badge(Severity(issue.Severity)) { Tone = issue.Severity >= EventDetectionSeverity.High ? Tone.Danger : Tone.Warning, Margin = new Thickness(0, 0, 8, 0) });
        card.Add(new Heading(issue.Title) { Level = 3 });
        if (issue.Impact.Length > 0) {
            card.Add(new EmailText(issue.Impact));
        }
        var facts = new EmailFacts { ValueAlignment = Alignment.Left };
        if (issue.LikelyCause.Length > 0) {
            facts.Fact("Likely cause", issue.LikelyCause);
        } else if (!issue.IsRecognized && issue.Evidence.Count > 0) {
            facts.Fact(issue.Evidence[0].Label, issue.Evidence[0].Value);
        }
        facts.Fact("Do next", issue.NextSteps[0]);
        facts.Fact("Where", Where(issue, 3));
        card.Add(facts);
    }

    private static EmailCard CreateList(string title, string[] lines) {
        var card = new EmailCard(title);
        var list = new List();
        foreach (string line in lines.Take(MaximumListed)) {
            list.Item(line);
        }
        card.Add(list);
        if (lines.Length > MaximumListed) {
            card.Add(new EmailText("And " + Number(lines.Length - MaximumListed) + " more in the full report.") { Tone = Tone.Muted });
        }
        return card;
    }
}

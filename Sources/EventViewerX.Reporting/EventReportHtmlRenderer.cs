using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

/// <summary>
/// Renders an event report as one HTML file: what is wrong and what to do first, then each problem explained, then every
/// event in a filterable table. The file holds everything it uses, so it opens without internet access.
/// </summary>
public static partial class EventReportHtmlRenderer {
    private const string ProblemsPage = "problems";
    private const string ChangesPage = "changes";
    private const string EventsPage = "events";
    private const string SourcesPage = "sources";
    // Tall enough to compare rows, short enough that the page still fits most screens.
    private const int GridPixels = 560;

    private static readonly Action<Text> Quiet = static text => text.Tone = Tone.Muted;

    /// <summary>Renders an event report to an HTML string.</summary>
    public static string Render(EventReport report) => Build(report).ToHtml();

    /// <summary>Writes a self-contained HTML report.</summary>
    public static string Save(EventReport report, string path, bool open = false) {
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("An output path is required.", nameof(path));
        }
        string fullPath = Path.GetFullPath(path);
        ReportPackage package = Build(report);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? ".");
        if (open) {
            package.App.Open(fullPath);
        } else {
            package.Save(fullPath);
        }
        return fullPath;
    }

    internal static ReportPackage Build(EventReport report) {
        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        EventReportAnalysis analysis = EventReportAnalyzer.Analyze(report);
        EventReportIssue[] attention = NeedAttention(analysis);
        Dictionary<EventReportIssue, string> names = NameIssues(analysis);
        EventReportIssue[] otherChanges = OtherChanges(analysis);
        var package = new ReportPackage(report.Title) {
            Subtitle = Period(analysis),
            Navigation = NavigationLayout.Sidebar,
            Theme = new Theme { Mode = ThemeMode.Auto },
            Delivery = ReportDelivery.SingleFile,
            // The Sources page says when the report was made and what it read.
            ShowProvenance = false
        };
        package.Brand.Name = "EventViewerX";
        App app = package.App;
        app.Search();
        FindingRow[] findings = Findings(analysis, names);
        // When every problem comes from a rule, the detections page already lists them all.
        bool problems = analysis.Problems.Any(static issue => !IsDetection(issue)) || otherChanges.Length > 0;
        package.Page("overview", "Overview", page => {
            page.Icon = Icons.LayoutDashboard;
            RenderOverview(page, report, analysis, attention, CountOtherChanges(analysis), findings, problems ? ProblemsPage : DetectionsPage);
        });
        if (problems) {
            package.Page(ProblemsPage, "Problems", page => {
                page.Icon = Icons.AlertTriangle;
                if (attention.Length > 0) {
                    page.Badge = Number(attention.Length);
                    page.BadgeTone = SeverityTone(attention[0].Severity);
                }
                RenderProblems(page, analysis, attention, otherChanges);
            });
        }
        if (findings.Length > 0) {
            package.Page(DetectionsPage, "Detections", page => {
                page.Icon = Icons.ShieldCheck;
                page.Badge = Number(analysis.Problems.Count(IsDetection));
                page.BadgeTone = SeverityTone(findings.Max(static finding => finding.Issue.Severity));
                RenderDetections(page, analysis, findings);
            });
        }
        if (analysis.Actions.Count > 0) {
            app.Group("What people did", group => {
                group.Page(ChangesPage, "All changes", page => {
                    page.Icon = Icons.History;
                    page.Badge = Number(analysis.Actions.Count);
                    RenderChanges(page, analysis);
                });
                foreach (AreaPage area in Areas) {
                    int count = analysis.Actions.Count(action => action.Area == area.Area);
                    if (count == 0) {
                        continue;
                    }
                    group.Page(area.Id, area.Title, page => {
                        page.Icon = area.Icon;
                        // All changes already prints every one of these.
                        page.Print = false;
                        page.Badge = Number(count);
                        page.BadgeTone = analysis.Actions.Any(action => action.Area == area.Area && action.Concern != null) ? Tone.Warning : Tone.Muted;
                        RenderArea(page, area, analysis);
                    });
                }
            });
        }
        if (analysis.Lockouts.Count + analysis.SignIns.Count + analysis.ServiceTickets.Count + analysis.GroupLookups.Count + analysis.Restarts.Count + analysis.ReplicationOutages.Count > 0) {
            app.Group("Sign-ins and availability", group => {
                if (analysis.Lockouts.Count > 0) {
                    group.Page(LockoutsPage, "Lockouts", page => {
                        page.Icon = Icons.Lock;
                        page.Badge = Number(analysis.Lockouts.Count);
                        page.BadgeTone = Tone.Danger;
                        RenderLockouts(page, analysis);
                    });
                }
                if (analysis.SignIns.Count > 0) {
                    group.Page(SignInsPage, "Sign-ins", page => {
                        page.Icon = Icons.Login;
                        RenderSignIns(page, analysis);
                    });
                }
                if (analysis.ServiceTickets.Count > 0) {
                    int outdated = Distinct(analysis.ServiceTickets.Where(static item => item.Weakness != null), static item => item.Service);
                    group.Page(TicketsPage, "Service tickets", page => {
                        page.Icon = Icons.Key;
                        page.Badge = outdated == 0 ? null : Number(outdated);
                        page.BadgeTone = Tone.Warning;
                        RenderServiceTickets(page, analysis.ServiceTickets);
                    });
                }
                if (analysis.GroupLookups.Count > 0) {
                    group.Page(LookupsPage, "Membership lookups", page => {
                        page.Icon = Icons.Search;
                        RenderGroupLookups(page, analysis.GroupLookups);
                    });
                }
                if (analysis.ReplicationOutages.Count > 0) {
                    int open = analysis.ReplicationOutages.Count(static item => item.State == EventReportOutageState.NotRecovered);
                    group.Page(ReplicationPage, "Replication", page => {
                        page.Icon = Icons.Sitemap;
                        page.Badge = open == 0 ? null : Number(open);
                        page.BadgeTone = Tone.Danger;
                        RenderReplication(page, analysis);
                    });
                }
                if (analysis.Restarts.Count > 0) {
                    int unexpected = analysis.Restarts.Count(static item => !item.Planned);
                    group.Page(RestartsPage, "Restarts and crashes", page => {
                        page.Icon = Icons.Power;
                        page.Badge = unexpected == 0 ? null : Number(unexpected);
                        page.BadgeTone = Tone.Danger;
                        RenderRestarts(page, analysis);
                    });
                }
            });
        }
        app.Group("Evidence", group => {
            if (report.Rows.Any(static row => row.Event.Type != "DetectionFinding")) {
                group.Page(EventsPage, "Events", page => {
                    page.Icon = Icons.List;
                    // The other pages print what these events mean; the full list is for filtering on screen.
                    page.Print = false;
                    RenderEvents(page, report, analysis, names);
                });
            }
            group.Page(SourcesPage, "Sources", page => {
                page.Icon = Icons.Server;
                int failed = FailedSources(report);
                if (failed > 0) {
                    page.Badge = Number(failed);
                    page.BadgeTone = Tone.Warning;
                }
                RenderSources(page, report, analysis);
            });
        });
        AddDrawers(app, analysis, analysis.Problems.Concat(otherChanges), names);
        return package;
    }

    private static Tone SeverityTone(EventDetectionSeverity severity) => severity switch {
        EventDetectionSeverity.Critical or EventDetectionSeverity.High => Tone.Danger,
        EventDetectionSeverity.Medium => Tone.Warning,
        EventDetectionSeverity.Low => Tone.Info,
        _ => Tone.Muted
    };

    private static string IssueEvents(EventReportIssue issue, string name) => IsDetection(issue) ? FindingsWhere("rule", name)
        : DatasetView.ViewTarget(AllEvents, AllView, target => target.Filter("what", FilterOperator.Equal, name));

    // Links filter the events by what they are part of, so two problems with the same title need different names there.
    private static Dictionary<EventReportIssue, string> NameIssues(EventReportAnalysis analysis) {
        var names = new Dictionary<EventReportIssue, string>();
        var used = new HashSet<string>(analysis.Activity.Select(static item => item.Title), StringComparer.OrdinalIgnoreCase);
        foreach (EventReportIssue issue in analysis.Issues) {
            // The title of a detection counts its findings, which would read oddly on each of them.
            string title = IsDetection(issue) ? RuleTitle(issue) : issue.Title;
            string name = title;
            for (int number = 2; !used.Add(name); number++) {
                name = title + " (" + Number(number) + ")";
            }
            names[issue] = name;
        }
        return names;
    }

    private static string ComputerEvents(string computer) =>
        DatasetView.ViewTarget(AllEvents, AllView, target => target.Filter("computer", FilterOperator.Equal, computer));
}

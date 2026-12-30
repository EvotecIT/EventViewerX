using System.Globalization;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const string AllEvents = "evx-events";
    private const string AllView = "all";
    // Enough to recognise the events on paper; a full log would add a page for every ten of them.
    private const int PrintedEvents = 50;

    private sealed class EventRow {
        internal EventRow(int index, EventReportRow source, EventReportIssue? issue, string what) {
            Key = RowKey(index);
            Source = source;
            Issue = issue;
            What = what;
        }

        internal string Key { get; }
        internal EventReportRow Source { get; }
        internal EventReportIssue? Issue { get; }
        internal string What { get; }
    }

    private sealed class SectionRow {
        internal SectionRow(int index, Dictionary<string, object?> values) {
            Key = RowKey(index);
            Values = values;
        }

        internal string Key { get; }
        internal Dictionary<string, object?> Values { get; }
    }

    private static void RenderEvents(AppPage page, EventReport report, EventReportAnalysis analysis, IReadOnlyDictionary<EventReportIssue, string> names) {
        EventReportRow[] events = report.Rows.Select(static row => row.Event).Where(IsEvent).ToArray();
        EventReportRow[] timeline = report.Rows.Select(static row => row.Event).Where(static row => row.Type == "IncidentTimeline").ToArray();
        page.Summary = Plural(EventCount(report), "event") + ". Filter from any column header, and choose an event to see everything it recorded. Times are in UTC.";
        // Events the other pages already explain don't need a table of their own, unless someone defined the columns they want.
        var told = new HashSet<EventReportRow>(analysis.Actions.SelectMany(static action => action.Rows)
            .Concat(analysis.SignIns.SelectMany(static item => item.Rows))
            .Concat(analysis.ServiceTickets.SelectMany(static item => item.Rows))
            .Concat(analysis.GroupLookups.SelectMany(static item => item.Rows))
            .Concat(analysis.Lockouts.SelectMany(static item => item.Records))
            .Concat(analysis.Restarts.SelectMany(static item => item.Rows)));
        EventReportPresentationSection[] typed = report.Sections
            // Findings have their own page, and the timeline its own table.
            .Where(section => section.Rows.Count > 0 && section.Name is not ("DetectionFinding" or "IncidentTimeline") && section.Kind != EventReportSectionKind.Generic
                && (section.Kind == EventReportSectionKind.Custom || !section.Rows.All(told.Contains)))
            .Select(static section => EventReportPresentationProjection.Create(section))
            .ToArray();
        if (typed.Length == 0 && timeline.Length == 0) {
            RenderAllEvents(page, events, analysis, names);
            return;
        }
        page.Tabs(tabs => {
            tabs.Id = "event-tabs";
            if (events.Length > 0) {
                tabs.Tab("All events", tab => {
                    tab.Id = "events-all";
                    tab.Badge = Number(events.Length);
                    RenderAllEvents(tab, events, analysis, names);
                });
            }
            if (timeline.Length > 0) {
                tabs.Tab("Timeline", tab => {
                    tab.Id = "events-incidenttimeline";
                    tab.Badge = Number(timeline.Length);
                    RenderIncidentTimeline(tab, timeline);
                });
            }
            foreach (EventReportPresentationSection section in typed) {
                tabs.Tab(section.Section.DisplayName, tab => {
                    tab.Id = "events-" + Slug(section.Section.Name);
                    tab.Badge = Number(section.Rows.Count);
                    RenderTypedEvents(tab, section);
                });
            }
        });
    }

    private static void RenderAllEvents(Content content, EventReportRow[] events, EventReportAnalysis analysis, IReadOnlyDictionary<EventReportIssue, string> names) {
        var issues = new Dictionary<EventReportRow, EventReportIssue>();
        foreach (EventReportIssue issue in analysis.Issues) {
            foreach (EventReportRow row in issue.Rows) {
                issues[row] = issue;
            }
        }
        var activity = new Dictionary<EventReportRow, string>();
        foreach (EventReportActivity item in analysis.Activity) {
            foreach (EventReportRow row in item.Rows) {
                activity[row] = item.Title;
            }
        }
        EventRow[] rows = events
            .OrderByDescending(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated))
            .Select((row, index) => {
                issues.TryGetValue(row, out EventReportIssue? issue);
                return new EventRow(index, row, issue, issue != null ? names[issue] : (activity.TryGetValue(row, out string? title) ? title : row.Type));
            })
            .ToArray();
        ReportDataset<EventRow> dataset = ReportDataset.Create("events", rows, static columns => {
            columns.KeySelector = static row => row.Key;
            columns.Column("time", static row => Utc(row.Source.TimeCreated), static column => column.Label = "Time");
            columns.Column("what", static row => row.What, static column => {
                column.Label = "Part of";
                column.RowHeader = true;
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("computer", static row => Text(row.Source.SourceComputer), static column => column.Label = "Computer");
            columns.Column("level", static row => Level(row.Source), static column => column.Label = "Level");
            columns.Column("eventId", static row => row.Source.EventId.ToString(CultureInfo.InvariantCulture), static column => column.Label = "Event ID");
            columns.Column("provider", static row => Text(row.Source.Provider), static column => column.Label = "Provider");
            columns.Column("message", static row => Text(EventReportPresentationProjection.FormatValue(row.Source.Message)), static column => {
                column.Label = "Message";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("area", static row => row.Issue?.Area, static column => Hide(column, "Area"));
            columns.Column("kind", static row => Kind(row.Issue), static column => Hide(column, "Kind"));
            columns.Column("log", static row => Text(row.Source.SourceLog), static column => Hide(column, "Log"));
            columns.Column("record", static row => row.Source.RecordId?.ToString(CultureInfo.InvariantCulture), static column => Hide(column, "Record ID"));
            columns.Column("collector", static row => Text(row.Source.CollectorComputer), static column => Hide(column, "Collected on"));
            columns.Column("details", static row => Text(Recorded(row.Source)), static column => Hide(column, "Recorded values"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = AllEvents;
            view.Label = "Events";
            view.DrawerStatus = "level";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "All events", static suggested => {
                suggested.Default = true;
                suggested.SortBy("time", SortDirection.Descending);
            });
            if (analysis.Problems.Count > 0) {
                view.SuggestedView("problems", "Problems", static suggested => suggested.Filter("kind", FilterOperator.Equal, "Problem"));
            }
            if (analysis.Changes.Count > 0) {
                view.SuggestedView("changes", "Changes", static suggested => suggested.Filter("kind", FilterOperator.Equal, "Change"));
            }
        });
    }

    private static void RenderTypedEvents(Tab tab, EventReportPresentationSection section) {
        if (!string.IsNullOrWhiteSpace(section.Section.Description)) {
            tab.Text(section.Section.Description, Quiet);
        }
        SectionRow[] rows = section.Rows.Select(static (row, index) => new SectionRow(index, row)).ToArray();
        string id = "evx-" + Slug(section.Section.Name);
        ReportDataset<SectionRow> dataset = ReportDataset.Create(id + "-data", rows, columns => {
            columns.KeySelector = static row => row.Key;
            for (int index = 0; index < section.Columns.Count; index++) {
                EventReportPresentationColumn column = section.Columns[index];
                string columnId = "c" + index.ToString(CultureInfo.InvariantCulture);
                bool dates = rows.All(row => !row.Values.TryGetValue(column.Name, out object? value) || value is null or DateTime or DateTimeOffset);
                void Configure(ReportColumn target) {
                    target.Label = column.DisplayName;
                    target.Hidden = !column.IsPrimary;
                    target.Print = column.IsPrimary;
                    target.Wrap = !dates;
                }
                if (dates) {
                    columns.Column(columnId, row => row.Values.TryGetValue(column.Name, out object? value) ? UtcOrNull(value) : null, Configure);
                } else {
                    columns.Column(columnId, row => row.Values.TryGetValue(column.Name, out object? value)
                        ? Text(EventReportPresentationProjection.FormatValue(value))
                        : null, Configure);
                }
            }
        });
        dataset.PrintRows = PrintedEvents;
        tab.Grid(dataset, view => {
            view.Id = id;
            view.Label = section.Section.DisplayName;
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.Height = GridHeight.UpTo(GridPixels);
        });
    }

    private static void RenderSources(AppPage page, EventReport report, EventReportAnalysis analysis) {
        int failed = FailedSources(report);
        page.Headline(report.Coverage.Count == 0 || IsSupplied(report) ? "The sources weren't recorded"
            : failed == 0 ? report.Coverage.All(static source => source.Succeeded) ? "Every source was read" : "Something may not have been read"
            : FailedText(report),
            headline => headline.Summary = failed > 0 ? "Problems on these computers or in these logs aren't in this report."
                : Incomplete(report) ?? "Nothing was left out because of a failure or a limit.");
        page.Facts(facts => {
            facts.Fact("Period", Period(analysis) ?? "Not limited");
            facts.Fact("Events in this report", Number(EventCount(report)));
            // A detection report counts its findings and their timeline there, which says nothing about the logs.
            if (report.Rows.All(static row => IsEvent(row.Event))) {
                facts.Fact("Events checked", Number(report.EventsScanned));
            }
            facts.Fact("Created", Time(EventAggregationEngine.NormalizeDateTimeUtc(report.GeneratedAt)) + " UTC");
            if (!string.IsNullOrWhiteSpace(report.CompletenessDiagnostic) && !IsSupplied(report)) {
                facts.Fact("Limit", report.CompletenessDiagnostic);
            }
        });
        if (report.Coverage.Count == 0) {
            return;
        }
        KeyValuePair<int, EventReportCoverage>[] sources = report.Coverage
            .OrderBy(static source => source.Succeeded)
            .Select(static (source, index) => new KeyValuePair<int, EventReportCoverage>(index, source)).ToArray();
        ReportDataset<KeyValuePair<int, EventReportCoverage>> dataset = ReportDataset.Create("sources", sources, static columns => {
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("computer", static item => IsRuleNeed(item.Value) || IsUnconfirmed(item.Value) ? "All computers" : Text(item.Value.MachineName) ?? "This computer", static column => {
                column.Label = "Computer";
                column.RowHeader = true;
            });
            columns.Column("log", static item => IsUnconfirmed(item.Value) ? "Everything the rules need" : IsRuleNeed(item.Value) ? RuleNeed(item.Value) : Text(item.Value.LogName), static column => {
                column.Label = "Log or file";
                column.Wrap = true;
            });
            columns.Column("result", static item => item.Value.Succeeded ? ReportCell.Toned("Read", Tone.Success) : IsUnconfirmed(item.Value) ? ReportCell.Toned("Not certain", Tone.Warning) : ReportCell.Toned("Not read", Tone.Danger),
                static column => column.Label = "Result");
            columns.Column("detail", static item => IsRuleNeed(item.Value) ? item.Value.Succeeded ? null : "The rules need this, but it wasn't read" : Text(EventReportPresentationProjection.FormatValue(item.Value.Detail)), static column => {
                column.Label = "Why";
                column.Wrap = true;
                column.MaxLines = 4;
            });
        });
        page.Section("Computers and logs", section => section.Grid(dataset, static view => {
            view.Id = "evx-sources";
            view.Label = "Sources";
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.Height = GridHeight.UpTo(GridPixels);
        }));
    }

    private static string RuleNeed(EventReportCoverage source) {
        string kind = source.Status.Substring(source.Status.IndexOf(' ') + 1);
        return char.ToUpperInvariant(kind[0]) + kind.Substring(1) + ": "
            + (kind == "event type" && Enum.TryParse(source.Detail, out EventType type) && Enum.IsDefined(typeof(EventType), type) ? EventTypeCatalog.GetDefinition(type).DisplayName : source.Detail);
    }

    // The grid falls back to key order, so padded keys keep the order the rows were given in.
    private static string RowKey(int index) => "r" + index.ToString("D8", CultureInfo.InvariantCulture);

    private static DateTimeOffset Utc(DateTime value) => new(EventAggregationEngine.NormalizeDateTimeUtc(value));

    private static DateTimeOffset? UtcOrNull(object? value) => value switch {
        DateTime date => Utc(date),
        DateTimeOffset date => date.ToUniversalTime(),
        _ => null
    };

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static ReportCell? Level(EventReportRow row) => row.LevelValue switch {
        1 => ReportCell.Toned("Critical", Tone.Danger),
        2 => ReportCell.Toned("Error", Tone.Danger),
        3 => ReportCell.Toned("Warning", Tone.Warning),
        _ => string.IsNullOrWhiteSpace(row.Level) ? null : new ReportCell(row.Level)
    };

    // Values a rule normalized are listed again as the event recorded them.
    private static string Recorded(EventReportRow row) =>
        (EventReportTableProjection.FormatDetails(row, separator: "; ") + "; " + EventReportTableProjection.FormatRawDetails(row, separator: "; ")).Trim(' ', ';');

    private static string Kind(EventReportIssue? issue) => issue == null ? "Routine"
        : issue.Kind == EventReportIssueKind.Change ? "Change"
        : "Problem";

    private static void Hide(ReportColumn column, string label) {
        column.Label = label;
        column.Hidden = true;
        // The printed table keeps the columns a reader needs on paper.
        column.Print = false;
    }

    private static string Slug(string value) {
        var result = new StringBuilder(value.Length);
        foreach (char character in value) {
            result.Append(character < 128 && char.IsLetterOrDigit(character) ? char.ToLowerInvariant(character) : '-');
        }
        return result.ToString().Trim('-') is { Length: > 0 } slug ? slug : "section";
    }
}

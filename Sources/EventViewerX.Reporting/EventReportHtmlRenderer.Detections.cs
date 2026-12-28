using System.Globalization;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    private const string DetectionsPage = "detections";
    private const string FindingGrid = "evx-findings";
    private const string TimelineGrid = "evx-timeline";
    private const string Unnamed = "Not recorded";

    /// <summary>One match of a detection rule, with the names the page filters and counts by.</summary>
    private sealed class FindingRow {
        internal FindingRow(int index, EventReportRow source, EventReportIssue issue, string rule, string[] accounts) {
            Key = RowKey(index);
            Source = source;
            Issue = issue;
            Rule = rule;
            Accounts = accounts;
            Techniques = EventIssueCatalog.DetectionTechniques(source).Select(EventIssueCatalog.TechniqueName).ToArray();
        }

        internal string Key { get; }
        internal EventReportRow Source { get; }
        internal EventReportIssue Issue { get; }

        /// <summary>The issue has the highest severity of its findings; a finding can have a lower one.</summary>
        internal EventDetectionSeverity Severity => FindingSeverity(Issue, Source);
        internal string Rule { get; }
        internal string[] Accounts { get; }
        internal string? Account => Accounts.Length == 0 ? null : string.Join(", ", Accounts);
        internal string? Address => EventIssueContext.Field(Source, "Address");
        internal IEnumerable<string> Addresses => (Address ?? string.Empty).Split(new[] { ", " }, StringSplitOptions.RemoveEmptyEntries);
        internal string[] Techniques { get; }
        internal string? Technique => Techniques.Length == 0 ? null : string.Join(", ", Techniques);
    }

    private static EventDetectionSeverity FindingSeverity(EventReportIssue issue, EventReportRow finding) =>
        Enum.TryParse(EventIssueContext.Field(finding, nameof(EventDetectionFinding.Severity)), ignoreCase: true, out EventDetectionSeverity own) ? own : issue.Severity;

    private static bool IsDetection(EventReportIssue issue) => issue.RuleId == EventIssueCatalog.DetectionFinding.Id;

    private static FindingRow[] Findings(EventReportAnalysis analysis, IReadOnlyDictionary<EventReportIssue, string> names) {
        (EventReportIssue Issue, EventReportRow Row)[] rows = analysis.Problems.Where(IsDetection).SelectMany(static issue => issue.Rows.Select(row => (issue, row)))
            .OrderByDescending(static item => RowTime(item.row)).ToArray();
        IReadOnlyDictionary<EventReportRow, string[]> accounts = EventIssueCatalog.DetectionAccounts(rows.Select(static item => item.Row).ToArray());
        return rows.Select((item, index) => new FindingRow(index, item.Row, item.Issue, names[item.Issue], accounts[item.Row])).ToArray();
    }

    private static string FindingsWhere(string column, string value) =>
        DatasetView.ViewTarget(FindingGrid, AllView, target => target.Filter(column, FilterOperator.Equal, value));

    private static string? FindingsOf(FindingRow[] findings, string account) =>
        FindingsWith("account", findings.Where(finding => finding.Accounts.Contains(account, StringComparer.OrdinalIgnoreCase)).Select(static finding => finding.Account));

    // One finding can name several accounts, and the grid keeps them in one cell. A search for "admin" would also list
    // "administrator", so the link names the cells instead. A link holds a thousand of them; without a link is better than a wrong list.
    private static string? FindingsWith(string column, IEnumerable<string?> cells, string? rule = null) {
        object[] values = cells.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToArray<object>();
        return values.Length is 0 or > 1000 ? null : DatasetView.ViewTarget(FindingGrid, AllView, target => {
            target.Filter(column, FilterOperator.In, values);
            if (rule != null) {
                target.Filter("rule", FilterOperator.Equal, rule);
            }
        });
    }

    /// <summary>Which rules matched, when, for whom and where from, then every finding.</summary>
    private static void RenderDetections(AppPage page, EventReportAnalysis analysis, FindingRow[] findings) {
        EventReportIssue[] rules = analysis.Problems.Where(IsDetection).ToArray();
        int severe = findings.Count(static finding => finding.Severity >= EventDetectionSeverity.High);
        string[] accounts = findings.SelectMany(static finding => finding.Accounts).GroupBy(static name => name, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key, StringComparer.OrdinalIgnoreCase).Select(static group => group.Key).ToArray();
        // One rule can have several entries: what it matched, and what it couldn't finish.
        int ruleCount = DistinctRules(findings);
        page.Summary = Plural(findings.Length, "finding") + " from " + Plural(ruleCount, "rule") + ". Start with this one: " + rules[0].Title + ".";
        page.KpiStrip(kpis => {
            kpis.Kpi("High or critical", Number(severe), kpi => {
                kpi.Lead = true;
                kpi.Tone = severe > 0 ? Tone.Danger : Tone.Success;
                kpi.Detail = "of " + Plural(findings.Length, "finding");
                kpi.Target = DatasetView.ViewTarget(FindingGrid, severe > 0 ? "severe" : AllView);
            });
            kpis.Kpi("Rules that matched", Number(DistinctRules(findings.Where(static finding =>
                EventIssueContext.Field(finding.Source, nameof(EventDetectionFinding.Status)) is null or nameof(EventDetectionFindingStatus.Matched)))));
            if (accounts.Length > 0) {
                kpis.Kpi("Accounts involved", Number(accounts.Length));
            }
            kpis.Kpi("Computers", Number(AffectedComputers(rules)));
        });
        page.Tabs(tabs => {
            tabs.Id = "detections-tabs";
            tabs.Label = "Detections";
            tabs.Tab("Rules", tab => {
                tab.Badge = Number(rules.Length);
                tab.BadgeTone = SeverityTone(rules[0].Severity);
                RenderIssueQueue(tab, rules, 12);
                RenderRuleTimes(tab, analysis, rules, findings);
                RenderSideBySide(tab, FindingBreakdowns(findings));
            });
            if (rules.Length > 1 && accounts.Length > 1) {
                tabs.Tab("Accounts", tab => {
                    tab.Badge = Number(accounts.Length);
                    RenderRuleAccounts(tab, rules, findings, accounts);
                });
            }
            tabs.Tab("All findings", tab => {
                tab.Badge = Number(findings.Length);
                RenderFindingGrid(tab, findings, severe > 0);
            });
        });
    }

    private static int DistinctRules(IEnumerable<FindingRow> findings) => findings
        .Select(static finding => EventIssueContext.Field(finding.Source, nameof(EventDetectionFinding.RuleId)) ?? finding.Rule).Distinct(StringComparer.OrdinalIgnoreCase).Count();

    private static List<(string, Action<Content>)> FindingBreakdowns(FindingRow[] findings) {
        var sections = new List<(string, Action<Content>)>();
        (FindingRow Finding, string Account)[] accounts = findings.SelectMany(static finding => finding.Accounts.Select(account => (finding, account))).ToArray();
        if (accounts.Length > 0) {
            sections.Add(("Whose account", section => RenderCounted(section, accounts, static item => item.Account, Tone.Neutral, account => FindingsOf(findings, account),
                static group => Plural(group.Select(static item => item.Finding.Rule).Distinct().Count(), "rule"))));
        }
        (FindingRow Finding, string Address)[] located = findings.SelectMany(static finding => finding.Addresses.Select(address => (finding, address))).ToArray();
        if (located.Length > 0) {
            sections.Add(("From where", section => RenderCounted(section, located, static item => item.Address, Tone.Neutral,
                address => FindingsWith("address", located.Where(item => string.Equals(item.Address, address, StringComparison.OrdinalIgnoreCase)).Select(static item => item.Finding.Address)),
                static group => Plural(group.SelectMany(static item => item.Finding.Accounts).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "account"))));
        }
        (FindingRow Finding, string Technique)[] techniques = findings
            .SelectMany(static finding => finding.Techniques.Select(technique => (finding, technique))).ToArray();
        if (techniques.Length > 0) {
            sections.Add(("ATT&CK techniques", section => RenderCounted(section, techniques, static item => item.Technique, Tone.Neutral,
                technique => FindingsWith("technique", techniques.Where(item => item.Technique == technique).Select(static item => item.Finding.Technique)),
                static group => Plural(group.Select(static item => item.Finding.Rule).Distinct().Count(), "rule"))));
        }
        return sections;
    }

    /// <summary>A row for each rule, so one that matches all day doesn't hide one that matched once.</summary>
    private static void RenderRuleTimes(Content content, EventReportAnalysis analysis, EventReportIssue[] rules, FindingRow[] findings) {
        (DateTime Start, TimeSpan Step, string Label)[] parts = PeriodParts(analysis);
        if (parts.Length < 2) {
            return;
        }
        ILookup<EventReportIssue, FindingRow> byRule = findings.ToLookup(static finding => finding.Issue);
        content.Section("When each rule matched", section => {
            section.CountMatrix(matrix => {
                matrix.Shading = CountShading.Count;
                matrix.Density = Density.Compact;
                foreach ((_, _, string label) in parts) {
                    matrix.Columns.Add(label);
                }
                for (int row = 0; row < Math.Min(MatrixRows, rules.Length); row++) {
                    matrix.Rows.Add(RuleTitle(rules[row]));
                    foreach (IGrouping<int, FindingRow> part in byRule[rules[row]].GroupBy(finding => (int)((RowTime(finding.Source) - parts[0].Start).Ticks / parts[0].Step.Ticks))
                                 .Where(part => part.Key >= 0 && part.Key < parts.Length)) {
                        matrix.Cell(row, part.Key, part.Count(), cell => {
                            cell.Tone = rules[row].Severity >= EventDetectionSeverity.High ? Tone.Danger : Tone.None;
                            cell.Target = FindingsWhere("rule", byRule[rules[row]].First().Rule);
                        });
                    }
                }
            });
            section.Text("Each column covers " + (parts[0].Step.TotalDays == 1 ? "a day" : parts[0].Step.TotalHours == 1 ? "an hour" : Step(parts[0].Step))
                + ", in UTC. Red rows are high or critical rules."
                + (rules.Length > MatrixRows ? " The first " + Number(MatrixRows) + " of " + Number(rules.Length) + " rules are shown." : string.Empty), Quiet);
        });
    }

    // The title counts the findings; next to the counts themselves the name is enough.
    private static string RuleTitle(EventReportIssue issue) => EventIssueContext.Field(issue.Rows[0], nameof(EventDetectionFinding.Title)) ?? issue.Title;

    private static void RenderRuleAccounts(Content content, EventReportIssue[] rules, FindingRow[] findings, string[] accounts) {
        EventReportIssue[] columns = rules.Take(MatrixRows).ToArray();
        string[] shown = accounts.Where(account => findings.Any(finding => Array.IndexOf(columns, finding.Issue) >= 0 && finding.Accounts.Contains(account, StringComparer.OrdinalIgnoreCase)))
            .Take(MatrixRows * 2).ToArray();
        content.Text("Which account set off which rule. Choose a number to list those findings."
            + (accounts.Length > shown.Length ? " The " + Number(shown.Length) + " with the most findings, of " + Number(accounts.Length) + "." : string.Empty), Quiet);
        content.CountMatrix(matrix => {
            matrix.Title = "Findings per account and rule";
            matrix.Shading = CountShading.Count;
            matrix.Density = Density.Compact;
            foreach (EventReportIssue rule in columns) {
                matrix.Columns.Add(RuleTitle(rule));
            }
            for (int row = 0; row < shown.Length; row++) {
                string account = shown[row];
                matrix.Rows.Add(account);
                ILookup<EventReportIssue, FindingRow> own = findings.Where(finding => finding.Accounts.Contains(account, StringComparer.OrdinalIgnoreCase)).ToLookup(static finding => finding.Issue);
                for (int column = 0; column < columns.Length; column++) {
                    int count = own[columns[column]].Count();
                    if (count > 0) {
                        string? target = FindingsWith("account", own[columns[column]].Select(static finding => finding.Account), own[columns[column]].First().Rule);
                        matrix.Cell(row, column, count, cell => {
                            cell.Tone = columns[column].Severity >= EventDetectionSeverity.High ? Tone.Danger : Tone.None;
                            cell.Target = target;
                        });
                    }
                }
            }
        });
    }

    private static void RenderFindingGrid(Content content, FindingRow[] findings, bool severe) {
        static string? Value(FindingRow row, string field) => EventIssueContext.Field(row.Source, field);
        ReportDataset<FindingRow> dataset = ReportDataset.Create("findings", findings, static columns => {
            columns.KeySelector = static row => row.Key;
            columns.Column("time", static row => Utc(row.Source.TimeCreated), static column => column.Label = "Time");
            columns.Column("rule", static row => row.Rule, static column => {
                column.Label = "Rule";
                column.RowHeader = true;
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("severity", static row => ReportCell.Toned(Severity(row.Severity), SeverityTone(row.Severity)), static column => column.Label = "Severity");
            columns.Column("account", static row => row.Account, static column => {
                column.Label = "Account";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("target", static row => Value(row, "Target"), static column => {
                column.Label = "About";
                column.Wrap = true;
                column.MaxLines = 2;
                // Paper is too narrow for every column.
                column.Print = false;
            });
            columns.Column("address", static row => row.Address, static column => {
                column.Label = "From";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("computer", static row => Text(row.Source.SourceComputer), static column => column.Label = "Recorded by");
            columns.Column("evidence", static row => row.Source.Values.TryGetValue("EvidenceCount", out object? count) && count is int number ? number : (int?)null, static column => {
                column.Label = "Events";
                column.Print = false;
            });
            columns.Column("end", static row => row.Source.Values.TryGetValue(nameof(EventDetectionFinding.EndTimeUtc), out object? end) ? UtcOrNull(end) : null, static column => Hide(column, "Last event"));
            columns.Column("why", static row => Value(row, nameof(EventDetectionFinding.Explanation)), static column => Hide(column, "Why it matched"));
            columns.Column("technique", static row => row.Technique, static column => Hide(column, "ATT&CK technique"));
            columns.Column("expected", static row => Value(row, nameof(EventDetectionFinding.FalsePositives)), static column => Hide(column, "Can be expected when"));
            columns.Column("confidence", static row => Value(row, nameof(EventDetectionFinding.Confidence)), static column => Hide(column, "Confidence of 100"));
            columns.Column("status", static row => Value(row, nameof(EventDetectionFinding.Status)), static column => Hide(column, "Result"));
            columns.Column("diagnostic", static row => Value(row, nameof(EventDetectionFinding.CompletenessDiagnostic)), static column => Hide(column, "What is missing"));
            columns.Column("coverageDeclared", static row => Value(row, "CoverageDeclared"), static column => Hide(column, "Coverage checked"));
            columns.Column("coverageComplete", static row => Value(row, "CoverageComplete"), static column => Hide(column, "Coverage complete"));
            columns.Column("missingCoverage", static row => Value(row, "MissingCoverage"), static column => Hide(column, "Not covered"));
            columns.Column("coverageFailures", static row => Value(row, "CoverageFailures"), static column => Hide(column, "Sources that failed"));
            columns.Column("eventId", static row => row.Source.EventId.ToString(CultureInfo.InvariantCulture), static column => Hide(column, "First event's ID"));
            columns.Column("record", static row => row.Source.RecordId?.ToString(CultureInfo.InvariantCulture), static column => Hide(column, "First event's record ID"));
            columns.Column("ruleId", static row => Value(row, nameof(EventDetectionFinding.RuleId)), static column => Hide(column, "Rule ID"));
            columns.Column("pack", static row => string.Join(" ", new[] { Value(row, nameof(EventDetectionFinding.PackId)), Value(row, nameof(EventDetectionFinding.PackVersion)) }.OfType<string>()), static column => Hide(column, "Rule pack"));
            columns.Column("source", static row => string.Join(" ", new[] { Value(row, nameof(EventDetectionFinding.SourceKind)), Value(row, nameof(EventDetectionFinding.SourceId)) }.OfType<string>()), static column => Hide(column, "Rule source"));
            columns.Column("tags", static row => Value(row, nameof(EventDetectionFinding.Tags)), static column => Hide(column, "Tags"));
            columns.Column("identities", static row => Value(row, nameof(EventDetectionFinding.EvidenceIdentities)), static column => Hide(column, "Event identities"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Grid(dataset, view => {
            view.Id = FindingGrid;
            view.Label = "Findings";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "severity";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "All findings", static suggested => {
                suggested.Default = true;
                suggested.SortBy("time", SortDirection.Descending);
            });
            if (severe) {
                view.SuggestedView("severe", "High or critical", static suggested => {
                    suggested.Filter("severity", FilterOperator.In, "High", "Critical");
                    suggested.SortBy("time", SortDirection.Descending);
                });
            }
        });
    }

    private static bool IsTimelineFinding(EventReportRow row) => EventIssueContext.Field(row, nameof(EventTimelineEntry.Kind)) == nameof(EventTimelineEntryKind.Finding);

    /// <summary>What the rules looked at, with the findings in between.</summary>
    private static void RenderIncidentTimeline(Content content, EventReportRow[] entries) {
        KeyValuePair<int, (EventReportRow Row, ILookup<string, string> Names)>[] rows = entries.OrderByDescending(RowTime)
            .Select(static (row, index) => new KeyValuePair<int, (EventReportRow, ILookup<string, string>)>(index, (row, Pivots(row)))).ToArray();
        ReportDataset<KeyValuePair<int, (EventReportRow Row, ILookup<string, string> Names)>> dataset = ReportDataset.Create("timeline", rows, static columns => {
            static string? Name(KeyValuePair<int, (EventReportRow Row, ILookup<string, string> Names)> item, string kind) {
                // An event can name the same account or computer with and without its domain.
                string[] names = item.Value.Names[kind].ToArray();
                return Text(string.Join(", ", names.Length < 2 ? names : names.Where(name => !names.Any(other => other.EndsWith("\\" + name, StringComparison.OrdinalIgnoreCase)
                    || kind == nameof(EventPivotKind.Host) && other.StartsWith(name + ".", StringComparison.OrdinalIgnoreCase)))));
            }
            columns.KeySelector = static item => RowKey(item.Key);
            columns.Column("time", static item => Utc(item.Value.Row.TimeCreated), static column => column.Label = "Time");
            columns.Column("kind", static item => IsObservation(item.Value.Row) ? ReportCell.Toned("Event", Tone.Muted)
                : IsTimelineFinding(item.Value.Row) ? ReportCell.Toned("Finding", Tone.Warning) : ReportCell.Toned(Unnamed, Tone.Muted), static column => column.Label = "Kind");
            columns.Column("what", static item => Text(TimelineTitle(item.Value.Row)), static column => {
                column.Label = "What";
                column.RowHeader = true;
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("who", static item => Name(item, nameof(EventPivotKind.Actor)), static column => column.Label = "By");
            columns.Column("target", static item => Name(item, nameof(EventPivotKind.Target)), static column => {
                column.Label = "About";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("address", static item => Name(item, nameof(EventPivotKind.IpAddress)), static column => column.Label = "Address");
            columns.Column("computer", static item => Name(item, nameof(EventPivotKind.Host)), static column => {
                column.Label = "Computers";
                column.Wrap = true;
                column.MaxLines = 2;
            });
            columns.Column("process", static item => Name(item, nameof(EventPivotKind.Process)), static column => Hide(column, "Process"));
            columns.Column("logon", static item => Name(item, nameof(EventPivotKind.Logon)), static column => Hide(column, "Logon ID"));
            columns.Column("sid", static item => Name(item, nameof(EventPivotKind.Sid)), static column => Hide(column, "SID"));
            columns.Column("rule", static item => EventIssueContext.Field(item.Value.Row, nameof(EventTimelineEntry.RuleId)), static column => Hide(column, "Rule ID"));
            columns.Column("received", static item => item.Value.Row.Values.TryGetValue(nameof(EventTimelineEntry.ReceivedTimeUtc), out object? time) ? UtcOrNull(time) : null, static column => Hide(column, "Received"));
            columns.Column("earliest", static item => item.Value.Row.Values.TryGetValue("ClockEarliestUtc", out object? time) ? UtcOrNull(time) : null, static column => Hide(column, "Earliest possible time"));
            columns.Column("latest", static item => item.Value.Row.Values.TryGetValue("ClockLatestUtc", out object? time) ? UtcOrNull(time) : null, static column => Hide(column, "Latest possible time"));
            columns.Column("clock", static item => EventIssueContext.Field(item.Value.Row, "ClockProvenance"), static column => Hide(column, "How the clock was checked"));
            columns.Column("identity", static item => EventIssueContext.Field(item.Value.Row, nameof(EventTimelineEntry.Identity)), static column => Hide(column, "Event identity"));
        });
        dataset.PrintRows = PrintedEvents;
        content.Text("Times are what each computer recorded. Computers whose clocks differ can appear in the wrong order.", Quiet);
        content.Grid(dataset, view => {
            view.Id = TimelineGrid;
            view.Label = "Timeline";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
            view.OpenOnClick = true;
            view.DrawerStatus = "kind";
            view.Height = GridHeight.UpTo(GridPixels);
            view.SuggestedView(AllView, "Everything", static suggested => {
                suggested.Default = true;
                suggested.SortBy("time", SortDirection.Descending);
            });
            if (entries.Any(IsTimelineFinding)) {
                view.SuggestedView("findings", "Findings only", static suggested => suggested.Filter("kind", FilterOperator.Equal, "Finding"));
            }
        });
    }

    private static readonly System.Text.RegularExpressions.Regex PivotSeparator = new(
        ", (?=(?:" + string.Join("|", Enum.GetNames(typeof(EventPivotKind))) + "):)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    /// <summary>The names a timeline entry recorded as "Kind:value", back under their kinds.</summary>
    private static ILookup<string, string> Pivots(EventReportRow row) => PivotSeparator.Split(EventIssueContext.Field(row, nameof(EventTimelineEntry.Pivots)) ?? string.Empty)
        .Select(static part => (Part: part, Colon: part.IndexOf(':'))).Where(static item => item.Colon > 0 && item.Part.Substring(item.Colon + 1).Trim('-', '\\', ' ').Length > 0)
        .ToLookup(static item => item.Part.Substring(0, item.Colon), static item => item.Part.Substring(item.Colon + 1));

    // "ADUserLogon (4624)" becomes "User logon (4624)" in the words of the event type.
    private static string TimelineTitle(EventReportRow row) {
        string title = EventIssueContext.Field(row, nameof(EventTimelineEntry.Title)) ?? row.Message;
        int end = title.IndexOf(" (", StringComparison.Ordinal);
        return IsObservation(row) && end > 0 && Enum.TryParse(title.Substring(0, end), out EventType type) && Enum.IsDefined(typeof(EventType), type)
            ? EventTypeCatalog.GetDefinition(type).DisplayName + title.Substring(end)
            : title;
    }
}

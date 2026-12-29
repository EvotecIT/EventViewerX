using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

public static partial class EventConsoleViews {
    /// <summary>One event on its own has room for its whole message and every value.</summary>
    internal static IWidget Details(EventReportSection section, EventReportRow row) {
        bool typed = section.Kind != EventReportSectionKind.Generic;
        DashboardFrame frame = Ui.DashboardFrame(typed ? section.DisplayName : "Event " + EventViewText.Number(row.EventId))
            .Fact(EventViewText.Time(row.TimeCreated), row.SourceComputer);
        if (row.LevelValue is 1 or 2) { frame.State(HealthState.Failing, 1, row.LevelValue == 1 ? "critical" : "error"); }
        else if (row.LevelValue == 3) { frame.State(HealthState.Warning, 1, "warning"); }
        else if (row.AuditSucceeded == false) { frame.State(HealthState.Failing, 1, "failed audit"); }

        var values = new KeyValueList();
        if (typed) {
            string[] names = section.Columns.Select(static column => column.Name).ToArray();
            foreach (EventReportColumn column in section.Columns) {
                // A list shows the translated value alone; here the recorded one stands next to it.
                bool translated = names.Contains(column.Name + "Translated");
                if (!row.Values.TryGetValue(column.Name, out object? value) || !translated && EventViewColumns.IsRepeated(column.Name, names) && IsShown(row, column.Name, value)) { continue; }
                Add(values, EventViewColumns.Heading(column.Name) + (translated ? " (as recorded)" : string.Empty), value);
            }
        }
        Add(values, "Event", EventViewText.Number(row.EventId) + (row.RecordId is long record ? " (record " + EventViewText.Number(record) + ")" : string.Empty));
        Add(values, "Provider", row.Provider);
        Add(values, "Log", row.SourceLog);
        if (!SameComputer(row.CollectorComputer, row.SourceComputer)) { Add(values, "Read from", row.CollectorComputer); }
        frame.Section(typed ? "Details" : "Source", content => content.Add(values), static part => part.FullWidth = true);

        string[] message = EventViewText.Lines(row.Message);
        if (message.Length > 0 && !typed) {
            frame.Section("Message", content => {
                content.Add(TextBlock.Plain(string.Join("\n", message)));
            }, static part => part.FullWidth = true);
        }
        if (!typed) {
            var data = new KeyValueList();
            foreach (KeyValuePair<string, object?> item in row.Values.Where(static item => !EventReportRow.IsCommonFieldName(item.Key))) { Add(data, item.Key, item.Value); }
            if (data.Items.Count > 0) { frame.Section("Data", content => content.Add(data), static part => part.FullWidth = true); }
        }
        // The details of a typed record are complete, and Format-List alone shows fewer of them.
        return frame.FooterHint(typed ? FrameHint.None : FrameHint.EveryProperty);
    }

    /// <summary>Builds everything an analyst needs to judge one finding.</summary>
    /// <param name="finding">Finding to show.</param>
    /// <returns>The view.</returns>
    public static IWidget Finding(EventDetectionFinding finding) => Finding(finding, 10);

    internal static IWidget Finding(EventDetectionFinding finding, int evidence) {
        if (finding == null) { throw new ArgumentNullException(nameof(finding)); }
        DashboardFrame frame = Ui.DashboardFrame(finding.Title).Fact(EventViewText.Period(finding.StartTimeUtc, finding.EndTimeUtc));
        HealthState state = finding.Status != EventDetectionFindingStatus.Matched ? HealthState.Unknown : finding.Severity switch {
            EventDetectionSeverity.Critical => HealthState.Critical,
            EventDetectionSeverity.High => HealthState.Failing,
            EventDetectionSeverity.Medium => HealthState.Warning,
            _ => HealthState.NotEvaluated
        };
        frame.State(state, 1, finding.Status != EventDetectionFindingStatus.Matched ? "not evaluated completely" : finding.Severity.ToString().ToLowerInvariant());
        frame.Section("Why", content => {
            content.Add(TextBlock.Plain(string.Join("\n", EventViewText.Lines(finding.Explanation))));
            if (finding.CompletenessDiagnostic != null) { content.Add(TextBlock.Plain(EventViewText.OneLine(finding.CompletenessDiagnostic), ThemeToken.Muted)); }
        }, static part => part.FullWidth = true);

        var values = new KeyValueList();
        foreach (KeyValuePair<string, string> entity in finding.Entities) { Add(values, EventViewColumns.Heading(entity.Key), entity.Value); }
        if (finding.Entities.Count == 0) { Add(values, "Involved", EventViewFindings.Involved(finding)); }
        Add(values, "Confidence", EventViewText.Number(finding.Confidence) + "%");
        Add(values, "Rule", finding.RuleId + " " + finding.RuleVersion);
        Add(values, "ATT&CK", EventViewFindings.Techniques(finding));
        frame.Section("Details", content => content.Add(values), static part => part.FullWidth = true);

        if (finding.Evidence.Count > 0) {
            frame.Section("Evidence", content => {
                Table table = NewTable();
                table.Column(TimeColumn());
                table.Column(new TableColumn("Id") { Priority = 90, MinWidth = 5, Alignment = HorizontalAlignment.Right });
                table.Column(new TableColumn("Event") { Priority = 80, MinWidth = 16, Flexible = true, MaxLines = 1 });
                table.Column(ComputerColumn());
                foreach (EventObservation item in finding.Evidence.Take(evidence)) {
                    table.Row(new TableCell(EventViewText.Time(item.EventTimeUtc)), new TableCell(EventViewText.Number(item.EventId)),
                        EventViewText.Cell(item.TypeName.Length > 0 ? EventViewText.Words(item.TypeName) : EventViewText.Provider(item.ProviderName)), EventViewText.Cell(item.SourceComputer));
                }
                content.Add(table);
                if (finding.Evidence.Count > evidence) { content.Add(TextBlock.Plain("+" + DisplayText.Count(finding.Evidence.Count - evidence, "more event"), ThemeToken.Muted)); }
            }, static part => part.FullWidth = true);
        }
        if (finding.FalsePositives.Count > 0) {
            frame.Section("May be harmless when", content => {
                foreach (string reason in finding.FalsePositives) { content.Add(TextBlock.Plain(EventViewText.OneLine(reason), ThemeToken.Muted)); }
            }, static part => part.FullWidth = true);
        }
        Notes(frame, Gaps(finding.Coverage));
        return frame.FooterHint(FrameHint.EveryProperty);
    }

    /// <summary>Whether the view already shows this value. A crash can be recorded long after it happened, and a custom field can have any name.</summary>
    private static bool IsShown(EventReportRow row, string name, object? value) => name switch {
        "Message" => string.Equals(EventViewText.FullValue(value), EventViewText.FullValue(row.Message), StringComparison.Ordinal),
        "Computer" => SameComputer(EventViewText.FullValue(value), row.SourceComputer),
        "When" or "ActionTimestampUtc" => value is DateTime time && EventViewText.Time(time) == EventViewText.Time(row.TimeCreated),
        // The same moment as ActionTimestampUtc, written as text.
        "ActionTimestampIso" => row.Values.TryGetValue("ActionTimestampUtc", out object? action) && action != null,
        _ => true
    };

    /// <summary>A computer read by its short name is the one that reports its full name.</summary>
    internal static bool SameComputer(string? first, string? second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase) ||
        (first?.IndexOf('.') < 0 || second?.IndexOf('.') < 0) && string.Equals(EventViewText.ShortName(first), EventViewText.ShortName(second), StringComparison.OrdinalIgnoreCase);

    private static void Add(KeyValueList values, string name, object? value) {
        string text = EventViewText.FullValue(value);
        if (text.IndexOf('\n') >= 0 || EventViewText.Value(text).Length > 0) { values.Add(EventViewText.OneLine(name), Markup.Escape(text)); }
    }
}

using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

public static partial class EventConsoleViews {
    /// <summary>Builds one frame for detection findings, worst first. Many findings are listed by rule.</summary>
    /// <param name="findings">Findings to show.</param>
    /// <param name="coverage">What the rules could read, to explain an incomplete result.</param>
    /// <param name="more">How to get all findings when they are listed by rule.</param>
    /// <returns>The view.</returns>
    public static IWidget Findings(IReadOnlyList<EventDetectionFinding> findings, EventDetectionCoverage? coverage = null, string? more = null) {
        if (findings == null) { throw new ArgumentNullException(nameof(findings)); }
        var summary = new FindingSummary();
        foreach (EventDetectionFinding finding in findings) { summary.Add(finding); }
        DashboardFrame frame = summary.Build();
        EventDetectionFinding[] matched = findings.Where(static finding => finding.Status == EventDetectionFindingStatus.Matched)
            .OrderByDescending(static finding => finding.Severity).ThenByDescending(static finding => finding.StartTimeUtc).ToArray();
        if (matched.Length > 0 && matched.Length <= EventViewFindings.ListLimit) {
            frame.Section("Findings", content => content.Add(FindingRows(matched)), static section => section.FullWidth = true);
        }
        if (matched.Length > EventViewFindings.ListLimit && more != null) {
            frame.Section("Findings", content => content.Add(TextBlock.Plain(Count(matched.Length, "finding") + ", " + more, ThemeToken.Muted)), static section => section.FullWidth = true);
        }
        if (coverage is { IsComplete: false }) {
            frame.State(HealthState.Warning, 1, "incomplete");
            Notes(frame, Gaps(coverage));
        }
        return frame.FooterHint(matched.Length > EventViewFindings.ListLimit ? FrameHint.EveryRow : FrameHint.EveryProperty);
    }

    /// <summary>Builds rows alone, for findings that are still arriving.</summary>
    /// <param name="findings">Findings to list, in this order.</param>
    /// <returns>The table.</returns>
    public static Table FindingRows(IEnumerable<EventDetectionFinding> findings) {
        if (findings == null) { throw new ArgumentNullException(nameof(findings)); }
        Table table = EventViewFindings.NewTable();
        table.Column(new TableColumn("Severity") { Priority = 100, MinWidth = 10 });
        table.Column(new TableColumn("Finding") { IsKey = true, Priority = 95, MinWidth = 20, Flexible = true });
        table.Column(new TableColumn("Involved") { Priority = 85, MinWidth = 14, MaxWidth = 48 });
        table.Column(new TableColumn("Events") { Priority = 60, MinWidth = 6, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Started") { Priority = 80, MinWidth = 19 });
        table.Column(new TableColumn("Computer") { Priority = 70, MinWidth = 8, MaxWidth = 30 });
        table.Column(new TableColumn("ATT&CK") { Priority = 40, MinWidth = 9, MaxWidth = 24 });
        foreach (EventDetectionFinding finding in findings) {
            table.Row(
                finding.Status == EventDetectionFindingStatus.Matched ? EventViewFindings.Severity(finding.Severity) : EventViewText.Muted("incomplete"),
                EventViewText.Cell(finding.Title),
                EventViewText.Cell(string.Join(", ", finding.Entities.Where(static item => !EventViewFindings.IsComputer(item.Key))
                    .Select(static item => EventViewText.Value(item.Value)).Where(static text => text.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))),
                new TableCell(finding.Evidence.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)),
                new TableCell(EventViewText.Time(finding.StartTimeUtc)),
                EventViewText.Cell(string.Join(", ", finding.Evidence.Select(static item => item.SourceComputer).Distinct(StringComparer.OrdinalIgnoreCase).Take(3))),
                EventViewText.Cell(EventViewFindings.Techniques(finding)));
        }
        return table;
    }
}

internal static class EventViewFindings {
    /// <summary>Up to this many findings are listed one by one; more are listed by rule.</summary>
    internal const int ListLimit = 25;

    internal static bool IsComputer(string entity) => entity.IndexOf("computer", StringComparison.OrdinalIgnoreCase) >= 0 ||
        entity.Equals("host", StringComparison.OrdinalIgnoreCase);

    internal static TableCell Severity(EventDetectionSeverity severity) => severity switch {
        EventDetectionSeverity.Critical => TableCell.ForSeverity(ConsoleMonster.Styling.Severity.Critical),
        EventDetectionSeverity.High => TableCell.ForSeverity(ConsoleMonster.Styling.Severity.High),
        EventDetectionSeverity.Medium => TableCell.ForSeverity(ConsoleMonster.Styling.Severity.Medium),
        EventDetectionSeverity.Low => TableCell.ForSeverity(ConsoleMonster.Styling.Severity.Low),
        _ => TableCell.ForSeverity(ConsoleMonster.Styling.Severity.Info)
    };

    /// <summary>Technique numbers from tags such as attack.t1110.003.</summary>
    internal static string Techniques(EventDetectionFinding finding) => string.Join(", ", finding.Tags
        .Where(static tag => tag.StartsWith("attack.t", StringComparison.OrdinalIgnoreCase) && tag.Length > 8 && char.IsDigit(tag[8]))
        .Select(static tag => tag.Substring(7).ToUpperInvariant())
        .Distinct(StringComparer.Ordinal));

    internal static Table NewTable() => new() { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 50, ShowCardCount = false };
}

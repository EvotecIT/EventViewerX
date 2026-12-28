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
        summary.Add(coverage);
        EventDetectionFinding[] matched = findings.Where(static finding => finding.Status == EventDetectionFindingStatus.Matched)
            .OrderByDescending(static finding => finding.Severity).ThenByDescending(static finding => finding.StartTimeUtc).ToArray();
        IReadOnlyList<(EventDetectionFinding Newest, int Count)> shown = matched.Length <= EventViewFindings.ListLimit
            ? matched.Select(static finding => (finding, 1)).ToArray() : EventViewFindings.MostSerious(matched);
        int left = matched.Length - shown.Sum(static item => item.Count);
        string? note = left == 0 ? null : "+" + Count(left, "more finding") + (more == null ? string.Empty : ", " + more);
        DashboardFrame frame = summary.Start(shown.Count == 0 ? null : FindingRows(shown), note);
        return summary.Complete(frame).FooterHint(matched.Length > EventViewFindings.ListLimit ? FrameHint.EveryRow : FrameHint.EveryProperty);
    }

    /// <summary>Builds rows alone, for findings that are still arriving.</summary>
    /// <param name="findings">Findings to list, in this order.</param>
    /// <returns>The table.</returns>
    public static Table FindingRows(IEnumerable<EventDetectionFinding> findings) {
        if (findings == null) { throw new ArgumentNullException(nameof(findings)); }
        return FindingRows(findings.Select(static finding => (finding, 1)).ToArray());
    }

    private static Table FindingRows(IReadOnlyList<(EventDetectionFinding Newest, int Count)> findings) {
        bool counts = findings.Any(static item => item.Count > 1);
        Table table = EventViewFindings.NewTable();
        table.Column(new TableColumn("Severity") { Priority = 100, MinWidth = 10 });
        table.Column(new TableColumn("Finding") { IsKey = true, Priority = 95, MinWidth = 20, Flexible = true });
        table.Column(new TableColumn("Involved") { Priority = 85, MinWidth = 26, MaxWidth = 48 });
        if (counts) { table.Column(new TableColumn("Findings") { Priority = 90, MinWidth = 8, Alignment = HorizontalAlignment.Right }); }
        else { table.Column(new TableColumn("Events") { Priority = 60, MinWidth = 6, Alignment = HorizontalAlignment.Right }); }
        table.Column(new TableColumn(counts ? "Newest" : "Started") { Priority = 80, MinWidth = 19 });
        table.Column(new TableColumn("Computer") { Priority = 70, MinWidth = 8, MaxWidth = 30 });
        table.Column(new TableColumn("ATT&CK") { Priority = 40, MinWidth = 9, MaxWidth = 24 });
        foreach ((EventDetectionFinding finding, int count) in findings) {
            table.Row(
                finding.Status == EventDetectionFindingStatus.Matched ? EventViewFindings.Severity(finding.Severity) : EventViewText.Muted("incomplete"),
                EventViewText.Cell(finding.Title),
                EventViewText.Cell(EventViewFindings.Involved(finding)),
                new TableCell((counts ? count : finding.Evidence.Count).ToString("N0", System.Globalization.CultureInfo.CurrentCulture)),
                new TableCell(EventViewText.Time(finding.StartTimeUtc)),
                EventViewText.Cell(EventViewFindings.Computers(finding)),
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

    /// <summary>What the rule grouped by. A rule for a single event groups by nothing, so its event has to tell what was affected and by whom.</summary>
    internal static string Involved(EventDetectionFinding finding) {
        string entities = string.Join(", ", finding.Entities.Where(static item => !IsComputer(item.Key))
            .Select(static item => EventViewText.Value(item.Value)).Where(static text => text.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase));
        if (entities.Length > 0 || finding.Evidence.Count == 0) { return entities; }
        IReadOnlyDictionary<string, object?> fields = finding.Evidence[0].Fields;
        string Read(string name) => fields.TryGetValue(name, out object? value) ? EventViewText.Value(value) : string.Empty;
        string who = Read("Who");
        if (who.Length == 0) {
            string domain = Read("SubjectDomainName");
            who = Read("SubjectUserName");
            if (who.Length > 0 && domain.Length > 0) { who = domain + "\\" + who; }
        }
        string target = EventViewColumns.Targets.Select(Read).FirstOrDefault(text => text.Length > 0 && !text.Equals(who, StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
        target = EventViewText.ObjectName(target);
        return target.Length == 0 ? who : who.Length == 0 ? target : target + ", by " + who;
    }

    internal static string Computers(EventDetectionFinding finding) => string.Join(", ", finding.Evidence.Select(static item => EventViewText.ShortName(item.SourceComputer))
        .Distinct(StringComparer.OrdinalIgnoreCase).Take(3));

    internal static TableCell Severity(EventDetectionSeverity severity) => severity switch {
        EventDetectionSeverity.Critical => TableCell.ForStatus(StatusKind.Fail, "Critical"),
        EventDetectionSeverity.High => TableCell.ForStatus(StatusKind.Fail, "High"),
        EventDetectionSeverity.Medium => TableCell.ForStatus(StatusKind.Warn, "Medium"),
        EventDetectionSeverity.Low => EventViewText.Muted("Low"),
        _ => EventViewText.Muted("Info")
    };

    /// <summary>Findings of one rule about the same account or object take one row with their number, and a rule takes three rows at most.</summary>
    /// <remarks>Among equally severe rules the rare ones come first, because they say more than a rule that matches all day.</remarks>
    internal static IReadOnlyList<(EventDetectionFinding Newest, int Count)> MostSerious(IReadOnlyList<EventDetectionFinding> worstFirst) {
        EventDetectionFinding[] serious = worstFirst.Where(static finding => FindingSummary.Weight(finding.Severity) != EventWeight.Other).ToArray();
        return (serious.Length > 0 ? serious : worstFirst).GroupBy(static finding => finding.RuleId, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(static rule => rule.Max(static finding => finding.Severity)).ThenBy(static rule => rule.Count())
            .SelectMany(static rule => rule.GroupBy(Involved, StringComparer.OrdinalIgnoreCase).OrderByDescending(static same => same.Count()).Take(3))
            .Take(15).Select(static same => (same.First(), same.Count())).ToArray();
    }

    /// <summary>Tactic names from tags such as attack.credential-access.</summary>
    internal static IEnumerable<string> Tactics(EventDetectionFinding finding) => finding.Tags
        .Where(static tag => tag.StartsWith("attack.", StringComparison.OrdinalIgnoreCase) && tag.Length > 7 && tag.Skip(7).All(static letter => char.IsLetter(letter) || letter is '-' or '_'))
        .Select(static tag => char.ToUpperInvariant(tag[7]) + tag.Substring(8).Replace('-', ' ').Replace('_', ' ').ToLowerInvariant())
        .Distinct(StringComparer.OrdinalIgnoreCase);

    /// <summary>Technique numbers from tags such as attack.t1110.003.</summary>
    internal static string Techniques(EventDetectionFinding finding) => string.Join(", ", finding.Tags
        .Where(static tag => tag.StartsWith("attack.t", StringComparison.OrdinalIgnoreCase) && tag.Length > 8 && char.IsDigit(tag[8]))
        .Select(static tag => tag.Substring(7).ToUpperInvariant())
        .Distinct(StringComparer.Ordinal));

    internal static Table NewTable() => new() { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 50, ShowCardCount = false };
}

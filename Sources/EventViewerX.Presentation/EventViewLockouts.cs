using System.Globalization;
using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Glyphs;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

public static partial class EventConsoleViews {
    /// <summary>Builds one row for each locked-out account: how often, where the wrong passwords come from, and whether it was unlocked.</summary>
    /// <param name="lockouts">Lockouts from the analysis of a report.</param>
    /// <param name="more">Text after the number of accounts that do not fit, such as how to get all of them.</param>
    /// <returns>The view.</returns>
    internal static IWidget Lockouts(IReadOnlyList<EventReportLockout> lockouts, string? more = null) {
        if (lockouts == null) { throw new ArgumentNullException(nameof(lockouts)); }
        int locked = lockouts.Count(static item => !item.UnlockedAfter);
        DashboardFrame frame = Ui.DashboardFrame("Account lockouts").Fact(Count(lockouts.Count, "account")).Fact(Count(lockouts.Sum(static item => item.Lockouts.Count), "lockout"));
        if (locked > 0) { frame.State(HealthState.Warning, locked, "without an unlock"); }
        Table table = NewTable();
        table.Column(new TableColumn("Account") { IsKey = true, Priority = 100, MinWidth = 12, MaxWidth = 40, MaxLines = 1 });
        table.Column(new TableColumn("Lockouts") { Priority = 90, MinWidth = 8, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Failed sign-ins") { Priority = 70, MinWidth = 15, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Wrong passwords from") { Priority = 95, MinWidth = 20, Flexible = true, MaxLines = 2 });
        DateTime[] times = lockouts.SelectMany(static item => item.Failures.Concat(item.Lockouts).Concat(item.Unlocks)).Select(static row => row.TimeCreated.ToUniversalTime()).ToArray();
        DateTime first = times.DefaultIfEmpty().Min(), last = times.DefaultIfEmpty().Max();
        bool strips = last - first > TimeSpan.FromMinutes(1);
        if (strips) { table.Column(new TableColumn("Over time") { Priority = 75, MinWidth = StripParts, Presenter = new EventStrip.Presenter() }); }
        table.Column(new TableColumn("Last lockout") { Priority = 85, MinWidth = 19 });
        table.Column(new TableColumn("Recorded on") { Priority = 40, MinWidth = 11, MaxWidth = 30 });
        // A lockout can also end by itself, which leaves no event.
        table.Column(new TableColumn("Unlock") { Priority = 60, MinWidth = 10 });
        foreach (EventReportLockout item in lockouts.Take(RowLimit)) {
            var cells = new List<TableCell> { EventViewText.Cell(item.Account), new TableCell(item.Lockouts.Count.ToString("N0", CultureInfo.CurrentCulture)),
                new TableCell(item.Failures.Count.ToString("N0", CultureInfo.CurrentCulture)), EventViewText.Cell(Origins(item.Sources)) };
            if (strips) { cells.Add(TableCell.FromValue(LockoutStrip(item, first, last))); }
            cells.Add(new TableCell(EventViewText.Time(item.LastLockoutUtc)));
            cells.Add(EventViewText.Cell(string.Join(", ", item.RecordedOn(item.Lockouts[item.Lockouts.Count - 1]).Select(EventViewText.ShortName))));
            cells.Add(item.UnlockedAfter ? TableCell.ForStatus(StatusKind.Pass, "unlocked") : EventViewText.Muted("not seen"));
            table.Row(cells.ToArray());
        }
        if (strips) {
            frame.Legend.Add(HealthState.Failing, "locked out");
            frame.Legend.Add(HealthState.Healthy, "unlocked");
            frame.Legend.Add("▄", "failed sign-ins");
        }
        return Rows(frame, "Accounts", table, lockouts.Count - RowLimit, more);
    }

    /// <summary>Failed sign-ins as bars, with the lockouts and unlocks between them.</summary>
    private static EventStrip LockoutStrip(EventReportLockout item, DateTime first, DateTime last) {
        var failures = new EventActivity(500);
        foreach (EventReportRow row in item.Failures) { failures.Add(row.TimeCreated); }
        EventStrip strip = EventStrip.Bars(failures.Totals(first, last, StripParts), ThemeToken.Warn);
        // The last one in a part tells how it ended.
        foreach ((EventReportRow row, bool locked) in item.Lockouts.Select(static row => (row, true)).Concat(item.Unlocks.Select(static row => (row, false)))
                     .OrderBy(static mark => mark.row.TimeCreated.ToUniversalTime())) {
            strip.Mark((int)Math.Min(StripParts - 1, (row.TimeCreated.ToUniversalTime() - first).Ticks * StripParts / (last - first).Ticks),
                locked ? ThemeToken.Fail : ThemeToken.Pass, locked ? Glyph.Cross : Glyph.Check);
        }
        return strip;
    }

    private static string Origins(IReadOnlyList<string> sources) => sources.Count == 0 ? "not recorded"
        : string.Join(", ", sources.Take(4).Select(EventViewText.ShortName)) + (sources.Count > 4 ? " and " + Count(sources.Count - 4, "other") : string.Empty);
}

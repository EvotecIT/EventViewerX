using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>Readable console views for events, typed records and detection findings.</summary>
public static partial class EventConsoleViews {
    /// <summary>Most rows that a view lists before it counts the rest.</summary>
    internal const int RowLimit = 25;
    internal const int StripParts = 24;

    /// <summary>Builds one frame per event type: what stands out, then the events.</summary>
    /// <param name="report">Report to show.</param>
    /// <param name="hint">Hint below the rows that says how to see all of them.</param>
    /// <param name="more">Text after the number of rows that do not fit, such as how to get all of them.</param>
    /// <returns>The view.</returns>
    public static IWidget Report(EventReport report, FrameHint hint = FrameHint.None, string? more = null) {
        if (report == null) { throw new ArgumentNullException(nameof(report)); }
        var frames = new Rows { Gap = 1 };
        var sections = new List<EventReportSection>();
        bool answered = false;
        // Together with failed sign-ins, lockouts tell where the wrong passwords come from. That is the answer, so it comes first.
        if (report.Rows.Any(static row => row.EventId == 4740) && report.Rows.Any(static row => row.EventId != 4740)) {
            IReadOnlyList<EventReportLockout> lockouts = EventReportAnalyzer.Analyze(report).Lockouts;
            if (lockouts.Any(static item => item.Failures.Count > 0 || item.Unlocks.Count > 0)) {
                frames.Add(Lockouts(lockouts, more));
                answered = true;
            }
        }
        foreach (EventReportSection section in report.Sections.Where(static section => section.Rows.Count > 0)) {
            sections.Add(section);
        }
        if (sections.Count > 2 && !answered) { frames.Add(Overview(sections)); }
        foreach (EventReportSection section in sections) { frames.Add(Section(section, hint, more)); }
        return report.Rows.Count == 0 ? TextBlock.Plain("No events found.", ThemeToken.Muted) : frames;
    }

    /// <summary>Builds one frame per event type from events or typed records.</summary>
    /// <param name="records">Events or typed records.</param>
    /// <param name="hint">Hint below the rows that says how to see all of them.</param>
    /// <returns>The view.</returns>
    public static IWidget Events(IEnumerable<object> records, FrameHint hint = FrameHint.EveryRow) => Report(EventReportEngine.Create(records), hint);

    /// <summary>Builds rows alone, with columns that depend on the event type only, for a result that is still arriving.</summary>
    /// <param name="section">Report section to show.</param>
    /// <returns>The table.</returns>
    public static Table EventRows(EventReportSection section) {
        if (section == null) { throw new ArgumentNullException(nameof(section)); }
        return section.Kind == EventReportSectionKind.Generic
            ? GenericRows(Single(section.Rows), computers: true)
            : TypedRows(Single(section.Rows), ColumnsOf(section).Columns, computers: true);
    }

    /// <summary>A result with several event types starts with what is in it and when each of them happened.</summary>
    private static IWidget Overview(IReadOnlyList<EventReportSection> sections) {
        var period = new EventActivity();
        foreach (EventReportRow row in sections.SelectMany(static section => section.Rows)) { period.Add(row.TimeCreated, EventSummary.Weight(row)); }
        DateTime first = period.First!.Value, last = period.Last!.Value;
        bool strips = period.HasPeriod;
        long serious = period.Total(EventWeight.Serious), warnings = period.Total(EventWeight.Warning);
        DashboardFrame frame = Ui.DashboardFrame("Overview").Fact(DisplayText.Count(sections.Sum(static section => (long)section.Rows.Count), "event"))
            .Fact(DisplayText.Count(sections.Count, "event type")).Fact(EventViewText.Period(first, last));
        if (serious > 0) { frame.State(HealthState.Failing, serious, "errors and failed"); }
        if (warnings > 0) { frame.State(HealthState.Warning, warnings, warnings == 1 ? "warning" : "warnings"); }
        Table table = NewTable();
        table.Column(new TableColumn("Event type") { IsKey = true, Priority = 100, MinWidth = 20 });
        table.Column(new TableColumn("Events") { Priority = 95, MinWidth = 6, Alignment = HorizontalAlignment.Right });
        if (strips) { table.Column(new TableColumn("Over time") { Priority = 80, MinWidth = StripParts, Presenter = new EventStrip.Presenter() }); }
        table.Column(new TableColumn("Newest") { Priority = 85, MinWidth = 19 });
        table.Column(new TableColumn("Computers") { Priority = 60, MinWidth = 9, MaxWidth = 36, MaxLines = 1 });
        foreach (EventReportSection section in sections) {
            var activity = new EventActivity(500);
            foreach (EventReportRow row in section.Rows) { activity.Add(row.TimeCreated, EventSummary.Weight(row)); }
            EventWeight weight = activity.Total(EventWeight.Serious) > 0 ? EventWeight.Serious : activity.Total(EventWeight.Warning) > 0 ? EventWeight.Warning : EventWeight.Other;
            var cells = new List<TableCell> {
                weight == EventWeight.Serious ? TableCell.ForStatus(StatusKind.Fail, section.DisplayName)
                    : weight == EventWeight.Warning ? TableCell.ForStatus(StatusKind.Warn, section.DisplayName) : EventViewText.Cell(section.DisplayName),
                new(section.Rows.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture))
            };
            if (strips) { cells.Add(TableCell.FromValue(EventStrip.Bars(activity.Totals(first, last, StripParts), EventTimeline.Role(weight)))); }
            cells.Add(new TableCell(EventViewText.Time(section.Rows.Max(static row => row.TimeCreated.ToUniversalTime()))));
            string[] computers = EventViewText.ShortNames(section.Rows.Select(static row => row.SourceComputer));
            cells.Add(EventViewText.Cell(string.Join(", ", computers.Take(4)) + (computers.Length > 4 ? " and " + Count(computers.Length - 4, "other") : string.Empty)));
            table.Row(cells.ToArray());
        }
        return Rows(frame, "Event types", table, 0, null);
    }

    internal static EventViewColumns ColumnsOf(EventReportSection section) => section.Kind == EventReportSectionKind.Generic
        ? EventViewColumns.For(Array.Empty<string>())
        : EventViewColumns.For(section.Columns.Select(static column => column.Name));

    /// <summary>What the first rows of a list are. A query can also return the oldest events first.</summary>
    private static string Order(IReadOnlyList<EventReportRow> rows) {
        bool newest = true, oldest = true;
        for (int index = 1; index < rows.Count; index++) {
            newest &= rows[index].TimeCreated.ToUniversalTime() <= rows[index - 1].TimeCreated.ToUniversalTime();
            oldest &= rows[index].TimeCreated.ToUniversalTime() >= rows[index - 1].TimeCreated.ToUniversalTime();
        }
        return newest ? "Newest events" : oldest ? "Oldest events" : "Events";
    }

    private static IWidget Section(EventReportSection section, FrameHint hint, string? more) {
        if (section.Rows.Count == 1) { return Details(section, section.Rows[0]); }
        var summary = new EventSummary();
        summary.Add(section);
        // The header names the only computer already.
        bool computers = section.Rows.Select(static row => row.SourceComputer).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any();
        bool generic = section.Kind == EventReportSectionKind.Generic;
        IReadOnlyList<EventViewColumn> columns = generic ? Array.Empty<EventViewColumn>() : Telling(ColumnsOf(section), section.Rows);
        List<Repeated> shown = Repeats(section.Rows, generic ? GenericKey : row => TypedKey(row, columns));
        int left = section.Rows.Count - shown.Sum(static item => item.Count);
        Table table = generic ? GenericRows(shown, computers) : TypedRows(shown, columns, computers);
        DashboardFrame frame = summary.Build();
        if (generic && left > 0) { AddProblems(frame, section.Rows); }
        return Rows(frame, left > 0 ? Order(section.Rows) : "Events", table, left, more).FooterHint(left > 0 ? hint : FrameHint.None);
    }

    /// <summary>Errors and warnings by kind, worst first. In a long log they would drown among the events that say nothing is wrong.</summary>
    private static void AddProblems(DashboardFrame frame, IReadOnlyList<EventReportRow> rows) {
        const int limit = 10;
        var kinds = rows.Where(static row => EventSummary.Weight(row) != EventWeight.Other)
            .GroupBy(static row => (row.EventId, row.Provider, Weight: EventSummary.Weight(row)))
            .OrderBy(static kind => kind.Key.Weight).ThenByDescending(static kind => kind.Count()).ToArray();
        if (kinds.Length == 0) { return; }
        DateTime first = rows.Min(static row => row.TimeCreated.ToUniversalTime()), last = rows.Max(static row => row.TimeCreated.ToUniversalTime());
        Table table = NewTable();
        table.Column(new TableColumn("Level") { Priority = 100, MinWidth = 11 });
        table.Column(new TableColumn("Id") { Priority = 90, MinWidth = 5, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Provider") { Priority = 60, MinWidth = 12, MaxWidth = 28, MaxLines = 1 });
        table.Column(new TableColumn("Newest message") { IsKey = true, Priority = 95, MinWidth = 24, Flexible = true, MaxLines = 2 });
        table.Column(new TableColumn("Events") { Priority = 85, MinWidth = 6, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Over time") { Priority = 50, MinWidth = StripParts, Presenter = new EventStrip.Presenter() });
        table.Column(new TableColumn("Last") { Priority = 70, MinWidth = 19 });
        foreach (var kind in kinds.Take(limit)) {
            EventReportRow newest = kind.OrderByDescending(static row => row.TimeCreated.ToUniversalTime()).First();
            var activity = new EventActivity(500);
            foreach (EventReportRow row in kind) { activity.Add(row.TimeCreated); }
            table.Row(EventViewText.Level(newest.LevelValue, newest.Level, newest.AuditSucceeded == false), new TableCell(EventViewText.Number(newest.EventId)),
                EventViewText.Cell(EventViewText.Provider(newest.Provider)), EventViewText.Cell(Description(newest)),
                new TableCell(kind.Count().ToString("N0", System.Globalization.CultureInfo.CurrentCulture)),
                TableCell.FromValue(EventStrip.Bars(activity.Totals(first, last, StripParts), EventTimeline.Role(kind.Key.Weight))),
                new TableCell(EventViewText.Time(newest.TimeCreated)));
        }
        frame.Section("Errors and warnings", content => {
            content.Add(table);
            if (kinds.Length > limit) { content.Add(TextBlock.Plain("+" + DisplayText.Count(kinds.Length - limit, "other kind"), ThemeToken.Muted)); }
        }, static section => section.FullWidth = true);
        // What is wrong comes before how much there is of everything.
        FrameSection problems = frame.Sections[frame.Sections.Count - 1];
        frame.Sections.RemoveAt(frame.Sections.Count - 1);
        frame.Sections.Insert(0, problems);
    }

    /// <summary>Totals with the newest events, for a watch that ended.</summary>
    internal static IWidget Latest(EventSummary summary, EventReportSection layout, IReadOnlyList<EventReportRow> newest) {
        bool generic = layout.Kind == EventReportSectionKind.Generic;
        // Columns stay in place while events arrive, so none is left out for being empty.
        IReadOnlyList<EventViewColumn> columns = ColumnsOf(layout).Columns;
        List<Repeated> shown = Repeats(newest, generic ? GenericKey : row => TypedKey(row, columns));
        return Rows(summary.Build(), "Newest events", generic ? GenericRows(shown, summary.HasSeveralComputers) : TypedRows(shown, columns, summary.HasSeveralComputers), 0, null);
    }

    /// <summary>Consecutive events that would look the same.</summary>
    private readonly struct Repeated {
        internal Repeated(EventReportRow row, int count) {
            Row = row;
            Count = count;
        }

        internal EventReportRow Row { get; }
        internal int Count { get; }

        internal void Deconstruct(out EventReportRow row, out int count) {
            row = Row;
            count = Count;
        }
    }

    private static Repeated[] Single(IReadOnlyList<EventReportRow> rows) => rows.Select(static row => new Repeated(row, 1)).ToArray();

    /// <summary>One sign-in can write the same event many times in a second. Those take one row with their number.</summary>
    /// <remarks>Records of one type are alike when their row is. Generic events show one line only, so their whole content has to match.</remarks>
    private static List<Repeated> Repeats(IReadOnlyList<EventReportRow> rows, Func<EventReportRow, string> key) {
        var shown = new List<Repeated>();
        string? last = null;
        foreach (EventReportRow row in rows) {
            string current = key(row);
            if (current == last) {
                shown[shown.Count - 1] = new Repeated(row, shown[shown.Count - 1].Count + 1);
                continue;
            }
            if (shown.Count == RowLimit) { break; }
            shown.Add(new Repeated(row, 1));
            last = current;
        }
        return shown;
    }

    private static string TypedKey(EventReportRow row, IReadOnlyList<EventViewColumn> columns) => string.Join("\n",
        new[] { EventViewText.Time(row.TimeCreated), row.SourceComputer }.Concat(columns.Select(column =>
            // Two objects can have the same short name, so the recorded value counts too.
            EventViewValues.Text(row, column.Name) + "\n" + (row.Values.TryGetValue(column.Name, out object? value) ? EventViewText.FullValue(value) : string.Empty))));

    /// <summary>The same for events that are the same thing happening again.</summary>
    internal static string RepeatKey(EventReportSection layout, EventReportRow row) => layout.Name + "\n" + row.EventId + "\n" +
        (layout.Kind == EventReportSectionKind.Generic ? GenericKey(row) : TypedKey(row, ColumnsOf(layout).Columns));

    private static string GenericKey(EventReportRow row) => string.Join("\n",
        EventViewText.Time(row.TimeCreated), row.SourceComputer, row.EventId, row.LevelValue, row.AuditSucceeded, row.Provider, row.Message,
        string.Join("\n", row.Values.Where(static item => !EventReportRow.IsCommonFieldName(item.Key)).Select(static item => item.Key + "=" + EventViewText.FullValue(item.Value))));

    /// <summary>When all rows are known, a column without values, or an action that never differs, only takes space.</summary>
    private static IReadOnlyList<EventViewColumn> Telling(EventViewColumns columns, IReadOnlyList<EventReportRow> rows) => columns.Columns
        .Where(column => {
            // Some events are about the computer itself, which the header or its own column names.
            if (column.Name == "ObjectAffected" && columns.Columns.Count > 1 && rows.All(static row => SameComputer(EventViewValues.Text(row, "ObjectAffected"), row.SourceComputer))) { return false; }
            string[] values = rows.Select(row => EventViewValues.Text(row, column.Name))
                .Distinct(StringComparer.Ordinal).Take(2).ToArray();
            return values.Length > 1 || values[0].Length > 0 && (column.Name != "Action" || rows.Count == 1);
        }).ToArray();

    private static Table TypedRows(IReadOnlyList<Repeated> rows, IReadOnlyList<EventViewColumn> columns, bool computers) {
        Table table = NewTable();
        table.Column(TimeColumn());
        foreach (EventViewColumn column in columns) {
            table.Column(new TableColumn(column.Heading) { Key = column.Name, Priority = column.Priority, MinWidth = Math.Max(8, column.Heading.Length), MaxWidth = 48 });
        }
        bool counts = AddCount(table, rows);
        if (computers) { table.Column(ComputerColumn()); }
        foreach ((EventReportRow row, int count) in rows) {
            var cells = new List<TableCell> { new(EventViewText.Time(row.TimeCreated)) };
            foreach (EventViewColumn column in columns) {
                string value = EventViewValues.Text(row, column.Name);
                cells.Add(column.Name == "Action" ? EventViewText.Action(value) : EventViewText.Cell(value));
            }
            if (counts) { cells.Add(CountCell(count)); }
            if (computers) { cells.Add(EventViewText.Cell(EventViewText.ShortName(row.SourceComputer))); }
            table.Row(cells.ToArray());
        }
        return table;
    }

    private static Table GenericRows(IReadOnlyList<Repeated> rows, bool computers) {
        Table table = NewTable();
        table.Column(TimeColumn());
        table.Column(new TableColumn("Level") { Priority = 80, MinWidth = 11 });
        table.Column(new TableColumn("Id") { Priority = 90, MinWidth = 5, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Provider") { Priority = 60, MinWidth = 12, MaxWidth = 28, MaxLines = 1 });
        table.Column(new TableColumn("Message") { Priority = 95, MinWidth = 24, Flexible = true, MaxLines = 1 });
        bool counts = AddCount(table, rows);
        if (computers) { table.Column(ComputerColumn()); }
        foreach ((EventReportRow row, int count) in rows) {
            var cells = new List<TableCell> {
                new(EventViewText.Time(row.TimeCreated)),
                EventViewText.Level(row.LevelValue, row.Level, row.AuditSucceeded == false),
                new(row.EventId.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                EventViewText.Cell(EventViewText.Provider(row.Provider)),
                EventViewText.Cell(Description(row))
            };
            if (counts) { cells.Add(CountCell(count)); }
            if (computers) { cells.Add(EventViewText.Cell(EventViewText.ShortName(row.SourceComputer))); }
            table.Row(cells.ToArray());
        }
        return table;
    }

    private static bool AddCount(Table table, IReadOnlyList<Repeated> rows) {
        bool counts = rows.Any(static item => item.Count > 1);
        if (counts) { table.Column(new TableColumn("Events") { Priority = 65, MinWidth = 6, Alignment = HorizontalAlignment.Right }); }
        return counts;
    }

    private static TableCell CountCell(int count) => count == 1 ? EventViewText.Muted("1") : new TableCell(count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture));

    /// <summary>An event without a readable message still has values that tell what happened.</summary>
    internal static string Description(EventReportRow row) {
        string message = EventViewText.OneLine(EventViewText.WithoutLoggerPrefix(row.Message));
        return message.Length > 0 ? message : string.Join(", ", row.Values
            .Where(static item => !EventReportRow.IsCommonFieldName(item.Key))
            .Select(static item => (item.Key, Text: EventViewText.Value(item.Value)))
            .Where(static item => item.Text.Length > 0)
            .Take(4)
            .Select(static item => item.Key + "=" + item.Text));
    }

    private static Table NewTable() => new() { Border = TableBorder.Rule, RecordViewRows = 0, CardsBelow = 50, ShowCardCount = false };

    private static TableColumn TimeColumn() => new("Time") { IsKey = true, Priority = 100, MinWidth = 19 };

    private static TableColumn ComputerColumn() => new("Computer") { Priority = 40, MinWidth = 8, MaxWidth = 30, DimRepeats = true };
}

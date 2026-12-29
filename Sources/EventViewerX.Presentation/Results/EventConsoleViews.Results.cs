using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

public static partial class EventConsoleViews {
    /// <summary>A section of a single result shows advice and reasons in full.</summary>
    private const int DetailLines = 8;
    private static readonly NumberPresenter Percent = new("%", 0);

    /// <summary>Types that <see cref="Results"/> can show. Some come alone, and the summary of others needs the complete list.</summary>
    public static IEnumerable<(Type Type, bool IsAlone, bool IsWhole)> ResultTypes => ResultViews.Types.Where(static type => type.IsPublic)
        .Select(static type => (type, ViewOf(type).IsList, ViewOf(type).IsProblemsOnly));

    /// <summary>Builds the view of command results of one type: everything about a single one, or a list.</summary>
    /// <param name="items">Results of the same type.</param>
    /// <returns>The view.</returns>
    public static IWidget Results(IReadOnlyList<object> items) {
        if (items == null) { throw new ArgumentNullException(nameof(items)); }
        if (items.Count == 0) { return TextBlock.Plain("No results.", ThemeToken.Muted); }
        ResultView view = ViewOf(items[0].GetType());
        return items.Count == 1 ? Result(view, items[0]) : List(view, items);
    }

    /// <summary>Builds rows alone, with every column, for a result that is still arriving.</summary>
    /// <param name="items">Results of the same type.</param>
    /// <returns>The table.</returns>
    public static Table ResultRows(IReadOnlyList<object> items) {
        if (items == null) { throw new ArgumentNullException(nameof(items)); }
        ResultView view = ViewOf(items[0].GetType());
        return ResultTable(view.Columns.Where(static column => !column.IsDetail).ToArray(), items, isArriving: true);
    }

    /// <summary>Title of a list of results.</summary>
    /// <param name="type">Type of the results.</param>
    /// <returns>The title.</returns>
    public static string ResultTitle(Type type) => ViewOf(type).Plural;

    internal static ResultView ViewOf(Type type) => ResultViews.Find(type) ?? throw new ArgumentException($"There is no view for {type.FullName}.", nameof(type));

    internal static HealthState Health(ResultTone tone) => tone switch {
        ResultTone.Good => HealthState.Healthy,
        ResultTone.Warning => HealthState.Warning,
        ResultTone.Bad => HealthState.Failing,
        _ => HealthState.Unknown
    };

    private static IWidget List(ResultView view, IReadOnlyList<object> items) {
        var summary = new ResultSummary(view);
        foreach (object item in items) { summary.Add(item); }
        DashboardFrame frame = summary.Build();
        IReadOnlyList<object> shown = items;
        if (view.IsProblemsOnly && view.VerdictColumn is ResultColumn verdict) {
            shown = items.Where(item => ((ResultState)verdict.Read(item)!).Tone != ResultTone.Good).ToArray();
            if (shown.Count == 0) { return frame.FooterHint(FrameHint.EveryRow); }
        }
        // The other rows can still have values that nobody has read.
        object[] visible = shown.Take(RowLimit).ToArray();
        return Rows(frame, shown.Count < items.Count ? "Needs attention" : view.Plural, ResultTable(Telling(view, visible, summary.Computer != null), visible), shown.Count - RowLimit, null)
            .FooterHint(FrameHint.EveryRow);
    }

    /// <summary>A column that is empty in every row, and the computer that the header names already, only take space.</summary>
    private static ResultColumn[] Telling(ResultView view, IReadOnlyList<object> rows, bool sameComputer) => view.Columns
        .Where(column => !column.IsDetail && !(sameComputer && column.Kind == ResultKind.Computer) && rows.Any(row => ResultText.Of(column, row).Length > 0)).ToArray();

    private static IWidget Result(ResultView view, object item) {
        DashboardFrame frame = Ui.DashboardFrame(view.Singular);
        // The name of the result, unless it is a path or a sentence.
        if (view.Columns.Take(2).FirstOrDefault(static column => column.Kind == ResultKind.Text && !column.IsDetail) is ResultColumn name
            && ResultText.Of(name, item) is { Length: > 0 and <= 60 } text && text.IndexOf('\\') < 0) {
            frame.Fact(text);
        }
        ResultState? verdict = view.VerdictColumn?.Read(item) as ResultState?;
        if (verdict is ResultState state && state.Text.Length > 0) {
            foreach (ResultProblem problem in view.Problems?.Invoke(item) ?? Array.Empty<ResultProblem>()) {
                frame.State(Health(problem.Tone), problem.Count, problem.Count == 1 ? problem.One : problem.Many);
            }
            // The frame can show a healthy state alone, but puts a count before every other one.
            if (state.Tone == ResultTone.Good) { frame.Header.States.Add(FrameState.Healthy(EventViewText.Lower(state.Text))); } else { frame.Fact(state.Text); }
        }
        var values = new KeyValueList { NumberColumn = new ColumnFormat { Alignment = HorizontalAlignment.Left } };
        foreach (ResultColumn column in view.Columns) { AddValue(values, column, item); }
        if (values.Items.Count > 0) { frame.Section("Details", content => content.Add(values), static part => part.FullWidth = true); }
        if (view.Notes != null) { Notes(frame, view.Notes(item), view.NotesTitle); }
        foreach (ResultSection section in view.Sections) { AddRows(frame, section, item); }
        return frame.FooterHint(FrameHint.EveryProperty);
    }

    private static void AddRows(DashboardFrame frame, ResultSection section, object item) {
        IReadOnlyList<object> rows = section.Read(item);
        if (rows.Count == 0) {
            if (section.Empty != null) { frame.Section(section.Title, content => content.Add(TextBlock.Plain(section.Empty, ThemeToken.Muted)), static part => part.FullWidth = true); }
            return;
        }
        if (ResultViews.Find(rows[0].GetType()) is ResultView view) {
            Rows(frame, section.Title, ResultTable(Telling(view, rows, sameComputer: false), rows.Take(RowLimit).ToArray(), maxLines: DetailLines), rows.Count - RowLimit, null);
        } else {
            frame.Section(section.Title, content => content.Add(TextBlock.Plain(string.Join("\n", rows))), static part => part.FullWidth = true);
        }
    }

    private static void AddValue(KeyValueList values, ResultColumn column, object item) {
        object? value = column.Read(item);
        if (column.Kind == ResultKind.Share && value is double share) {
            values.Value(column.Heading, Math.Round(share * 100), new DataBarPresenter(100, Percent, 20));
            return;
        }
        string text = value is System.Collections.IEnumerable items and not string ? ResultText.Names(items.Cast<object?>(), 40) : ResultText.Of(column, item);
        if (text.Length == 0) { return; }
        StatusKind? status = value is ResultState state ? state.Tone switch {
            ResultTone.Good => StatusKind.Pass,
            ResultTone.Warning => StatusKind.Warn,
            ResultTone.Bad => StatusKind.Fail,
            _ => null
        } : null;
        values.Add(column.Heading, Markup.Escape(text), status);
    }

    private static Table ResultTable(IReadOnlyList<ResultColumn> columns, IReadOnlyList<object> rows, bool isArriving = false, int maxLines = 2) {
        Table table = NewTable();
        // The first text names the result. It stays when a narrow window has no room for the rest.
        ResultColumn? key = columns.FirstOrDefault(static column => column.Kind == ResultKind.Text) ?? columns.FirstOrDefault();
        for (int index = 0; index < columns.Count; index++) {
            ResultColumn column = columns[index];
            (int minimum, int? maximum) = column.Kind switch {
                ResultKind.Time => (19, (int?)null),
                ResultKind.Computer => (8, 30),
                ResultKind.Text when column.IsWide => (16, null),
                ResultKind.Text => (6, 44),
                ResultKind.Share => (12, null),
                // Later rows can have a longer state than the first ones, which decide the widths.
                ResultKind.State when isArriving => (12, null),
                _ => (6, null)
            };
            table.Column(new TableColumn(column.Heading) {
                IsKey = column == key, Priority = column == key || column.IsVerdict ? 100 : column.Kind == ResultKind.Computer ? 40 : 90 - index * 4 + (column.IsWide ? 10 : 0),
                MinWidth = Math.Max(minimum, column.Heading.Length), MaxWidth = maximum, Flexible = column.IsWide, MaxLines = maxLines, DimRepeats = column.Kind == ResultKind.Computer,
                Alignment = column.IsRight ? HorizontalAlignment.Right : null,
                Presenter = column.Kind == ResultKind.Size ? CellPresenters.Bytes : column.Kind == ResultKind.Share ? new DataBarPresenter(100, Percent, 6) : null
            });
        }
        foreach (object row in rows) { table.Row(columns.Select(column => ResultCell(column, row)).ToArray()); }
        return table;
    }

    private static TableCell ResultCell(ResultColumn column, object row) {
        object? value = column.Read(row);
        return value switch {
            ResultState state => state.Text.Length == 0 ? EventViewText.Cell(null) : state.Tone switch {
                ResultTone.Good => TableCell.ForStatus(StatusKind.Pass, state.Text),
                ResultTone.Warning => TableCell.ForStatus(StatusKind.Warn, state.Text),
                ResultTone.Bad => TableCell.ForStatus(StatusKind.Fail, state.Text),
                ResultTone.Quiet => EventViewText.Muted(state.Text),
                _ => EventViewText.Cell(state.Text)
            },
            long bytes when column.Kind == ResultKind.Size => TableCell.FromValue(bytes),
            double share when column.Kind == ResultKind.Share => TableCell.FromValue(Math.Round(share * 100)),
            _ when column.Kind == ResultKind.Computer => EventViewText.Cell(EventViewText.ShortName(ResultText.Value(value))),
            _ => EventViewText.Cell(ResultText.Value(value))
        };
    }
}

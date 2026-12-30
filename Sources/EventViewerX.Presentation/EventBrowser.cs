using ConsoleMonster.Canvas;
using ConsoleMonster.Input;
using ConsoleMonster.Interactive;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>A full-screen list of events or findings: type to filter, sort by a column, and read everything about the selected one beside it.</summary>
public sealed class EventBrowser {
    private readonly string _title;
    private readonly Grid _rows;
    private readonly Func<object, IWidget> _details;
    private readonly List<string> _shared = new();

    /// <summary>A column that says the same in every row moves to the title, which leaves its width to the others.</summary>
    private EventBrowser(string title, Func<object, IWidget> details, string[] columns, IReadOnlyList<(object Item, string[] Values)> rows) {
        _details = details;
        var shown = new List<int>();
        for (int index = 0; index < columns.Length; index++) {
            int column = index;
            string[] different = rows.Select(row => row.Values[column]).Distinct(StringComparer.Ordinal).Take(2).ToArray();
            if (index == 0 || columns[index] == Main || different.Length > 1) {
                shown.Add(index);
            } else if (different.Length == 1 && different[0].Length > 0) {
                title += " · " + different[0];
                _shared.Add(different[0]);
            }
        }
        _title = title;
        _rows = new Grid(columns[0] == "Time" ? "Events" : "Findings") { OutputMode = GridSelection.None };
        foreach (int index in shown) {
            int longest = rows.Count == 0 ? 0 : rows.Max(row => row.Values[index].Length);
            bool main = columns[index] == Main;
            var column = new TableColumn(Markup.Escape(columns[index])) {
                Priority = main ? 100 : 95 - index * 10,
                MaxLines = 1,
                Flexible = main,
                Width = index == 0 ? 19 : null,
                MinWidth = main ? 20 : Math.Max(columns[index].Length, Math.Min(columns[index] == "Event" ? 22 : 12, longest)),
                MaxWidth = main ? null : 28
            };
            if (columns[index] is "Level" or "Severity") {
                column.RoleRules.Add(new RoleRule(static (value, _) => value is "Critical" or "Error" or "Audit failure" or "High", ThemeToken.Fail));
                column.RoleRules.Add(new RoleRule(static (value, _) => value is "Warning" or "Medium", ThemeToken.Warn));
            }
            _rows.Column(column);
        }
        foreach ((object item, string[] values) in rows) {
            _rows.Row(new GridRow(item, shown.Select(index => (object?)values[index]).ToArray()));
        }
    }

    private const string Main = "What happened";

    /// <summary>Lists events, newest first.</summary>
    /// <param name="report">Events to list.</param>
    /// <returns>The browser.</returns>
    public static EventBrowser For(EventReport report) {
        if (report == null) { throw new ArgumentNullException(nameof(report)); }
        var layouts = new Dictionary<EventReportRow, EventReportSection>();
        foreach (EventReportSection section in report.Sections) {
            foreach (EventReportRow row in section.Rows) { layouts[row] = section; }
        }
        var severalActions = new HashSet<EventReportSection>(report.Sections.Where(static section => section.Rows.Select(static row => EventViewFeed.Action(row)).Distinct(StringComparer.Ordinal).Skip(1).Any()));
        var rows = new List<(object Item, string[] Values)>(layouts.Count);
        foreach (KeyValuePair<EventReportRow, EventReportSection> item in layouts.OrderByDescending(static item => item.Key.TimeCreated.ToUniversalTime())) {
            EventReportRow row = item.Key;
            rows.Add((row, new[] { EventViewText.Time(row.TimeCreated), EventViewText.LevelName(row), EventViewFeed.Name(item.Value, row),
                EventViewFeed.Text(item.Value, row, severalActions.Contains(item.Value)), EventViewText.ShortName(row.SourceComputer) }));
        }
        return new EventBrowser("Events", item => EventConsoleViews.Details(layouts[(EventReportRow)item], (EventReportRow)item),
            new[] { "Time", "Level", "Event", Main, "Computer" }, rows);
    }

    /// <summary>Lists findings, worst first.</summary>
    /// <param name="findings">Findings to list.</param>
    /// <returns>The browser.</returns>
    public static EventBrowser For(IReadOnlyList<EventDetectionFinding> findings) {
        if (findings == null) { throw new ArgumentNullException(nameof(findings)); }
        var rows = new List<(object Item, string[] Values)>(findings.Count);
        foreach (EventDetectionFinding finding in findings.OrderByDescending(static finding => finding.Severity).ThenByDescending(static finding => finding.StartTimeUtc)) {
            string involved = EventViewFindings.Involved(finding);
            rows.Add((finding, new[] { EventViewText.Time(finding.StartTimeUtc), finding.Status == EventDetectionFindingStatus.Matched ? finding.Severity.ToString() : "incomplete",
                EventViewText.OneLine(finding.Title) + (involved.Length == 0 ? string.Empty : ": " + involved), EventViewFindings.Computers(finding), EventViewFindings.Techniques(finding) }));
        }
        return new EventBrowser("Detections", static item => EventConsoleViews.Finding((EventDetectionFinding)item, int.MaxValue),
            new[] { "Started", "Severity", Main, "Computer", "ATT&CK" }, rows);
    }

    /// <summary>Shows the list until it is closed.</summary>
    /// <param name="cancellationToken">Closes the list.</param>
    public void Show(CancellationToken cancellationToken = default) => Run(null, cancellationToken);

    internal void Run(InteractiveOptions? interactive, CancellationToken cancellationToken) {
        using var grid = new DataGrid("rows", _rows) { QuickSearch = false, Height = 1000 };
        var screen = new Screen(this, grid);
        var options = new ConsoleAppOptions { HandleInput = (_, input) => screen.Handle(input), Interactive = interactive, MinimumWidth = 40, MinimumHeight = 12, Footer = new FooterBar { HintsSource = screen.Keys, KeepLast = true } };
        ConsoleApp.Run(screen, options: options, cancellationToken: cancellationToken);
    }

    private sealed class Screen : IContainer {
        private readonly EventBrowser _browser;
        private readonly DataGrid _grid;
        private bool _onlyDetails;
        private string _filter = string.Empty;
        private int _detailTop;
        private int _detailRows;
        private object? _shown;
        private IWidget? _details;
        private CellBuffer? _drawn;
        private RenderContext? _drawnWith;

        internal Screen(EventBrowser browser, DataGrid grid) {
            _browser = browser;
            _grid = grid;
        }

        public IReadOnlyList<IWidget> Children => new IWidget[] { _grid };

        /// <summary>Every row has the values that moved to the title, so words found there don't narrow the list.</summary>
        private void Filter(string text) {
            _filter = text;
            _grid.Filter = string.Join(" ", text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries)
                .Where(word => !_browser._shared.Any(value => value.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0)));
        }

        internal bool Handle(InputEvent input) {
            if (_onlyDetails && (input.Is(ConsoleKey.Escape) || input.Is(ConsoleKey.Enter))) {
                _onlyDetails = false;
                return true;
            }
            if (input.Is(ConsoleKey.Enter) && _grid.CurrentRow != null) {
                _onlyDetails = true;
                return true;
            }
            if (input.Is(ConsoleKey.DownArrow, KeyModifiers.Control) || _onlyDetails && input.Is(ConsoleKey.PageDown)) {
                _detailTop += input.Key == ConsoleKey.PageDown ? 10 : 1;
                return true;
            }
            if (input.Is(ConsoleKey.UpArrow, KeyModifiers.Control) || _onlyDetails && input.Is(ConsoleKey.PageUp)) {
                _detailTop = Math.Max(0, _detailTop - (input.Key == ConsoleKey.PageUp ? 10 : 1));
                return true;
            }
            if (input.Is(ConsoleKey.Escape) && _filter.Length > 0) {
                Filter(string.Empty);
                return true;
            }
            if (input.Is(ConsoleKey.Backspace) && _filter.Length > 0) {
                Filter(_filter.Substring(0, _filter.Length - 1));
                return true;
            }
            if (_onlyDetails || !input.IsText && input.Kind != InputEventKind.Paste) { return false; }
            Filter(_filter + (input.IsText ? input.Char.ToString() : EventViewText.OneLine(input.Text)));
            return true;
        }

        public Size Measure(Constraints constraints, RenderContext context) =>
            new(constraints.MaxWidth, constraints.IsHeightUnbounded ? Math.Min(30, _browser._rows.Rows.Count + 8) : constraints.MaxHeight);

        public void Render(Region region, RenderContext context) {
            string filter = _filter;
            int all = _browser._rows.Rows.Count;
            string count = filter.Length == 0 ? all.ToString("N0", context.Culture) : _grid.VisibleCount.ToString("N0", context.Culture) + " of " + all.ToString("N0", context.Culture);
            new HeaderBar(Markup.Escape(_browser._title)) { HeaderRight = Markup.Escape(count) }.Render(region.Sub(0, 0, region.Width, 1), context);
            int x = region.Write(1, 1, "Filter  ", context.Style(ThemeToken.Muted));
            region.Write(x, 1, filter.Length == 0 ? "type to search in every column" : filter + "_", context.Style(filter.Length == 0 ? ThemeToken.Subtle : ThemeToken.Accent));
            Region body = region.Sub(0, 2, region.Width, region.Height - 2);
            if (_onlyDetails) {
                Details(body, context);
            } else if (body.Width >= 140) {
                int list = body.Width * 3 / 5;
                List(body.Sub(0, 0, list, body.Height), context);
                Details(body.Sub(list + 1, 0, body.Width - list - 1, body.Height), context);
            } else if (body.Height >= 24) {
                int list = body.Height / 2;
                List(body.Sub(0, 0, body.Width, list), context);
                Details(body.Sub(0, list, body.Width, body.Height - list), context);
            } else {
                List(body, context);
            }
        }

        /// <summary>The keys that work at the moment, the most useful ones first. The last one always stays.</summary>
        internal IEnumerable<KeyHint> Keys() => _onlyDetails
            ? new[] { new KeyHint("pgup/pgdn", "scroll"), new KeyHint("esc", "back") }
            : new[] { new KeyHint("up/down", "select"), new KeyHint("enter", "details"), new KeyHint("f3", "sort"), new KeyHint("f4", "reverse"),
                new KeyHint("ctrl+up/down", "scroll details"), new KeyHint("esc", _filter.Length == 0 ? "close" : "clear filter") };

        private void List(Region region, RenderContext context) => _grid.Render(region, context);

        private void Details(Region region, RenderContext context) {
            object? item = _grid.CurrentRow?.Item;
            if (!ReferenceEquals(item, _shown)) {
                _shown = item;
                _details = item == null ? null : _browser._details(item);
                _drawn = null;
                _detailTop = 0;
            }
            new Panel(TextBlock.Plain(_details == null ? "Nothing matches the filter." : string.Empty, ThemeToken.Muted)) { Height = region.Height }.Render(region, context);
            if (_details == null || region.Height < 3 || region.Width < 6) { return; }
            Region inside = region.Sub(1, 1, region.Width - 2, region.Height - 2);
            // An event can have thousands of lines and stays the same, so it is drawn once and not with every frame.
            CellBuffer? buffer = _drawn;
            if (buffer == null || buffer.Width != inside.Width || !ReferenceEquals(_drawnWith?.Theme, context.Theme) || !ReferenceEquals(_drawnWith?.Profile, context.Profile)) {
                _detailRows = Math.Max(1, _details.Measure(new Constraints(inside.Width), context).Height);
                buffer = new CellBuffer(inside.Width, _detailRows);
                _details.Render(new Region(buffer), context);
                _drawn = buffer;
                _drawnWith = context;
            }
            _detailTop = Math.Max(0, Math.Min(_detailTop, _detailRows - inside.Height));
            for (int row = 0; row < Math.Min(inside.Height, _detailRows - _detailTop); row++) {
                for (int column = 0; column < inside.Width; column++) {
                    Cell cell = buffer[column, row + _detailTop];
                    if (!cell.IsContinuation) { inside.Put(column, row, cell.Glyph, cell.Style, column + 1 < inside.Width && buffer[column + 1, row + _detailTop].IsContinuation ? 2 : 1); }
                }
            }
            if (_detailRows > inside.Height) {
                string more = $" {_detailTop + 1}-{Math.Min(_detailRows, _detailTop + inside.Height)} of {_detailRows} ";
                region.Write(Math.Max(1, region.Width - more.Length - 2), region.Height - 1, more, context.Style(ThemeToken.Muted));
            }
        }
    }
}

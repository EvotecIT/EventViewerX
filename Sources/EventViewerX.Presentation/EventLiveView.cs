using System.Globalization;
using ConsoleMonster;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>A view of events that are still arriving: how many over time, the newest ones, and who and what appears most.</summary>
/// <remarks>Holds counts and the newest events only, so it can run for days. Safe to use from several threads.</remarks>
public sealed class EventLiveView {
    private const int Kept = 100;
    private const int SideWidth = 44;
    private const int LostShown = 3;
    private readonly object _gate = new();
    private readonly List<Part> _parts = new();
    private readonly List<(EventReportSection Layout, EventReportRow Row)> _newest = new();
    private readonly List<string> _lost = new();
    private readonly EventActivity _activity = new();
    private readonly EventValueCounts _types = new();
    private readonly EventValueCounts _computers = new();
    private readonly string _what;
    private readonly string _computer;
    private readonly DateTime _started;
    private long _count;

    /// <summary>Creates a view without events.</summary>
    /// <param name="what">What is watched, such as event type names.</param>
    /// <param name="computer">Computer that is watched.</param>
    /// <param name="started">When the watch started; null means now.</param>
    public EventLiveView(string what, string computer, DateTime? started = null) {
        _what = what ?? throw new ArgumentNullException(nameof(what));
        _computer = computer ?? throw new ArgumentNullException(nameof(computer));
        _started = (started ?? DateTime.UtcNow).ToUniversalTime();
    }

    /// <summary>Counts an event and remembers it as the newest one.</summary>
    /// <param name="record">Event or typed record.</param>
    public void Add(object record) {
        EventReportSection section = EventReportEngine.Create(new[] { record }).Sections.First(static item => item.Rows.Count > 0);
        EventReportRow row = section.Rows[0];
        lock (_gate) {
            int index = _parts.FindIndex(item => item.Layout.Name == section.Name);
            Part part = index < 0 ? new Part(section) : _parts[index];
            if (index >= 0) { _parts.RemoveAt(index); }
            // The type with the latest event comes first.
            _parts.Insert(0, part);
            part.Summary.Add(section);
            part.Actions.Add(EventViewFeed.Action(row));
            Keep(part.Newest, row, static item => item.TimeCreated.ToUniversalTime());
            Keep(_newest, (section, row), static item => item.Item2.TimeCreated.ToUniversalTime());
            EventWeight weight = EventSummary.Weight(row);
            _activity.Add(row.TimeCreated, weight);
            _types.Add(EventViewFeed.Name(section, row), weight);
            _computers.Add(row.SourceComputer, weight);
            _count++;
        }
    }

    /// <summary>Shows that a computer or log is no longer watched, so its silence isn't read as nothing happening.</summary>
    /// <param name="source">Computer or log.</param>
    /// <param name="reason">Why it isn't watched.</param>
    public void Lost(string source, string reason) {
        lock (_gate) { _lost.Add($"{source} is not watched: {reason}"); }
    }

    /// <summary>Builds the full-screen view for one moment.</summary>
    /// <param name="width">Width of the screen.</param>
    /// <param name="height">Height of the screen.</param>
    /// <param name="now">The current time, where the chart ends; null means now.</param>
    /// <returns>The view.</returns>
    public IWidget Screen(int width, int height, DateTime? now = null) {
        lock (_gate) {
            DateTime end = (now ?? DateTime.UtcNow).ToUniversalTime();
            var dashboard = new Dashboard(Escape(_what)) {
                Subtitle = "[muted]" + Escape(_computer) + "[/]",
                Detail = _count == 0 ? "waiting for the first event" : Escape(DisplayText.Count(_count, "event") + Rate(end)),
                Status = _lost.Count == 0 ? StatusKind.Running : StatusKind.Warn
            };
            Rows? lost = Lost();
            int lines = lost == null ? 0 : Math.Min(_lost.Count, LostShown + 1);
            if (_count == 0) {
                var waiting = new Padding(TextBlock.Plain($"Nothing has happened since {EventViewText.Time(_started)}. New events appear here.", ThemeToken.Muted), 2, 1, 2, 1);
                dashboard.Content = lost == null ? waiting : new Rows().Add(lost, LayoutSize.Fixed(lines)).Add(waiting, LayoutSize.Fraction());
                return dashboard;
            }
            bool side = width >= 120;
            int chart = height >= 40 ? 6 : height >= 26 ? 4 : 0;
            var body = new Rows();
            if (lost != null) { body.Add(lost, LayoutSize.Fixed(lines)); }
            if (chart > 0) {
                string[] names = { "errors and failed", "warnings", "other events" };
                body.Add(new Panel(new EventTimeline(_activity.Snapshot(), names, chart, _started, end), "Activity"), LayoutSize.Fixed(chart + 5));
            }
            int rows = Math.Max(3, height - (chart > 0 ? chart + 5 : 0) - lines - 6);
            var feed = new Panel(Feed(rows), "Newest events");
            body.Add(side ? new Columns { CollapseBelow = 0 }.Add(feed, LayoutSize.Fraction()).Add(Side(rows), LayoutSize.Fixed(SideWidth)) : feed, LayoutSize.Fraction());
            dashboard.Content = body;
            return dashboard;
        }
    }

    /// <summary>Builds what stays on the screen after the watch: totals for each event type and its newest events.</summary>
    /// <param name="rows">Most events to list, shared by the event types. Every type lists at least its newest event.</param>
    /// <returns>The view.</returns>
    public IWidget Summary(int rows) {
        lock (_gate) {
            var frames = new Rows { Gap = 1 };
            if (_parts.Count == 0) { frames.Add(TextBlock.Plain($"No events from {_computer} since {EventViewText.Time(_started)}.", ThemeToken.Muted)); }
            for (int index = 0; index < _parts.Count; index++) {
                Part part = _parts[index];
                int count = Math.Max(1, rows / _parts.Count + (index < rows % _parts.Count ? 1 : 0));
                frames.Add(EventConsoleViews.Latest(part.Summary, part.Layout, part.Newest.Take(count).ToArray()));
            }
            if (Lost() is Rows lost) { frames.Add(lost); }
            return frames;
        }
    }

    private Rows? Lost() {
        if (_lost.Count == 0) { return null; }
        var lines = new Rows();
        foreach (string text in _lost.Take(LostShown)) { lines.Add(Notice(text)); }
        if (_lost.Count > LostShown) { lines.Add(Notice($"and {_lost.Count - LostShown} more")); }
        return lines;
    }

    private static TextBlock Notice(string text) => new(text) { Role = ThemeToken.Warn, Overflow = TextOverflow.Ellipsis };

    private Table Feed(int rows) {
        var table = new Table { Border = TableBorder.None, RecordViewRows = 0, CardsBelow = 0, ShowCardCount = false };
        table.Column(new TableColumn("Time") { Priority = 100, MinWidth = 8 });
        bool types = _types.Distinct > 1;
        if (types) { table.Column(new TableColumn("Event") { Priority = 90, MinWidth = Math.Min(28, _types.Top(int.MaxValue).Max(static item => item.Key.Length) + 2), MaxWidth = 34, MaxLines = 1 }); }
        table.Column(new TableColumn("What happened") { IsKey = true, Priority = 95, MinWidth = 24, Flexible = true, MaxLines = 1 });
        bool computers = _newest.Select(static item => item.Row.SourceComputer).Distinct(StringComparer.OrdinalIgnoreCase).Skip(1).Any() ||
            // A collector forwards events of other computers, and the header names only the collector.
            _newest.Any(item => !EventConsoleViews.SameComputer(item.Row.SourceComputer, _computer));
        if (computers) { table.Column(new TableColumn("Computer") { Priority = 50, MinWidth = 8, MaxWidth = 20 }); }
        foreach ((EventReportSection layout, EventReportRow row, int count) in Repeats().Take(rows)) {
            var cells = new List<TableCell> { EventViewText.Muted(EventViewText.Time(row.TimeCreated).Substring(11)) };
            if (types) { cells.Add(EventViewFeed.NameCell(layout, row)); }
            string text = EventViewFeed.Text(layout, row, SeveralActions(layout));
            cells.Add(EventViewText.Cell(count > 1 ? count.ToString(CultureInfo.InvariantCulture) + " × " + text : text));
            if (computers) { cells.Add(EventViewText.Cell(EventViewText.ShortName(row.SourceComputer))); }
            table.Row(cells.ToArray());
        }
        return table;
    }

    private bool SeveralActions(EventReportSection layout) => _parts.Any(part => part.Layout.Name == layout.Name && part.Actions.Distinct > 1);

    /// <summary>The same thing in the same second takes one line with its number.</summary>
    private List<(EventReportSection Layout, EventReportRow Row, int Count)> Repeats() {
        var shown = new List<(EventReportSection Layout, EventReportRow Row, int Count)>();
        var places = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach ((EventReportSection layout, EventReportRow row) in _newest) {
            string key = EventConsoleViews.RepeatKey(layout, row);
            if (places.TryGetValue(key, out int place)) {
                shown[place] = (layout, shown[place].Row, shown[place].Count + 1);
            } else {
                places.Add(key, shown.Count);
                shown.Add((layout, row, 1));
            }
        }
        return shown;
    }

    /// <summary>What appears most, as many panels as fit: a panel takes its values and two lines of border.</summary>
    private Rows Side(int height) {
        var side = new Rows();
        int left = height + 3;
        void Add(string title, EventValueCounts counts) {
            int lines = Math.Min(5, counts.Distinct) + (counts.Distinct > 5 ? 1 : 0);
            if (counts.Distinct == 0 || lines + 2 > left) { return; }
            side.Add(new Panel(title: title).Content(content => counts.Chart(content, barWidth: 10, shares: false)));
            left -= lines + 2;
        }
        Add("Event types", _types);
        if (_computers.Distinct > 1) { Add("Computers", _computers); }
        foreach (Part part in _parts) {
            foreach (KeyValuePair<string, EventValueCounts> item in part.Summary.Breakdowns().Where(static item => item.Key is not ("Event" or "Computer") && item.Value.Distinct > 1)) {
                Add(Escape(_parts.Count > 1 ? item.Key + " · " + part.Layout.DisplayName : item.Key), item.Value);
            }
        }
        return side;
    }

    private string Rate(DateTime now) {
        double minutes = (now - _started).TotalMinutes;
        return minutes < 1 ? string.Empty : ", " + (_count / minutes).ToString(_count / minutes < 10 ? "0.#" : "N0", CultureInfo.CurrentCulture) + " a minute";
    }

    /// <summary>Computers deliver at different speeds, so the latest arrival isn't always the latest event.</summary>
    private static void Keep<T>(List<T> newest, T item, Func<T, DateTime> time) {
        int place = newest.FindIndex(other => time(other) <= time(item));
        newest.Insert(place < 0 ? newest.Count : place, item);
        if (newest.Count > Kept) { newest.RemoveAt(Kept); }
    }

    private static string Escape(string text) => ConsoleMonster.Text.Markup.Escape(text);

    private sealed class Part {
        internal Part(EventReportSection layout) => Layout = layout;

        internal EventReportSection Layout { get; }
        internal EventSummary Summary { get; } = new();
        internal EventValueCounts Actions { get; } = new();
        internal List<EventReportRow> Newest { get; } = new();
    }
}

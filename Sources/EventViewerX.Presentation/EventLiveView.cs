using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>A view of events that are still arriving: totals for each event type and its newest events.</summary>
/// <remarks>Holds counts and the newest events only, so it can run for days. Safe to use from several threads.</remarks>
public sealed class EventLiveView {
    private const int Kept = 50;
    private readonly object _gate = new();
    private readonly List<Part> _parts = new();
    private readonly string _waiting;

    /// <summary>Creates a view without events.</summary>
    /// <param name="waiting">Text to show until the first event arrives.</param>
    public EventLiveView(string waiting) => _waiting = waiting ?? throw new ArgumentNullException(nameof(waiting));

    /// <summary>Counts an event and remembers it as the newest one.</summary>
    /// <param name="record">Event or typed record.</param>
    public void Add(object record) {
        EventReportSection section = EventReportEngine.Create(new[] { record }).Sections.First(static item => item.Rows.Count > 0);
        lock (_gate) {
            int index = _parts.FindIndex(item => item.Layout.Name == section.Name);
            Part part = index < 0 ? new Part(section) : _parts[index];
            if (index >= 0) { _parts.RemoveAt(index); }
            // The type with the latest event comes first.
            _parts.Insert(0, part);
            part.Summary.Add(section);
            part.Newest.Insert(0, section.Rows[0]);
            if (part.Newest.Count > Kept) { part.Newest.RemoveAt(Kept); }
        }
    }

    /// <summary>Builds the current state.</summary>
    /// <param name="rows">Most events to list, shared by the event types.</param>
    /// <returns>The view.</returns>
    public IWidget Build(int rows) {
        lock (_gate) {
            if (_parts.Count == 0) { return TextBlock.Plain(_waiting, ThemeToken.Muted); }
            int each = Math.Max(3, Math.Min(Kept, rows / _parts.Count));
            var frames = new Rows { Gap = 1 };
            foreach (Part part in _parts) {
                frames.Add(EventConsoleViews.Latest(part.Summary, part.Layout, part.Newest.Take(each).ToArray()));
            }
            return frames;
        }
    }

    private sealed class Part {
        internal Part(EventReportSection layout) => Layout = layout;

        internal EventReportSection Layout { get; }
        internal EventSummary Summary { get; } = new();
        internal List<EventReportRow> Newest { get; } = new();
    }
}

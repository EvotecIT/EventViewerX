using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;

namespace EventViewerX.Presentation;

/// <summary>Counts results and their verdicts, so a list of any length can end with a summary.</summary>
public sealed class ResultSummary {
    private readonly Dictionary<string, (ResultTone Tone, long Count)> _verdicts = new(StringComparer.Ordinal);
    private readonly HashSet<string> _computers = new(StringComparer.OrdinalIgnoreCase);
    private readonly ResultView _view;
    private long _count;

    internal ResultSummary(ResultView view) => _view = view;

    /// <summary>Starts a summary for results of one type.</summary>
    /// <param name="type">Type of the results.</param>
    public ResultSummary(Type type) : this(EventConsoleViews.ViewOf(type)) { }

    /// <summary>The computer that all results come from, or null.</summary>
    internal string? Computer => _count > 1 && _computers.Count == 1 ? _computers.First() : null;

    /// <summary>Counts one result.</summary>
    /// <param name="item">Result to count.</param>
    public void Add(object item) {
        _count++;
        if (_view.VerdictColumn?.Read(item) is ResultState { Tone: not ResultTone.Plain } state) {
            _verdicts[state.Text] = (state.Tone, _verdicts.TryGetValue(state.Text, out (ResultTone, long Count) known) ? known.Count + 1 : 1);
        }
        // A few names are enough to know that there are several.
        if (_computers.Count < 2 && _view.Columns.FirstOrDefault(static column => column.Kind == ResultKind.Computer) is ResultColumn computer) {
            _computers.Add(ResultText.Value(computer.Read(item)));
        }
    }

    /// <summary>Builds the header with the counts.</summary>
    /// <returns>The frame.</returns>
    public DashboardFrame Build() {
        string noun = _view.Plural.Substring(_view.Plural.LastIndexOf(' ') + 1).ToLowerInvariant();
        string one = _view.Singular.Substring(_view.Singular.LastIndexOf(' ') + 1).ToLowerInvariant();
        DashboardFrame frame = Ui.DashboardFrame(_view.Plural).Fact(DisplayText.Count(_count, one, noun));
        if (Computer is string computer) { frame.Fact(computer); }
        // The frame puts the worst first.
        foreach (KeyValuePair<string, (ResultTone Tone, long Count)> verdict in _verdicts) {
            frame.State(EventConsoleViews.Health(verdict.Value.Tone), verdict.Value.Count, EventViewText.Lower(verdict.Key));
        }
        return frame;
    }
}

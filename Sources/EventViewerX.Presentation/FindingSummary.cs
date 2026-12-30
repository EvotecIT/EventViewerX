using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>What a set of detection findings adds up to: severities, rules, computers and accounts.</summary>
public sealed class FindingSummary {
    private const int MaximumRules = 5000;
    private readonly Dictionary<string, RuleCount> _rules = new(StringComparer.OrdinalIgnoreCase);
    private readonly long[] _severities = new long[5];
    private readonly EventActivity _activity = new();
    // Thousands of routine findings would hide who is behind the few that matter.
    private readonly Dictionary<string, EventValueCounts> _entities = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EventValueCounts> _minorEntities = new(StringComparer.OrdinalIgnoreCase);
    private readonly EventValueCounts _tactics = new();
    private readonly EventValueCounts _computers = new();
    private readonly List<string> _incomplete = new();
    private readonly List<string> _gaps = new();
    private readonly HashSet<string> _knownGaps = new(StringComparer.Ordinal);
    private EventDetectionCoverage? _coverage;
    private bool _undeclared;
    private long _incompleteCount;

    /// <summary>How many findings were counted, incomplete rules included.</summary>
    public long Count { get; private set; }

    /// <summary>Counts one finding.</summary>
    /// <param name="finding">Finding to count.</param>
    public void Add(EventDetectionFinding finding) {
        if (finding == null) { throw new ArgumentNullException(nameof(finding)); }
        Count++;
        Add(finding.Coverage);
        if (finding.Status != EventDetectionFindingStatus.Matched) {
            _incompleteCount++;
            if (_incomplete.Count < 5) {
                _incomplete.Add(finding.Title + ": " + EventViewText.OneLine(finding.CompletenessDiagnostic ?? finding.Explanation));
            }
            return;
        }
        _severities[(int)finding.Severity]++;
        EventWeight weight = Weight(finding.Severity);
        _activity.Add(finding.StartTimeUtc, weight);
        foreach (string tactic in EventViewFindings.Tactics(finding)) { _tactics.Add(tactic, weight); }
        foreach (string computer in finding.Evidence.Select(static item => item.SourceComputer).Distinct(StringComparer.OrdinalIgnoreCase)) {
            _computers.Add(computer, weight);
        }
        Dictionary<string, EventValueCounts> entities = weight == EventWeight.Other ? _minorEntities : _entities;
        foreach (KeyValuePair<string, string> entity in finding.Entities) {
            if (EventViewFindings.IsComputer(entity.Key)) { continue; }
            if (!entities.TryGetValue(entity.Key, out EventValueCounts? counts)) {
                if (entities.Count >= 20) { continue; }
                entities.Add(entity.Key, counts = new EventValueCounts());
            }
            counts.Add(EventViewText.Value(entity.Value), weight);
        }
        if (!_rules.TryGetValue(finding.RuleId, out RuleCount? rule)) {
            if (_rules.Count >= MaximumRules) { return; }
            _rules.Add(finding.RuleId, rule = new RuleCount(finding));
        }
        rule.Add(finding);
    }

    /// <summary>Remembers what the rules could not read. A rule can match although a part is missing.</summary>
    /// <param name="coverage">Coverage of a finding or of the whole run.</param>
    public void Add(EventDetectionCoverage? coverage) {
        // The findings of one run share their coverage.
        if (coverage == null || ReferenceEquals(coverage, _coverage)) { return; }
        _coverage = coverage;
        _undeclared |= !coverage.IsDeclared;
        foreach (string gap in EventConsoleViews.Gaps(coverage)) {
            if (_knownGaps.Count < 1000 && _knownGaps.Add(gap)) { _gaps.Add(gap); }
        }
    }

    /// <summary>Builds the summary, without the findings themselves.</summary>
    /// <returns>The frame.</returns>
    public DashboardFrame Build() => Complete(Start());

    /// <summary>Adds what was not read below everything else.</summary>
    internal DashboardFrame Complete(DashboardFrame frame) => EventConsoleViews.Notes(frame, _gaps);

    internal static EventWeight Weight(EventDetectionSeverity severity) => severity >= EventDetectionSeverity.High ? EventWeight.Serious
        : severity == EventDetectionSeverity.Medium ? EventWeight.Warning : EventWeight.Other;

    /// <param name="findings">Rows of findings to show first.</param>
    /// <param name="note">Text below them, such as how many there are in all.</param>
    internal DashboardFrame Start(Table? findings = null, string? note = null) {
        long matched = Count - _incompleteCount;
        DashboardFrame frame = Ui.DashboardFrame("Detections").Fact(DisplayText.Count(matched, "finding"));
        if (_rules.Count > 0) { frame.Fact(DisplayText.Count(_rules.Count, "rule")); }
        if (_computers.Distinct == 1) { frame.Fact(_computers.Top(1)[0].Key); }
        if (_computers.Distinct > 1) { frame.Fact(_computers.Total("computer")); }
        State(frame, EventDetectionSeverity.Critical, HealthState.Critical, "critical");
        State(frame, EventDetectionSeverity.High, HealthState.Failing, "high");
        State(frame, EventDetectionSeverity.Medium, HealthState.Warning, "medium");
        long minor = _severities[(int)EventDetectionSeverity.Low] + _severities[(int)EventDetectionSeverity.Informational];
        if (minor > 0 && minor < matched) { frame.Fact(minor.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " low or informational"); }
        if (_incompleteCount > 0) { frame.State(HealthState.Unknown, _incompleteCount, "not evaluated completely"); }
        // Events from the pipeline never state what should have been read. That is unknown, not a problem.
        if (_gaps.Count > 0) { frame.State(HealthState.Warning, 1, "incomplete"); }
        else if (_undeclared) { frame.Fact("coverage unknown"); }
        else if (Count == 0) { frame.State(HealthState.Healthy, 0, "findings"); }

        if (findings != null) {
            frame.Section(matched > EventViewFindings.ListLimit ? "Most serious findings" : "Findings", content => {
                content.Add(findings);
                if (note != null) { content.Add(TextBlock.Plain(note, ThemeToken.Muted)); }
            }, static section => section.FullWidth = true);
        }
        if (matched >= 10 && _activity.HasPeriod) {
            frame.Section("Activity", content => content.Add(new EventTimeline(_activity, new[] { "critical or high", "medium", "low or informational" })), static section => section.FullWidth = true);
        }
        if (matched > EventViewFindings.ListLimit) { frame.Section("Rules", content => AddRules(content), static section => section.FullWidth = true); }
        bool some = _entities.Count > 0 && _minorEntities.Count > 0;
        foreach (KeyValuePair<string, EventValueCounts> entity in (_entities.Count > 0 ? _entities : _minorEntities).OrderByDescending(static item => item.Value.Distinct).Take(3)) {
            Breakdown(frame, EventViewColumns.Heading(entity.Key), entity.Value, some ? "medium and above" : null);
        }
        Breakdown(frame, "ATT&CK tactic", _tactics);
        Breakdown(frame, "Computer", _computers);
        if (_incomplete.Count > 0) {
            frame.Section("Not evaluated completely", content => {
                foreach (string reason in _incomplete) { content.Add(TextBlock.Plain(reason, ThemeToken.Muted)); }
                if (_incompleteCount > _incomplete.Count) { content.Add(TextBlock.Plain("+" + (_incompleteCount - _incomplete.Count) + " more", ThemeToken.Muted)); }
            }, static section => section.FullWidth = true);
        }
        return frame;
    }

    private void AddRules(ContentBuilder content) {
        RuleCount[] ordered = _rules.Values.OrderByDescending(static rule => rule.Severity).ThenByDescending(static rule => rule.Count).ToArray();
        Table table = EventViewFindings.NewTable();
        table.Column(new TableColumn("Severity") { Priority = 100, MinWidth = 10 });
        table.Column(new TableColumn("Rule") { IsKey = true, Priority = 95, MinWidth = 20, Flexible = true });
        table.Column(new TableColumn("Findings") { Priority = 90, MinWidth = 8, Alignment = HorizontalAlignment.Right });
        bool strips = _activity.HasPeriod;
        if (strips) { table.Column(new TableColumn("Over time") { Priority = 75, MinWidth = EventConsoleViews.StripParts, Presenter = new EventStrip.Presenter() }); }
        table.Column(new TableColumn("Last") { Priority = 70, MinWidth = 19 });
        table.Column(new TableColumn("ATT&CK") { Priority = 40, MinWidth = 9, MaxWidth = 24 });
        foreach (RuleCount rule in ordered.Take(20)) {
            var cells = new List<TableCell> { EventViewFindings.Severity(rule.Severity), EventViewText.Cell(rule.Title), new(rule.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)) };
            if (strips) {
                cells.Add(TableCell.FromValue(EventStrip.Bars(rule.Activity.Totals(_activity.First!.Value, _activity.Last!.Value, EventConsoleViews.StripParts),
                    Weight(rule.Severity) switch { EventWeight.Serious => ThemeToken.Fail, EventWeight.Warning => ThemeToken.Warn, _ => ThemeToken.Series1 })));
            }
            cells.Add(new TableCell(EventViewText.Time(rule.Last)));
            cells.Add(EventViewText.Cell(rule.Techniques));
            table.Row(cells.ToArray());
        }
        content.Add(table);
        if (ordered.Length > 20) { content.Add(TextBlock.Plain("+" + DisplayText.Count(ordered.Length - 20, "more rule"), ThemeToken.Muted)); }
        RuleCount noisiest = ordered.OrderByDescending(static rule => rule.Count).First();
        long all = ordered.Sum(static rule => rule.Count);
        if (ordered.Length > 1 && noisiest.Count >= 100 && noisiest.Count * 2 > all) {
            content.Add(TextBlock.Plain($"{(int)(noisiest.Count * 100 / all)}% of the findings come from one rule: {noisiest.Title}", ThemeToken.Muted));
        }
    }

    private void State(DashboardFrame frame, EventDetectionSeverity severity, HealthState state, string word) {
        long count = _severities[(int)severity];
        if (count > 0) { frame.State(state, count, word); }
    }

    private static void Breakdown(DashboardFrame frame, string title, EventValueCounts counts, string? fact = null) {
        if (counts.Distinct < 2) { return; }
        frame.Section(title, content => counts.Chart(content, mostly: false), section => { if (fact != null) { section.Fact(fact); } });
    }

    private sealed class RuleCount {
        internal RuleCount(EventDetectionFinding finding) {
            Title = finding.Title;
            Severity = finding.Severity;
            Techniques = EventViewFindings.Techniques(finding);
        }

        internal string Title { get; }
        internal EventDetectionSeverity Severity { get; private set; }
        internal string Techniques { get; }
        internal EventActivity Activity { get; } = new(500);
        internal long Count { get; private set; }
        internal DateTime Last { get; private set; }

        internal void Add(EventDetectionFinding finding) {
            Count++;
            Activity.Add(finding.StartTimeUtc);
            if (finding.Severity > Severity) { Severity = finding.Severity; }
            if (finding.EndTimeUtc > Last) { Last = finding.EndTimeUtc; }
        }
    }
}

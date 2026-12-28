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
    private readonly Dictionary<string, EventValueCounts> _entities = new(StringComparer.OrdinalIgnoreCase);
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
        _activity.Add(finding.StartTimeUtc);
        foreach (string computer in finding.Evidence.Select(static item => item.SourceComputer).Distinct(StringComparer.OrdinalIgnoreCase)) {
            _computers.Add(computer);
        }
        foreach (KeyValuePair<string, string> entity in finding.Entities) {
            if (EventViewFindings.IsComputer(entity.Key)) { continue; }
            if (!_entities.TryGetValue(entity.Key, out EventValueCounts? counts)) {
                if (_entities.Count >= 20) { continue; }
                _entities.Add(entity.Key, counts = new EventValueCounts());
            }
            counts.Add(EventViewText.Value(entity.Value));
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

    internal DashboardFrame Start() {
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

        double[] activity = _activity.Parts(48);
        if (matched >= 10 && activity.Length > 1) {
            frame.Section("Activity", content => content.Add(new Sparkline { ShowLatest = false }.Values(activity)), static section => section.FullWidth = true);
        }
        if (matched > EventViewFindings.ListLimit) { frame.Section("Rules", content => AddRules(content), static section => section.FullWidth = true); }
        foreach (KeyValuePair<string, EventValueCounts> entity in _entities.OrderByDescending(static item => item.Value.Distinct).Take(3)) {
            Breakdown(frame, EventViewColumns.Heading(entity.Key), entity.Value);
        }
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
        table.Column(new TableColumn("Last") { Priority = 70, MinWidth = 19 });
        table.Column(new TableColumn("ATT&CK") { Priority = 40, MinWidth = 9, MaxWidth = 24 });
        foreach (RuleCount rule in ordered.Take(20)) {
            table.Row(EventViewFindings.Severity(rule.Severity), EventViewText.Cell(rule.Title),
                new TableCell(rule.Count.ToString("N0", System.Globalization.CultureInfo.CurrentCulture)),
                new TableCell(EventViewText.Time(rule.Last)), EventViewText.Cell(rule.Techniques));
        }
        content.Add(table);
        if (ordered.Length > 20) { content.Add(TextBlock.Plain("+" + DisplayText.Count(ordered.Length - 20, "more rule"), ThemeToken.Muted)); }
    }

    private void State(DashboardFrame frame, EventDetectionSeverity severity, HealthState state, string word) {
        long count = _severities[(int)severity];
        if (count > 0) { frame.State(state, count, word); }
    }

    private static void Breakdown(DashboardFrame frame, string title, EventValueCounts counts) {
        if (counts.Distinct < 2) { return; }
        frame.Section(title, content => {
            var distribution = new Distribution { BarWidth = 14 };
            foreach (KeyValuePair<string, long> item in counts.Top(5)) { distribution.Add(item.Key, item.Value); }
            content.Add(distribution);
            if (counts.Distinct > 5) { content.Add(TextBlock.Plain("+" + DisplayText.Count(counts.Distinct - 5, "other", "others"), ThemeToken.Muted)); }
        });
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
        internal long Count { get; private set; }
        internal DateTime Last { get; private set; }

        internal void Add(EventDetectionFinding finding) {
            Count++;
            if (finding.Severity > Severity) { Severity = finding.Severity; }
            if (finding.EndTimeUtc > Last) { Last = finding.EndTimeUtc; }
        }
    }
}

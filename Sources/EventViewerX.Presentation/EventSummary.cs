using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Presenters;

namespace EventViewerX.Presentation;

/// <summary>What many events have in common. Holds counts only, so it can follow a result of any length.</summary>
public sealed class EventSummary {
    private const int BreakdownFrom = 10;
    private readonly EventActivity _activity = new();
    private readonly EventValueCounts _computers = new();
    private readonly EventValueCounts _identifiers = new();
    private Dictionary<string, EventValueCounts>? _fields;
    private EventViewColumns? _columns;
    private string _title = "Events";
    private bool _typed;
    private long _failedAudits;
    private long _errors;
    private long _warnings;

    /// <summary>How many events were counted.</summary>
    public long Count { get; private set; }

    /// <summary>With one computer, the header names it. With more, every row has to.</summary>
    internal bool HasSeveralComputers => _computers.Distinct > 1;

    /// <summary>Counts the events of one part of a result.</summary>
    /// <param name="section">Report section whose rows are counted.</param>
    public void Add(EventReportSection section) {
        if (section == null) { throw new ArgumentNullException(nameof(section)); }
        if (_columns == null) {
            _typed = section.Kind != EventReportSectionKind.Generic;
            _title = _typed ? section.DisplayName : "Events";
            _columns = EventConsoleViews.ColumnsOf(section);
            _fields = _columns.Breakdowns.ToDictionary(static column => column.Name, static _ => new EventValueCounts());
        }
        foreach (EventReportRow row in section.Rows) { Add(row); }
    }

    private void Add(EventReportRow row) {
        Count++;
        EventWeight weight = Weight(row);
        _activity.Add(row.TimeCreated, weight);
        _computers.Add(row.SourceComputer, weight);
        if (row.LevelValue is 1 or 2) { _errors++; } else if (row.LevelValue == 3) { _warnings++; } else if (row.AuditSucceeded == false) { _failedAudits++; }
        if (!_typed) {
            _identifiers.Add(row.EventId.ToString(System.Globalization.CultureInfo.InvariantCulture).PadRight(6) + EventViewText.Provider(row.Provider), weight);
            return;
        }
        foreach (KeyValuePair<string, EventValueCounts> field in _fields!) {
            field.Value.Add(EventViewValues.Group(row, field.Key), weight);
        }
    }

    internal static EventWeight Weight(EventReportRow row) => row.LevelValue is 1 or 2 || row.AuditSucceeded == false ? EventWeight.Serious
        : row.LevelValue == 3 ? EventWeight.Warning : EventWeight.Other;

    /// <summary>Builds the summary, without the events themselves.</summary>
    /// <returns>The frame.</returns>
    public DashboardFrame Build() {
        DashboardFrame frame = Ui.DashboardFrame(_title).Fact(DisplayText.Count(Count, "event"));
        if (_computers.Distinct == 1) { frame.Fact(_computers.Top(1)[0].Key); }
        if (_computers.Distinct > 1) { frame.Fact(_computers.Total("computer")); }
        if (_activity.First is DateTime first && _activity.Last is DateTime last) {
            frame.Fact(EventViewText.Period(first, last));
        }
        // The table leaves out an action that never differs.
        if (Count > 1 && _fields != null && _fields.TryGetValue("Action", out EventValueCounts? actions) && actions.Distinct == 1 && actions.Top(1)[0] is { Key.Length: < 25 } action && action.Value == Count) {
            frame.Fact(action.Key);
        }
        if (_errors > 0) { frame.State(HealthState.Failing, _errors, _errors == 1 ? "error" : "errors"); }
        if (_warnings > 0) { frame.State(HealthState.Warning, _warnings, _warnings == 1 ? "warning" : "warnings"); }
        if (_failedAudits > 0) { frame.State(HealthState.Failing, _failedAudits, _failedAudits == 1 ? "failed audit" : "failed audits"); }
        if (Count >= BreakdownFrom) { AddBreakdowns(frame); }
        return frame;
    }

    /// <summary>What the parts of the activity chart are called.</summary>
    internal string[] WeightNames => new[] { _failedAudits == 0 ? "errors" : _errors == 0 ? "failed" : "errors and failed", "warnings", "other events" };

    internal EventActivity Activity => _activity;

    /// <summary>The values worth counting, each with a heading: who, what and from where.</summary>
    internal IEnumerable<KeyValuePair<string, EventValueCounts>> Breakdowns() {
        if (!_typed) { yield return new KeyValuePair<string, EventValueCounts>("Event", _identifiers); }
        foreach (EventViewColumn column in _columns?.Breakdowns ?? Array.Empty<EventViewColumn>()) {
            yield return new KeyValuePair<string, EventValueCounts>(column.Heading, _fields![column.Name]);
        }
        yield return new KeyValuePair<string, EventValueCounts>("Computer", _computers);
    }

    private void AddBreakdowns(DashboardFrame frame) {
        if (_activity.HasPeriod) {
            frame.Section("Activity", content => content.Add(new EventTimeline(_activity, WeightNames)), static section => section.FullWidth = true);
        }
        foreach (KeyValuePair<string, EventValueCounts> breakdown in Breakdowns()) {
            // One value for every event, or a different one for each, says nothing about what stands out.
            if (breakdown.Value.Distinct < 2 || breakdown.Value.Top(1)[0].Value < 2) { continue; }
            frame.Section(breakdown.Key, content => breakdown.Value.Chart(content));
        }
    }
}

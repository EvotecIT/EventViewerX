namespace EventViewerX.Reporting;

/// <summary>What a rule says about the events it grouped.</summary>
internal sealed class EventIssueText {
    internal string Title { get; set; } = string.Empty;
    internal EventDetectionSeverity Severity { get; set; } = EventDetectionSeverity.Medium;
    /// <summary>How sure the rule is, from 0 to 100. Only detection rules are ever unsure.</summary>
    internal int Confidence { get; set; } = 100;
    internal string Impact { get; set; } = string.Empty;
    internal string LikelyCause { get; set; } = string.Empty;
    internal List<string> NextSteps { get; } = new();
    internal List<EventReportIssueFact> Evidence { get; } = new();

    private string? _waitStep;

    internal void Step(string text) => NextSteps.Add(text);

    /// <summary>Adds a step that only makes sense until it works again.</summary>
    internal void WaitStep(string text) => NextSteps.Add(_waitStep = text);

    internal void RemoveWaitStep() {
        if (_waitStep != null) {
            NextSteps.Remove(_waitStep);
        }
    }

    internal void Fact(string label, string? value) {
        if (!string.IsNullOrWhiteSpace(value)) {
            Evidence.Add(new EventReportIssueFact(label, value!));
        }
    }
}
namespace EventViewerX;

/// <summary>Materialized result returned by a bounded dry run or fixture test.</summary>
public sealed class EventDetectionExecutionResult {
    internal EventDetectionExecutionResult(
        IReadOnlyList<EventObservation> observations,
        IReadOnlyList<EventDetectionFinding> findings,
        EventDetectionCoverage coverage) {

        Observations = Array.AsReadOnly(observations.ToArray());
        Findings = Array.AsReadOnly(findings.ToArray());
        Coverage = coverage;
    }

    /// <summary>
    /// Keeps what belongs to a time window. Earlier events may have been needed to find something that ends within it, so
    /// the window is applied after the evaluation.
    /// </summary>
    internal EventDetectionExecutionResult From(DateTime? startUtc) => !startUtc.HasValue ? this : new(
        Observations.Where(observation => observation.EventTimeUtc >= startUtc.Value).ToArray(),
        Findings.Where(finding => finding.Status != EventDetectionFindingStatus.Matched || finding.EndTimeUtc >= startUtc.Value).ToArray(),
        Coverage);

    /// <summary>Number of observations evaluated.</summary>
    public long ObservationCount => Observations.Count;
    /// <summary>Canonical observations in deterministic evaluation order.</summary>
    public IReadOnlyList<EventObservation> Observations { get; }
    /// <summary>Matched, incomplete, and error findings.</summary>
    public IReadOnlyList<EventDetectionFinding> Findings { get; }
    /// <summary>Expected and observed data-source coverage for the execution window.</summary>
    public EventDetectionCoverage Coverage { get; }
    /// <summary>Whether rule evaluation completed without incomplete or error outcomes.</summary>
    public bool IsEvaluationComplete => Findings.All(static finding => finding.Status == EventDetectionFindingStatus.Matched);
    /// <summary>Whether both rule evaluation and declared collection coverage are complete.</summary>
    public bool IsComplete => Coverage.IsComplete && IsEvaluationComplete;
}

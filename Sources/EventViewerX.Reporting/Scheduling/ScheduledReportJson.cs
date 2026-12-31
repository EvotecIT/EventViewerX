using System.Text.Json;
using System.Text.Json.Serialization;

namespace EventViewerX.Reporting.Scheduling;

[JsonSourceGenerationOptions(
    GenerationMode = JsonSourceGenerationMode.Metadata,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    UseStringEnumConverter = true,
    WriteIndented = true)]
[JsonSerializable(typeof(ScheduledReportPlan))]
[JsonSerializable(typeof(ScheduledReportRunResult))]
[JsonSerializable(typeof(ScheduledReportProgress))]
internal partial class ScheduledReportJsonContext : JsonSerializerContext { }

/// <summary>What has to be remembered beside the positions in the logs.</summary>
internal sealed class ScheduledReportProgress {
    /// <summary>End of the period that each delivery had last.</summary>
    public Dictionary<string, DateTime> CoveredUntilUtc { get; set; } = new();

    /// <summary>
    /// Since when a log without a position waits to be read. Otherwise a server that is off for days when the report is
    /// new would only bring the events of the last period.
    /// </summary>
    public Dictionary<string, DateTime> WaitingSinceUtc {
        get => _waitingSinceUtc;
        set {
            // Computer names have no case, like the names of the positions. Of two entries the earlier one counts.
            _waitingSinceUtc = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, DateTime> item in (value ?? new()).OrderByDescending(static item => item.Value)) {
                _waitingSinceUtc[item.Key] = item.Value;
            }
        }
    }

    private Dictionary<string, DateTime> _waitingSinceUtc = new(StringComparer.OrdinalIgnoreCase);
}

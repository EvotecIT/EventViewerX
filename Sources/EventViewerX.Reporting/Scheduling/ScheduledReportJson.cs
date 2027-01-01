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
[JsonSerializable(typeof(ScheduledReportMailSetting[]))]
[JsonSerializable(typeof(MailozaurrJob))]
[JsonSerializable(typeof(MailozaurrAnswer))]
internal partial class ScheduledReportJsonContext : JsonSerializerContext { }

/// <summary>How far each delivery of a report has come. All of it is in one file, so it is saved completely or not at all.</summary>
internal sealed class ScheduledReportProgress {
    private Dictionary<string, ScheduledReportDeliveryProgress> _deliveries = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The folder, the email, and each address that still waits for an email that the others already have.</summary>
    public Dictionary<string, ScheduledReportDeliveryProgress> Deliveries {
        get => _deliveries;
        set => _deliveries = new(value, StringComparer.OrdinalIgnoreCase);
    }
}

/// <summary>How far one delivery has come.</summary>
internal sealed class ScheduledReportDeliveryProgress {
    private Dictionary<string, ScheduledReportLogProgress> _logs = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>End of the period that the delivery had last. Until something arrives, it is the start of the first period.</summary>
    public DateTime CoveredUntilUtc { get; set; }

    /// <summary>Position in each log. Names of computers have no case.</summary>
    public Dictionary<string, ScheduledReportLogProgress> Logs {
        get => _logs;
        set => _logs = new(value, StringComparer.OrdinalIgnoreCase);
    }

    internal ScheduledReportDeliveryProgress Copy() => new() { CoveredUntilUtc = CoveredUntilUtc, Logs = Logs };

    internal bool HasSamePositions(ScheduledReportDeliveryProgress other) => Logs.Count == other.Logs.Count &&
        Logs.All(item => other.Logs.TryGetValue(item.Key, out ScheduledReportLogProgress? log) && log.Equals(item.Value));
}

/// <summary>The last event of a log that was delivered. Without a position, the log was empty and everything in it is new.</summary>
internal sealed record ScheduledReportLogProgress {
    /// <summary>Since when events are wanted from a log that wasn't read yet.</summary>
    public DateTime? WaitingSinceUtc { get; set; }

    /// <summary>Position of the event.</summary>
    public long? Position { get; set; }

    /// <summary>Tells the event apart from another one that has the same position after the log was cleared.</summary>
    public string? Identity { get; set; }
}

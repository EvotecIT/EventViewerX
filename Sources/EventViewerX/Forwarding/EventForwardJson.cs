using System.Text.Json;
using EventViewerX.Exports;

namespace EventViewerX.Forwarding;

/// <summary>
/// JSON records shared by the targets. The writer escapes everything outside ASCII, so a record is always one line of
/// ASCII text and can be placed in any syslog framing.
/// </summary>
internal sealed class EventForwardJson : IDisposable {
    private readonly List<string> _dataKeys = new();
    private readonly Utf8JsonWriter _writer = new(Stream.Null);

    internal Utf8JsonWriter Start(MemoryStream output) {
        _writer.Reset(output);
        return _writer;
    }

    internal void WriteEvent(Utf8JsonWriter writer, EventObject source, EventForwardDetail detail) {
        writer.WriteStartObject();
        if (source.TimeCreated != DateTime.MinValue) {
            writer.WriteString("timeCreated", source.TimeCreated.ToUniversalTime());
        }
        WriteText(writer, "computer", source.MachineName);
        WriteText(writer, "logName", source.LogName);
        if (source.RecordId.HasValue) writer.WriteNumber("recordId", source.RecordId.Value);
        writer.WriteNumber("eventId", source.Id);
        WriteText(writer, "providerName", source.ProviderName);
        if (source.Level.HasValue) writer.WriteNumber("level", source.Level.Value);
        WriteText(writer, "levelDisplayName", source.LevelDisplayName);
        if (source.Task.HasValue) writer.WriteNumber("task", source.Task.Value);
        WriteText(writer, "taskDisplayName", source.TaskDisplayName);
        if (source.Opcode.HasValue) writer.WriteNumber("opcode", source.Opcode.Value);
        if (source.Keywords.HasValue) {
            // The high bits do not fit in the number type of many receivers.
            writer.WriteString("keywords", "0x" + source.Keywords.Value.ToString("x"));
        }
        if (source.ProcessId.HasValue) writer.WriteNumber("processId", source.ProcessId.Value);
        if (source.ThreadId.HasValue) writer.WriteNumber("threadId", source.ThreadId.Value);
        WriteText(writer, "userId", GetUserId(source));
        if (source.ActivityId.HasValue) writer.WriteString("activityId", source.ActivityId.Value);
        if (detail != EventForwardDetail.WithoutMessage) {
            WriteText(writer, "message", source.Message);
        } else {
            writer.WriteBoolean("messageOmitted", true);
        }
        writer.WritePropertyName("data");
        WriteData(writer, source);
        if (detail == EventForwardDetail.WithXml) {
            WriteText(writer, "xml", source.XMLData);
        }
        writer.WriteEndObject();
    }

    internal void WriteData(Utf8JsonWriter writer, EventObject source) {
        if (source.Data.Count > 0 || source.Properties.Count == 0) {
            EventJsonFields.WriteData(writer, source.Data, _dataKeys);
        } else {
            EventJsonFields.WriteProperties(writer, source.Properties);
        }
    }

    internal static void WriteFinding(Utf8JsonWriter writer, EventDetectionFinding finding) =>
        writer.WriteRawValue(EventAnalysisJson.Serialize(finding), skipInputValidation: true);

    internal static string GetUserId(EventObject source) => source.UserId?.Value ?? source.UserIdText ?? string.Empty;

    internal static string GetComputer(EventDetectionFinding finding) {
        string? computer = finding.Evidence.Count == 0 ? null : finding.Evidence[0].SourceComputer;
        return string.IsNullOrWhiteSpace(computer) ? Environment.MachineName : computer!;
    }

    internal static void WriteText(Utf8JsonWriter writer, string name, string? value) {
        if (!string.IsNullOrEmpty(value)) {
            writer.WriteString(name, value);
        }
    }

    public void Dispose() => _writer.Dispose();
}

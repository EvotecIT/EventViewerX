using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace EventViewerX;

// Shared durable evidence representation for investigations and correlation checkpoints.
// Runtime type names from a document are never used to load assemblies.
internal sealed class EventObservationSnapshot {
    public string Identity { get; set; } = string.Empty;
    public string TypeName { get; set; } = string.Empty;
    public string Collector { get; set; } = string.Empty;
    public string Container { get; set; } = string.Empty;
    public EventLogQuerySourceKind SourceKind { get; set; }
    public DateTime ReceivedUtc { get; set; }
    public DateTime ProcessedUtc { get; set; }
    public SavedEventRecord Source { get; set; } = new();
    public Dictionary<string, EventAnalysisValue> Fields { get; set; } = new();
    /// <summary>The fields of the same event as its other types. Only an investigation keeps them, to check every rule again.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, Dictionary<string, EventAnalysisValue>>? OtherTypes { get; set; }

    /// <summary>Captures an observation that a rule already selected.</summary>
    internal static EventObservationSnapshot Capture(EventObservation observation) => Capture(observation, includeOtherTypes: false);

    internal static EventObservationSnapshot Capture(EventObservation observation, bool includeOtherTypes) {
        EventObject source = observation.SourceEvent;
        return new EventObservationSnapshot {
            Identity = observation.Identity, TypeName = observation.TypeName,
            Collector = observation.CollectorComputer, Container = observation.ContainerLog,
            SourceKind = source.QuerySourceKind, ReceivedUtc = observation.ReceivedTimeUtc, ProcessedUtc = observation.ProcessedTimeUtc,
            Source = new SavedEventRecord {
                ProviderName = source.ProviderName, ProviderId = source.ProviderId, EventId = source.Id,
                Qualifiers = ushort.TryParse(source.Qualifiers, NumberStyles.None, CultureInfo.InvariantCulture, out ushort qualifiers) ? qualifiers : null,
                RecordId = source.RecordId, Channel = source.OriginalLogName, Computer = source.SourceComputer,
                TimeCreatedUtc = observation.EventTimeUtc, Level = source.Level, Version = source.Version,
                Task = source.Task, Opcode = source.Opcode, Keywords = source.Keywords, ProcessId = source.ProcessId,
                ThreadId = source.ThreadId, ActivityId = source.ActivityId, RelatedActivityId = source.RelatedActivityId,
                UserId = source.UserIdText, RawXml = source.XMLData, Data = new Dictionary<string, string>(source.Data),
                Message = source.Message, MessageCulture = source.MessageCulture,
                MessageRenderStatus = source.MessageRenderStatus, MessageRenderErrorCode = source.MessageRenderErrorCode
            },
            Fields = CaptureFields(observation),
            OtherTypes = includeOtherTypes && observation.OtherTypes.Count > 0
                ? observation.OtherTypes.ToDictionary(static other => other.TypeName, CaptureFields, StringComparer.Ordinal)
                : null
        };
    }

    private static Dictionary<string, EventAnalysisValue> CaptureFields(EventObservation observation) =>
        observation.Fields.ToDictionary(static item => item.Key, static item => EventAnalysisValue.Capture(item.Value), StringComparer.OrdinalIgnoreCase);

    internal EventObservation Restore() {
        if (Source == null || Fields == null || ReceivedUtc.Kind != DateTimeKind.Utc || ProcessedUtc.Kind != DateTimeKind.Utc ||
            Source.TimeCreatedUtc.Kind != DateTimeKind.Utc || !Enum.IsDefined(typeof(EventLogQuerySourceKind), SourceKind)) {
            throw new InvalidDataException("Invalid durable observation metadata.");
        }
        EventObject source = Source.ToEventObject(Container, EventReadMode.Full);
        source.QueriedMachine = Collector;
        source.QuerySourceKind = SourceKind;
        EventObservation observation = Restore(CurrentTypeName(), Fields);
        if (OtherTypes != null) {
            observation.OtherTypes = OtherTypes.Select(other => Restore(other.Key, other.Value)).ToArray();
        }
        return observation;

        EventObservation Restore(string typeName, Dictionary<string, EventAnalysisValue> fields) => EventObservation.Restore(source, Identity, typeName,
            fields.ToDictionary(static item => item.Key, static item => item.Value.Restore(), StringComparer.OrdinalIgnoreCase), ReceivedUtc, ProcessedUtc);
    }

    // Version 5.0.0 saved these built-in types under another name, which a custom definition can have as well. Only a
    // built-in type also saved its priority. The store always used the current names.
    private string CurrentTypeName() => !Fields.ContainsKey(nameof(EventRuleBase.MatchPriority)) ? TypeName : TypeName switch {
        "ADUserChange" => nameof(EventType.ADUserCreateChange),
        "ADUsersStatus" => nameof(EventType.ADUserStatus),
        "ADComputerChange" => nameof(EventType.ADComputerCreateChange),
        "VmCheckpointCreated" => nameof(EventType.HyperVCheckpointCreated),
        string name => name
    };
}

internal sealed class EventAnalysisValue {
    private static readonly Dictionary<string, Type> Scalars = new[] { typeof(string), typeof(bool), typeof(byte), typeof(sbyte),
        typeof(short), typeof(ushort), typeof(int), typeof(uint), typeof(long), typeof(ulong), typeof(float), typeof(double),
        typeof(decimal), typeof(char), typeof(DateTime), typeof(DateTimeOffset), typeof(TimeSpan), typeof(Guid), typeof(byte[]) }
        .ToDictionary(type => type.FullName!, type => type, StringComparer.Ordinal);
    public string Type { get; set; } = "null";
    public JsonElement Value { get; set; }
    public EventAnalysisValue[]? Items { get; set; }

    internal static EventAnalysisValue Capture(object? value) {
        if (value == null) { return new EventAnalysisValue { Value = EventJson.SerializeToElement<object?>(null) }; }
        Type type = value.GetType();
        string name = type.FullName!;
        if (Scalars.ContainsKey(name) || (type.IsEnum && type.Assembly == typeof(EventObject).Assembly)) {
            return new EventAnalysisValue { Type = name, Value = EventJson.SerializeToElement(value, type) };
        }
        if (value is System.Net.IPAddress address) {
            return new EventAnalysisValue { Type = "IPAddress", Value = EventJson.SerializeToElement(address.ToString()) };
        }
        if (value is System.Collections.IEnumerable values && value is not System.Collections.IDictionary) {
            return new EventAnalysisValue { Type = "array", Value = EventJson.SerializeToElement<object?>(null),
                Items = values.Cast<object?>().Select(Capture).ToArray() };
        }
        throw new NotSupportedException($"Durable observation field type '{name}' is not supported.");
    }

    internal object? Restore() {
        if (Type == "null") { return null; }
        if (Type == "array") { return (Items ?? throw new InvalidDataException("Missing array values.")).Select(item => item.Restore()).ToArray(); }
        if (Type == "IPAddress") { return System.Net.IPAddress.Parse(Value.GetString()!); }
        if (!Scalars.TryGetValue(Type, out Type? type)) {
            type = EventJsonContext.Default.GetTypeByName(Type);
            if (type == null || !type.IsEnum) { throw new InvalidDataException($"Unsupported durable field type '{Type}'."); }
        }
        return EventJson.Deserialize(Value.GetRawText(), type);
    }
}

namespace EventViewerX.Reporting;

/// <summary>A normalized event row shared by HTML, Excel, email, and transport adapters.</summary>
public sealed class EventReportRow {
    private static readonly HashSet<string> CommonFieldNames = new(
        typeof(EventReportRow).GetProperties()
            .Select(static property => property.Name)
            .Concat(new[] {
                "TypeName",
                "Id",
                "EventRecordId",
                "ProviderName",
                "SourceLogName",
                "LogName",
                "ContainerLogName",
                "MachineName",
                "Computer",
                "When",
                "LevelDisplayName"
            }),
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Event timestamp.</summary>
    public DateTime TimeCreated { get; set; }
    /// <summary>Stable source observation identity used by detection evidence and restart-safe correlation.</summary>
    public string ObservationIdentity { get; set; } = string.Empty;
    /// <summary>UTC time at which the event entered the collection or storage pipeline.</summary>
    public DateTime? ReceivedTimeUtc { get; set; }
    /// <summary>UTC time at which event processing began.</summary>
    public DateTime? ProcessedTimeUtc { get; set; }
    /// <summary>UTC time at which an optional durable store inserted this row.</summary>
    public DateTime? StoredTimeUtc { get; set; }
    /// <summary>Built-in type name or Generic.</summary>
    public string Type { get; set; } = string.Empty;
    /// <summary>Event identifier.</summary>
    public int EventId { get; set; }
    /// <summary>Event record identifier.</summary>
    public long? RecordId { get; set; }
    /// <summary>Provider name.</summary>
    public string Provider { get; set; } = string.Empty;
    /// <summary>Original source channel.</summary>
    public string SourceLog { get; set; } = string.Empty;
    /// <summary>Container channel or file.</summary>
    public string ContainerLog { get; set; } = string.Empty;
    /// <summary>Whether the original query read a live channel or an offline event-log file.</summary>
    public EventLogQuerySourceKind SourceKind { get; set; }
    /// <summary>Computer that emitted the event.</summary>
    public string SourceComputer { get; set; } = string.Empty;
    /// <summary>Direct target or collector from which the event was read.</summary>
    public string CollectorComputer { get; set; } = string.Empty;
    /// <summary>Level display name.</summary>
    public string Level { get; set; } = string.Empty;
    /// <summary>Numeric Windows event level used by exact predicates.</summary>
    public byte? LevelValue { get; set; }
    /// <summary>Whether Windows audited a success or a failure; null when the event isn't an audit record or its outcome isn't known.</summary>
    public bool? AuditSucceeded { get; set; }
    /// <summary>Windows system activity identifier used for same-producer causal grouping.</summary>
    public Guid? ActivityId { get; set; }
    /// <summary>Windows system related-activity identifier used for same-producer causal grouping.</summary>
    public Guid? RelatedActivityId { get; set; }
    /// <summary>Identifier of the process that emitted the event.</summary>
    public int? ProcessId { get; set; }
    /// <summary>Identifier of the thread that emitted the event.</summary>
    public int? ThreadId { get; set; }
    /// <summary>Rendered provider message.</summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>Type-specific projected values.</summary>
    public IReadOnlyDictionary<string, object?> Values { get; set; } = new Dictionary<string, object?>();

    /// <summary>The event itself: the one an occurrence row stands for, otherwise this row.</summary>
    internal EventReportRow Event => Represented ?? this;

    /// <summary>The original event behind an occurrence row, whose own values only describe the grouping.</summary>
    internal EventReportRow? Represented { get; set; }

    /// <summary>
    /// Deterministic canonical views of type-specific values. Raw evidence remains in <see cref="Values"/>.
    /// </summary>
    public IReadOnlyDictionary<string, EventNormalizedValue> NormalizedValues { get; internal set; } =
        new Dictionary<string, EventNormalizedValue>();

    /// <summary>Flattens common and type-specific fields for serialization and transport adapters.</summary>
    public IReadOnlyDictionary<string, object?> ToDictionary() {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) {
            [nameof(TimeCreated)] = TimeCreated,
            [nameof(ObservationIdentity)] = ObservationIdentity,
            [nameof(ReceivedTimeUtc)] = ReceivedTimeUtc,
            [nameof(ProcessedTimeUtc)] = ProcessedTimeUtc,
            [nameof(StoredTimeUtc)] = StoredTimeUtc,
            [nameof(Type)] = Type,
            [nameof(EventId)] = EventId,
            [nameof(RecordId)] = RecordId,
            [nameof(Provider)] = Provider,
            [nameof(SourceLog)] = SourceLog,
            [nameof(ContainerLog)] = ContainerLog,
            [nameof(SourceKind)] = SourceKind,
            [nameof(SourceComputer)] = SourceComputer,
            [nameof(CollectorComputer)] = CollectorComputer,
            [nameof(Level)] = Level,
            [nameof(LevelValue)] = LevelValue,
            [nameof(AuditSucceeded)] = AuditSucceeded,
            [nameof(ActivityId)] = ActivityId,
            [nameof(RelatedActivityId)] = RelatedActivityId,
            [nameof(ProcessId)] = ProcessId,
            [nameof(ThreadId)] = ThreadId,
            [nameof(Message)] = Message
        };
        foreach (KeyValuePair<string, object?> value in Values) {
            if (!result.ContainsKey(value.Key)) {
                result[value.Key] = value.Value;
            }
        }
        if (string.Equals(Type, "Generic", StringComparison.OrdinalIgnoreCase)) {
            foreach (KeyValuePair<string, object?> value in Values) {
                if (!IsCommonFieldName(value.Key)) {
                    continue;
                }
                result[AllocateProviderField(result, value.Key + ProviderFieldSuffix)] = value.Value;
            }
        }
        return result;
    }

    /// <summary>
    /// Flattens common fields and canonical type-specific values for grouping and aggregation.
    /// Use <see cref="ToDictionary()"/> when raw projected values are required.
    /// </summary>
    public IReadOnlyDictionary<string, object?> ToNormalizedDictionary() {
        var result = ToDictionary().ToDictionary(
            static item => item.Key,
            static item => item.Value,
            StringComparer.OrdinalIgnoreCase);
        AddCommonAliases(result);
        foreach (KeyValuePair<string, EventNormalizedValue> value in NormalizedValues) {
            if (string.Equals(Type, "Generic", StringComparison.OrdinalIgnoreCase) &&
                IsCommonFieldName(value.Key)) {
                continue;
            }
            result[value.Key] = value.Value.Value;
        }
        return result;
    }

    /// <summary>
    /// Flattens one homogeneous report section using canonical values while retaining the section's
    /// declared field contract.
    /// </summary>
    public IReadOnlyDictionary<string, object?> ToNormalizedDictionary(EventReportSection section) {
        if (section == null) {
            throw new ArgumentNullException(nameof(section));
        }
        var result = ToNormalizedDictionary().ToDictionary(
            static item => item.Key,
            static item => item.Value,
            StringComparer.OrdinalIgnoreCase);
        if (section.Kind == EventReportSectionKind.Generic) {
            return result;
        }
        foreach (EventReportColumn column in section.Columns) {
            result[column.Name] = NormalizedValues.TryGetValue(column.Name, out EventNormalizedValue? normalized)
                ? normalized.Value
                : Values.TryGetValue(column.Name, out object? value)
                    ? value
                    : null;
        }
        return result;
    }

    /// <summary>
    /// Flattens common and type-specific fields using one homogeneous report section as the output contract.
    /// Declared typed or custom fields take precedence over same-named native metadata; generic sections retain
    /// the native metadata contract.
    /// </summary>
    public IReadOnlyDictionary<string, object?> ToDictionary(EventReportSection section) {
        if (section == null) {
            throw new ArgumentNullException(nameof(section));
        }
        var result = ToDictionary().ToDictionary(
            static item => item.Key,
            static item => item.Value,
            StringComparer.OrdinalIgnoreCase);
        if (section.Kind == EventReportSectionKind.Generic) {
            return result;
        }
        foreach (EventReportColumn column in section.Columns) {
            result[column.Name] = Values.TryGetValue(column.Name, out object? value)
                ? value
                : null;
        }
        return result;
    }

    /// <summary>Flattens the row using the same field names and aliases as live typed predicates.</summary>
    public IReadOnlyDictionary<string, object?> ToPredicateDictionary() {
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, object?> value in ToDictionary()) {
            result[value.Key] = value.Value;
        }
        result["TypeName"] = Type;
        result["Id"] = EventId;
        result["EventRecordId"] = RecordId;
        result["ProviderName"] = Provider;
        result["SourceLogName"] = SourceLog;
        result["LogName"] = SourceLog;
        result["ContainerLogName"] = ContainerLog;
        result["MachineName"] = SourceComputer;
        result["Computer"] = SourceComputer;
        result["When"] = TimeCreated;
        result["Level"] = LevelValue.HasValue
            ? (EventViewerX.Level?)LevelValue.Value
            : null;
        result["LevelDisplayName"] = Level;
        foreach (KeyValuePair<string, object?> value in Values) {
            if (string.Equals(Type, "Generic", StringComparison.OrdinalIgnoreCase) &&
                IsCommonFieldName(value.Key)) {
                continue;
            }
            result[value.Key] = value.Value;
        }
        return result;
    }

    internal static bool IsCommonFieldName(string name) => CommonFieldNames.Contains(name);

    /// <summary>Ends the name of a value from the event data that has the name of a common field.</summary>
    internal const string ProviderFieldSuffix = "_ProviderField";

    /// <summary>Whether a value tells more than the common fields do. The data of a generic event always does.</summary>
    internal bool IsOwnField(string name) => string.Equals(Type, "Generic", StringComparison.OrdinalIgnoreCase) || !IsCommonFieldName(name);

    internal bool TryGetProviderField(string columnName, out string field, out object? value) {
        field = columnName.EndsWith(ProviderFieldSuffix, StringComparison.Ordinal)
            ? columnName.Substring(0, columnName.Length - ProviderFieldSuffix.Length)
            : string.Empty;
        value = null;
        return field.Length > 0 && IsCommonFieldName(field) && Values.TryGetValue(field, out value);
    }

    private static string AllocateProviderField(
        IReadOnlyDictionary<string, object?> values,
        string preferredName) {

        string name = preferredName;
        int suffix = 2;
        while (values.ContainsKey(name)) {
            name = preferredName + suffix.ToString(System.Globalization.CultureInfo.InvariantCulture);
            suffix++;
        }
        return name;
    }

    private void AddCommonAliases(IDictionary<string, object?> result) {
        result["TypeName"] = Type;
        result["Id"] = EventId;
        result["EventRecordId"] = RecordId;
        result["ProviderName"] = Provider;
        result["SourceLogName"] = SourceLog;
        result["LogName"] = SourceLog;
        result["ContainerLogName"] = ContainerLog;
        result["MachineName"] = SourceComputer;
        result["Computer"] = SourceComputer;
        result["When"] = TimeCreated;
        result["LevelDisplayName"] = Level;
    }

    /// <summary>Rows a report derives from events, such as findings, timeline steps and metrics, rather than events themselves.</summary>
    internal static bool IsDerived(string type) => type is "DetectionFinding" or "IncidentTimeline" or "DecisionMetric" or "EventOccurrence";
}

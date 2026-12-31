using System.Reflection;

namespace EventViewerX;

/// <summary>Canonical report-neutral event view consumed by detection and correlation engines.</summary>
public sealed class EventObservation {
    internal const string GenericTypeName = "Generic";
    private static readonly ConcurrentDictionary<Type, TypedMemberAccessor[]> TypedMemberAccessors = new();

    private string? _identity;
    private bool _isDeferred;
    // Create the typed fields again after they were dropped. The index is 0 for the first type of the event.
    private EventTypeProjectionPlan? _projection;
    private int _typeIndex;
    private EventObject? _sourceEvent;

    private EventObservation(
        EventObject source,
        string? identity,
        string typeName,
        DateTime receivedTimeUtc,
        DateTime processedTimeUtc,
        Dictionary<string, object?>? fields,
        ISavedEventData? data = null) {

        _sourceEvent = source;
        _identity = identity;
        TypeName = typeName;
        EventId = source.Id;
        RecordId = source.RecordId;
        ProviderName = source.ProviderName;
        SourceLog = source.OriginalLogName;
        ContainerLog = source.ContainerLogName;
        SourceComputer = source.SourceComputer;
        CollectorComputer = source.CollectorComputer;
        EventTimeUtc = source.TimeCreated.ToUniversalTime();
        ReceivedTimeUtc = receivedTimeUtc;
        ProcessedTimeUtc = processedTimeUtc;
        RuleFields = new EventObservationFields(this, data);
        if (fields != null) {
            RuleFields.Complete(fields);
        }
    }

    /// <summary>
    /// Creates an observation of an event without a typed projection. Its identity and fields are read from the event
    /// when they are first used, so the event must not change afterwards.
    /// <paramref name="data"/> stands in for the data of an event that a reader has not completed yet.
    /// </summary>
    internal static EventObservation CreateDeferred(EventObject source, ISavedEventData? data = null) {
        DateTime now = DateTime.UtcNow;
        return new EventObservation(source, identity: null, GenericTypeName, now, now, fields: null, data) { _isDeferred = true };
    }

    /// <summary>
    /// Creates an observation with the typed properties that the rules of a plan need. An event can be of several types,
    /// such as an installed service that is also a packet capture driver, and each rule asks for one of them.
    /// <paramref name="defersUntyped"/> creates an event without a type like <see cref="CreateDeferred"/> does.
    /// <paramref name="releasesTyped"/> lets <see cref="Compact"/> drop the typed fields too. They are created again
    /// from the event when something reads them, so the event must not change afterwards.
    /// </summary>
    internal static EventObservation Create(EventObject source, EventTypeProjectionPlan? projection, bool defersUntyped = false,
        bool releasesTyped = false) {
        EventTypeRecord? first = projection == null ? null : EventTypeCatalog.CreateEventRule(source, projection);
        if (first == null) {
            return defersUntyped ? CreateDeferred(source) : Create(source);
        }
        EventObservation observation = Create(source, first);
        observation.OtherTypes = EventTypeCatalog.CreateOtherEventRules(first, projection!)
            .Select(record => {
                releasesTyped &= !record.UsesLookups;
                return Create(source, record, observation.ReceivedTimeUtc, observation.ProcessedTimeUtc);
            })
            .ToArray();
        // The answer of a lookup can change, and an event must stay the same during an evaluation.
        if (releasesTyped && !first.UsesLookups) {
            observation._projection = projection;
            for (int index = 0; index < observation.OtherTypes.Count; index++) {
                observation.OtherTypes[index]._projection = projection;
                observation.OtherTypes[index]._typeIndex = index + 1;
            }
        }
        return observation;
    }

    /// <summary>Creates the fields of a typed observation again, or returns null for one without a type.</summary>
    internal IReadOnlyDictionary<string, object?>? RecreateTypedFields() {
        if (_projection == null) {
            return null;
        }
        EventTypeRecord record = EventTypeCatalog.CreateEventRule(SourceEvent, _projection)!;
        if (_typeIndex > 0) {
            record = EventTypeCatalog.CreateOtherEventRules(record, _projection)[_typeIndex - 1];
        }
        return Create(SourceEvent, record, ReceivedTimeUtc, ProcessedTimeUtc).RuleFields.All;
    }

    /// <summary>Creates a canonical observation from a raw event and optional typed projection.</summary>
    public static EventObservation Create(
        EventObject source,
        EventTypeRecord? typedRecord = null,
        DateTime? receivedTimeUtc = null,
        DateTime? processedTimeUtc = null) {

        if (source == null) {
            throw new ArgumentNullException(nameof(source));
        }
        if (typedRecord != null && !ReferenceEquals(typedRecord.SourceEvent, source)) {
            throw new ArgumentException("The typed record must be projected from the supplied source event.", nameof(typedRecord));
        }
        DateTime received = (receivedTimeUtc ?? DateTime.UtcNow).ToUniversalTime();
        DateTime processed = (processedTimeUtc ?? DateTime.UtcNow).ToUniversalTime();
        if (processed < received) {
            throw new ArgumentException("Processed time cannot be earlier than received time.", nameof(processedTimeUtc));
        }

        // Rules select events by the name of the type.
        string? candidateTypeName = typedRecord is IEventRule rule ? rule.Type.ToString() : typedRecord?.TypeName;
        string typeName = string.IsNullOrWhiteSpace(candidateTypeName)
            ? typedRecord?.GetType().Name ?? GenericTypeName
            : candidateTypeName!;
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> item in source.Data) {
            fields[item.Key] = item.Value;
        }
        if (typedRecord != null) {
            AddTypedMembers(fields, typedRecord);
        }
        string identity = EventCheckpointBoundaryIdentity.Create(source);
        SeparateLinkChanges(fields, typeName, identity);
        return new EventObservation(
            source,
            identity,
            typeName,
            received,
            processed,
            fields);
    }

    internal static EventObservation Restore(
        EventObject source,
        string identity,
        string typeName,
        IReadOnlyDictionary<string, object?> storedFields,
        DateTime receivedTimeUtc,
        DateTime processedTimeUtc) {

        if (string.IsNullOrWhiteSpace(identity)) {
            throw new ArgumentException("A restored observation requires its stable identity.", nameof(identity));
        }
        if (string.IsNullOrWhiteSpace(typeName)) {
            throw new ArgumentException("A restored observation requires its stable type name.", nameof(typeName));
        }
        string restoredTypeName = typeName.Trim();
        EventStoredData.Complete(restoredTypeName, storedFields, source.Data);
        EventObservation baseline = Create(source, receivedTimeUtc: receivedTimeUtc, processedTimeUtc: processedTimeUtc);
        var fields = baseline.Fields.ToDictionary(
            static item => item.Key,
            static item => item.Value,
            StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, object?> field in storedFields) {
            fields[field.Key] = EventsHelper.NameOrCode(field.Value);
        }
        string restoredIdentity = identity.Trim();
        SeparateLinkChanges(fields, restoredTypeName, restoredIdentity);
        return new EventObservation(
            source,
            restoredIdentity,
            restoredTypeName,
            receivedTimeUtc.ToUniversalTime(),
            processedTimeUtc.ToUniversalTime(),
            fields);
    }

    /// <summary>Creates the same observation with the fields that only the others have.</summary>
    internal EventObservation WithMissingFields(IEnumerable<EventObservation> others) {
        var fields = Fields.ToDictionary(static item => item.Key, static item => item.Value, StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, object?> field in others.SelectMany(static other => other.Fields)) {
            if (!fields.ContainsKey(field.Key)) { fields[field.Key] = field.Value; }
        }
        return new EventObservation(SourceEvent, Identity, TypeName, ReceivedTimeUtc, ProcessedTimeUtc, fields);
    }

    /// <summary>Creates a canonical observation retaining the custom definition name and projected field values.</summary>
    public static EventObservation FromCustomRecord(CustomEventRecord record, DateTime? receivedTimeUtc = null, DateTime? processedTimeUtc = null) {
        if (record == null) { throw new ArgumentNullException(nameof(record)); }
        EventObservation baseline = Create(record.SourceEvent, receivedTimeUtc: receivedTimeUtc, processedTimeUtc: processedTimeUtc);
        return Restore(record.SourceEvent, baseline.Identity, record.TypeName, record.Values, baseline.ReceivedTimeUtc, baseline.ProcessedTimeUtc);
    }

    /// <summary>Stable SHA-256 evidence identity.</summary>
    public string Identity => _identity ??= EventCheckpointBoundaryIdentity.Create(SourceEvent);
    /// <summary>Projected EventViewerX type name, or Generic for a raw event.</summary>
    public string TypeName { get; }
    /// <summary>Windows event identifier.</summary>
    public int EventId { get; }
    /// <summary>Source event record identifier.</summary>
    public long? RecordId { get; }
    /// <summary>Provider that emitted the event.</summary>
    public string ProviderName { get; }
    /// <summary>Original source channel.</summary>
    public string SourceLog { get; }
    /// <summary>Channel or file containing the event.</summary>
    public string ContainerLog { get; }
    /// <summary>Computer that emitted the event.</summary>
    public string SourceComputer { get; }
    /// <summary>Collector or direct query target.</summary>
    public string CollectorComputer { get; }
    /// <summary>UTC source-event time.</summary>
    public DateTime EventTimeUtc { get; }
    /// <summary>UTC time at which a host received the event.</summary>
    public DateTime ReceivedTimeUtc { get; }
    /// <summary>UTC time at which detection processing began.</summary>
    public DateTime ProcessedTimeUtc { get; }
    /// <summary>Case-insensitive canonical and typed fields.</summary>
    public IReadOnlyDictionary<string, object?> Fields => RuleFields;
    /// <summary>The same fields for rules. Reading one of them does not create all of them.</summary>
    internal EventObservationFields RuleFields { get; }
    /// <summary>The same event as its other types. Only rules that ask for one of these types look at them.</summary>
    internal IReadOnlyList<EventObservation> OtherTypes { get; set; } = Array.Empty<EventObservation>();
    /// <summary>The size that rule state counts for this observation, once something asked for it.</summary>
    internal long? EstimatedBytes { get; set; }
    /// <summary>
    /// Drops what can be read from the event again. Nothing else may use the event. An observation that cannot
    /// create its fields again stays as it is, because they can have another source.
    /// </summary>
    internal void Compact() {
        if ((_isDeferred || _projection != null) && _sourceEvent != null) {
            // Rules, limits and findings use the identity again, and it does not change.
            if (_projection != null) { _identity = Identity; }
            RuleFields.Release();
            foreach (EventObservation other in OtherTypes) { other.RuleFields.Release(); }
            _sourceEvent.Compact();
        }
    }

    /// <summary>
    /// The rules that match this observation, once they are known and need nothing else from it. Null means that the
    /// evaluation still has to find them.
    /// </summary>
    internal EventDetectionPlan.CompiledRule[]? SettledMatches { get; private set; }

    /// <summary>
    /// Keeps the matching rules instead of the event and its fields, which cannot be read afterwards. Only an
    /// evaluation that returns nothing but findings may use this.
    /// </summary>
    internal void Settle(EventDetectionPlan.CompiledRule[] matches) {
        _identity = Identity;
        SettledMatches = matches;
        RuleFields.Release();
        _projection = null;
        _sourceEvent = null;
    }

    /// <summary>Original detached event snapshot for evidence drill-down.</summary>
    public EventObject SourceEvent => _sourceEvent
        ?? throw new InvalidOperationException("The event was released after its rules were evaluated.");

    /// <summary>
    /// The operation ID tells which events belong to one change of Group Policy links. Without it, as in events that
    /// version 5.0.0 stored, each event counts, because unrelated changes must not be taken for one.
    /// </summary>
    private static void SeparateLinkChanges(IDictionary<string, object?> fields, string typeName, string identity) {
        if (typeName == nameof(EventType.ADGroupPolicyLinks) &&
            (!fields.TryGetValue("OpCorrelationID", out object? operation) || string.IsNullOrWhiteSpace(operation as string))) {
            fields["OpCorrelationID"] = identity;
        }
    }

    private static void AddTypedMembers(IDictionary<string, object?> fields, EventTypeRecord typedRecord) {
        TypedMemberAccessor[] accessors = TypedMemberAccessors.GetOrAdd(
            typedRecord.GetType(),
            _ => CreateTypedMemberAccessors(typedRecord.GetType()));
        foreach (TypedMemberAccessor accessor in accessors) {
            fields[accessor.Name] = EventsHelper.NameOrCode(accessor.GetValue(typedRecord));
        }
    }

    private static TypedMemberAccessor[] CreateTypedMemberAccessors(
#if NET8_0_OR_GREATER
        [System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties |
            System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields)]
#endif
        Type type) {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public;
        IEnumerable<MemberInfo> properties = type.GetProperties(flags)
            .Where(static property =>
                property.GetIndexParameters().Length == 0 &&
                !string.Equals(property.Name, nameof(EventTypeRecord.SourceEvent), StringComparison.Ordinal) &&
                !string.Equals(property.Name, nameof(EventTypeRecord.Message), StringComparison.Ordinal));
        IEnumerable<MemberInfo> fields = type.GetFields(flags);
        return properties.Concat(fields)
            .Select(member => new TypedMemberAccessor(member.Name, EventMemberAccessor.CreateGetter<EventTypeRecord>(member)))
            .ToArray();
    }

    private sealed class TypedMemberAccessor {
        internal TypedMemberAccessor(string name, Func<EventTypeRecord, object?> getValue) {
            Name = name;
            GetValue = getValue;
        }

        internal string Name { get; }
        internal Func<EventTypeRecord, object?> GetValue { get; }
    }
}

using System.Collections;
using System.Collections.ObjectModel;

namespace EventViewerX;

/// <summary>
/// The fields of one observation for rules. Reading a field does not need the complete dictionary, so events that
/// no rule matches never build it. The names, values and precedence are the same as in the dictionary.
/// </summary>
internal sealed class EventObservationFields : IReadOnlyDictionary<string, object?> {
    // In the order in which the dictionary lists them. They replace event data with the same name.
    private static readonly (string Name, Func<EventObservation, object?> Read)[] Canonical = {
        ("Identity", static item => item.Identity),
        ("Type", static item => item.TypeName),
        ("TypeName", static item => item.TypeName),
        ("EventId", static item => item.SourceEvent.Id),
        ("Id", static item => item.SourceEvent.Id),
        ("RecordId", static item => item.SourceEvent.RecordId),
        ("ProviderName", static item => item.SourceEvent.ProviderName),
        ("Provider", static item => item.SourceEvent.ProviderName),
        ("SourceLog", static item => item.SourceEvent.OriginalLogName),
        ("LogName", static item => item.SourceEvent.OriginalLogName),
        ("ContainerLog", static item => item.SourceEvent.ContainerLogName),
        ("SourceComputer", static item => item.SourceEvent.SourceComputer),
        ("Computer", static item => item.SourceEvent.SourceComputer),
        ("CollectorComputer", static item => item.SourceEvent.CollectorComputer),
        ("ActivityId", static item => item.SourceEvent.ActivityId),
        ("RelatedActivityId", static item => item.SourceEvent.RelatedActivityId),
        ("ProcessId", static item => item.SourceEvent.ProcessId),
        ("ThreadId", static item => item.SourceEvent.ThreadId),
        ("Message", static item => item.SourceEvent.Message),
        ("EventTimeUtc", static item => item.SourceEvent.TimeCreated.ToUniversalTime()),
        ("TimeCreated", static item => item.SourceEvent.TimeCreated.ToUniversalTime())
    };
    private static readonly Dictionary<string, Func<EventObservation, object?>> CanonicalByName =
        Canonical.ToDictionary(static item => item.Name, static item => item.Read, StringComparer.OrdinalIgnoreCase);
    // These are used only when the event data has no field with the name.
    private static readonly (string Name, Func<EventObservationFields, string> Read)[] Aliases = {
        ("Who", static fields => fields.ReadAccount("SubjectDomainName", "SubjectUserName")),
        // A lockout holds the calling computer in TargetDomainName, and the account's domain is the one of the domain controller.
        ("ObjectAffected", static fields => fields.ReadAccount(
            fields.IsLockout ? "SubjectDomainName" : "TargetDomainName", "TargetUserName")),
        ("IpAddress", static fields => fields.ReadAddress()),
        ("SignInSource", static fields => EventSignInSource.Resolve(
            fields.ReadAddress(), fields.ReadTrimmed("WorkstationName")) ?? string.Empty)
    };
    private const string EventDataPrefix = "EventData.";
    /// <summary>Every value of the event data in one text, for rules that search a word anywhere in an event.</summary>
    internal const string EventDataText = EventDataPrefix + "*";
    /// <summary>Stands between the values, so that a pattern can stay within one of them.</summary>
    internal const char ValueSeparator = '\0';
    // Sigma rules read these from the event itself. The common field, if there is one, is only for events without it:
    // Security events hold the account in SubjectUserName, and ProcessId and Type mean something else in every event.
    private static readonly Dictionary<string, (string Name, string? Common)> EventDataFields = new(StringComparer.OrdinalIgnoreCase) {
        [EventDataPrefix + "User"] = ("User", "Who"),
        [EventDataPrefix + "UserName"] = ("UserName", EventDataPrefix + "User"),
        [EventDataPrefix + "SourceIp"] = ("SourceIp", "IpAddress"),
        [EventDataPrefix + "ProcessId"] = ("ProcessId", null),
        [EventDataPrefix + "Type"] = ("Type", null)
    };

    private readonly EventObservation _observation;
    private readonly ISavedEventData? _data;
    private IReadOnlyDictionary<string, object?>? _all;
    private string? _eventDataText;

    /// <summary>
    /// Creates the fields. <paramref name="data"/> replaces the data of an event that has none yet. Only single
    /// fields can be read then.
    /// </summary>
    internal EventObservationFields(EventObservation observation, ISavedEventData? data) {
        _observation = observation;
        _data = data;
    }

    /// <summary>Gets the complete dictionary and creates it when it is first used.</summary>
    internal IReadOnlyDictionary<string, object?> All => _all ??= CreateAll();

    /// <summary>Drops the dictionary of an observation that can create it again. That happens when something reads it.</summary>
    internal void Release() {
        _all = null;
        _eventDataText = null;
    }

    /// <summary>
    /// Completes a dictionary that holds the event data and the fields of a typed projection. Common names are added
    /// when they do not exist yet, and the fields that every event has replace others with the same name.
    /// </summary>
    internal void Complete(Dictionary<string, object?> fields) {
        foreach ((string name, Func<EventObservationFields, string> read) in Aliases) {
            if (!fields.ContainsKey(name) && read(this) is { Length: > 0 } value) {
                fields[name] = value;
            }
        }
        foreach ((string name, Func<EventObservation, object?> read) in Canonical) {
            fields[name] = read(_observation);
        }
        _all = new ReadOnlyDictionary<string, object?>(fields);
    }

    /// <summary>Gets the event data field that <paramref name="key"/> stands for and the common field that replaces a missing one.</summary>
    internal static bool TryGetEventDataName(string key, out string name, out string? commonName) {
        name = key;
        commonName = null;
        if (!key.StartsWith(EventDataPrefix, StringComparison.OrdinalIgnoreCase) ||
            key.Length == EventDataPrefix.Length || key == EventDataText) {
            return false;
        }
        if (EventDataFields.TryGetValue(key, out (string Name, string? Common) field)) {
            (name, commonName) = field;
        } else {
            name = commonName = key.Substring(EventDataPrefix.Length);
        }
        return true;
    }

    /// <summary>
    /// Gets the name under which a rule reads the value that the event itself holds. A type can replace it with a readable
    /// text, such as the reason of a failed logon. Fields that every event has keep their name.
    /// </summary>
    internal static string ToEventDataField(string name) =>
        CanonicalByName.ContainsKey(name) || name.StartsWith(EventDataPrefix, StringComparison.OrdinalIgnoreCase)
            ? name
            : EventDataPrefix + name;

    public bool TryGetValue(string key, out object? value) {
        if (string.Equals(key, EventDataText, StringComparison.Ordinal)) {
            value = null;
            if (_data != null) {
                // Only single names can be looked up here, so the reader has to complete the event.
                _data.IsUncertain = true;
                return false;
            }
            value = _eventDataText ??= string.Join(ValueSeparator.ToString(), _observation.SourceEvent.Data.Values);
            return true;
        }
        if (TryGetEventDataName(key, out string dataName, out string? commonName)) {
            if (TryGetData(dataName, out string recorded)) {
                value = recorded;
                return true;
            }
            value = null;
            if (commonName == null) { return false; }
            // Your own definition can have a column with this name that the event itself doesn't have.
            return commonName.StartsWith(EventDataPrefix, StringComparison.Ordinal) && TryGetValue(dataName, out value) || TryGetValue(commonName, out value);
        }
        _all ??= _observation.RecreateTypedFields();
        if (_all != null) {
            return _all.TryGetValue(key, out value);
        }
        if (CanonicalByName.TryGetValue(key, out Func<EventObservation, object?>? read)) {
            value = read(_observation);
            return true;
        }
        if (TryGetData(key, out string text)) {
            value = text;
            return true;
        }
        foreach ((string name, Func<EventObservationFields, string> readAlias) in Aliases) {
            if (string.Equals(name, key, StringComparison.OrdinalIgnoreCase)) {
                value = readAlias(this) is { Length: > 0 } alias ? alias : null;
                return value != null;
            }
        }
        value = null;
        return false;
    }

    public object? this[string key] => TryGetValue(key, out object? value)
        ? value
        : throw new KeyNotFoundException($"The event has no field '{key}'.");
    public IEnumerable<string> Keys => All.Keys;
    public IEnumerable<object?> Values => All.Values;
    public int Count => All.Count;
    public bool ContainsKey(string key) => TryGetValue(key, out _);
    public IEnumerator<KeyValuePair<string, object?>> GetEnumerator() => All.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    private IReadOnlyDictionary<string, object?> CreateAll() {
        if (_data != null) {
            throw new InvalidOperationException("Only single fields can be read before the event has its data.");
        }
        if (_observation.RecreateTypedFields() is { } typed) {
            return typed;
        }
        var fields = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> item in _observation.SourceEvent.Data) {
            fields[item.Key] = item.Value;
        }
        Complete(fields);
        return _all!;
    }

    private bool TryGetData(string name, out string value) {
        if (_data != null) {
            return _data.TryGetValue(name, out value);
        }
        bool exists = _observation.SourceEvent.Data.TryGetValue(name, out string? text);
        value = text ?? string.Empty;
        return exists;
    }

    private bool IsLockout => _observation.EventId == 4740 &&
        string.Equals(_observation.ProviderName, "Microsoft-Windows-Security-Auditing", StringComparison.OrdinalIgnoreCase);

    private string ReadTrimmed(string name) => TryGetData(name, out string value) ? value.Trim() : string.Empty;

    private string ReadAddress() => ReadTrimmed("IpAddress") is { Length: > 0 } address ? address : ReadTrimmed("SourceNetworkAddress");

    private string ReadAccount(string domainField, string accountField) {
        string account = ReadTrimmed(accountField);
        if (account.Length == 0) {
            return string.Empty;
        }
        string domain = ReadTrimmed(domainField);
        return domain.Length == 0 ? account : domain + "\\" + account;
    }
}

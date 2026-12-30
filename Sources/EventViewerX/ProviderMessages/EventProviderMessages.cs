using System.Globalization;
using System.Text.Json.Serialization;

namespace EventViewerX;

/// <summary>One text of a provider with the events that use it.</summary>
public sealed class EventProviderMessage {
    /// <summary>Event identifier.</summary>
    public int Id { get; set; }
    /// <summary>Event version, or null for older providers that don't have versions.</summary>
    public byte? Version { get; set; }
    /// <summary>Qualifiers that belong to the identifier of older providers.</summary>
    public ushort? Qualifiers { get; set; }
    /// <summary>The text with %1, %2 and so on where the values of an event go.</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>Positions, starting with 1, of the numbers that the text shows as hexadecimal ones.</summary>
    public List<int>? HexValues { get; set; }
    /// <summary>Names of the lists that turn a number into words, by the position of the value, starting with 1.</summary>
    public Dictionary<int, string>? ValueNames { get; set; }
}

/// <summary>The words that a provider shows in place of numbers.</summary>
public sealed class EventValueNames {
    /// <summary>Whether a number can have several of the words, one for each bit.</summary>
    public bool Flags { get; set; }
    /// <summary>The words by their numbers.</summary>
    public Dictionary<uint, string> Names { get; set; } = new();

    internal string Format(string value) {
        if (!EventMessageFormatter.TryReadNumber(value, out uint number)) { return value; }
        if (Names.TryGetValue(number, out string? name)) { return name; }
        if (!Flags) { return value; }
        string[] names = Names.Where(pair => pair.Key != 0 && (number & pair.Key) == pair.Key).Select(static pair => pair.Value).ToArray();
        return names.Length == 0 ? value : string.Join("|", names);
    }
}

/// <summary>The message texts of one provider in one language, readable on computers that don't have the provider.</summary>
public sealed class EventProviderMessages {
    private Dictionary<(int Id, byte? Version, ushort? Qualifiers), EventProviderMessage>? _texts;

    /// <summary>Provider name.</summary>
    public string ProviderName { get; set; } = string.Empty;
    /// <summary>Provider GUID, or an empty one for older providers.</summary>
    public Guid ProviderId { get; set; }
    /// <summary>Language of the texts, or empty when Windows chose it.</summary>
    public string Culture { get; set; } = string.Empty;
    /// <summary>Computers that have exactly these texts.</summary>
    public List<string> Computers { get; set; } = new();
    /// <summary>When the texts were read for the first time.</summary>
    public DateTime CapturedUtc { get; set; }
    /// <summary>Texts of the events.</summary>
    public List<EventProviderMessage> Events { get; set; } = new();
    /// <summary>Texts behind codes such as %%2313, which events have in place of words.</summary>
    public Dictionary<uint, string> Codes { get; set; } = new();
    /// <summary>Lists of words that events show in place of numbers.</summary>
    public Dictionary<string, EventValueNames> ValueNames { get; set; } = new();
    /// <summary>Names of the levels.</summary>
    public Dictionary<long, string> Levels { get; set; } = new();
    /// <summary>Names of the tasks.</summary>
    public Dictionary<long, string> Tasks { get; set; } = new();
    /// <summary>Names of the opcodes.</summary>
    public Dictionary<long, string> Opcodes { get; set; } = new();
    /// <summary>Names of the keywords.</summary>
    public Dictionary<long, string> Keywords { get; set; } = new();
    /// <summary>What could not be read. Such texts are missing here.</summary>
    [JsonIgnore]
    public IReadOnlyList<string> Diagnostics { get; internal set; } = Array.Empty<string>();

    /// <summary>
    /// Writes the message of an event, or returns null when the provider has no text for it.
    /// </summary>
    /// <param name="id">Event identifier.</param>
    /// <param name="version">Event version.</param>
    /// <param name="qualifiers">Qualifiers of the event.</param>
    /// <param name="values">Values of the event in their order.</param>
    public string? Format(int id, byte? version, ushort? qualifiers, IReadOnlyList<string> values) {
        if (values == null) { throw new ArgumentNullException(nameof(values)); }
        EventProviderMessage? message = Find(id, version, qualifiers);
        if (message == null) { return null; }
        if (message.HexValues != null || message.ValueNames != null) {
            values = values.Select((value, index) =>
                message.ValueNames != null && message.ValueNames.TryGetValue(index + 1, out string? list) && ValueNames.TryGetValue(list, out EventValueNames? names) ? names.Format(value)
                : message.HexValues?.Contains(index + 1) == true ? EventMessageFormatter.ToHex(value) : value).ToArray();
        }
        return EventMessageFormatter.Format(message.Text, values, Codes);
    }

    private EventProviderMessage? Find(int id, byte? version, ushort? qualifiers) {
        Dictionary<(int, byte?, ushort?), EventProviderMessage> texts = _texts ??= Index();
        return texts.TryGetValue((id, version ?? 0, null), out EventProviderMessage? text)
            || texts.TryGetValue((id, null, qualifiers ?? 0), out text) ? text : null;
    }

    private Dictionary<(int, byte?, ushort?), EventProviderMessage> Index() {
        var texts = new Dictionary<(int, byte?, ushort?), EventProviderMessage>();
        foreach (EventProviderMessage item in Events) {
            texts[(item.Id, item.Version, item.Qualifiers)] = item;
        }
        return texts;
    }

    /// <summary>Whether the other computer has the same texts, so that a file needs them only once.</summary>
    internal bool HasSameTexts(EventProviderMessages other) =>
        IsSameProvider(other)
        && ProviderId == other.ProviderId
        && Events.Count == other.Events.Count
        && Events.Zip(other.Events, static (left, right) => left.Id == right.Id && left.Version == right.Version && left.Qualifiers == right.Qualifiers && left.Text == right.Text
            && (left.HexValues ?? new()).SequenceEqual(right.HexValues ?? new()) && Same(left.ValueNames ?? new(), right.ValueNames ?? new())).All(static same => same)
        && ValueNames.Count == other.ValueNames.Count
        && ValueNames.All(pair => other.ValueNames.TryGetValue(pair.Key, out EventValueNames? names) && names.Flags == pair.Value.Flags && Same(names.Names, pair.Value.Names))
        && Same(Codes, other.Codes) && Same(Levels, other.Levels) && Same(Tasks, other.Tasks) && Same(Opcodes, other.Opcodes) && Same(Keywords, other.Keywords);

    internal bool IsSameProvider(EventProviderMessages other) =>
        string.Equals(ProviderName, other.ProviderName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Culture, other.Culture, StringComparison.OrdinalIgnoreCase);

    private static bool Same<TKey>(Dictionary<TKey, string> left, Dictionary<TKey, string> right) where TKey : notnull =>
        left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out string? text) && text == pair.Value);
}

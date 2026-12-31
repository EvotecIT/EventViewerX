using System.Globalization;
using System.Text.Json.Serialization;

namespace EventViewerX;

/// <summary>One text of a provider with the events that use it.</summary>
public sealed class EventProviderMessage {
    /// <summary>Event identifier.</summary>
    public int Id { get; set; }
    /// <summary>Event version, or null for older providers that don't have versions.</summary>
    public byte? Version { get; set; }
    /// <summary>Qualifiers that belong to the identifier of older providers, or that tell apart events with the same identifier and version.</summary>
    public ushort? Qualifiers { get; set; }
    /// <summary>The text with %1, %2 and so on where the values of an event go.</summary>
    public string Text { get; set; } = string.Empty;
    /// <summary>How the text shows values that it doesn't show as they are, by their position, starting with 1.</summary>
    public Dictionary<int, EventValueFormat>? Formats { get; set; }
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
        return names.Length == 0 ? value : string.Join(",", names);
    }
}

/// <summary>The message texts of one provider in one language, readable on computers that don't have the provider.</summary>
public sealed class EventProviderMessages {
    private Dictionary<(int Id, byte? Version, ushort? Qualifiers), int>? _places;
    private (List<EventProviderMessage>, int) _indexed;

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
        if (message.Formats != null || message.ValueNames != null) {
            values = values.Select((value, index) =>
                message.ValueNames != null && message.ValueNames.TryGetValue(index + 1, out string? list) && ValueNames.TryGetValue(list, out EventValueNames? names) ? names.Format(value)
                : message.Formats != null && message.Formats.TryGetValue(index + 1, out EventValueFormat format) ? EventValueFormatter.Format(format, value) : value).ToArray();
        }
        return EventMessageFormatter.Format(message.Text, values, Codes);
    }

    /// <summary>Whether the text of an event has places for its values.</summary>
    internal bool NeedsValues(int id, byte? version, ushort? qualifiers) =>
        Find(id, version, qualifiers) is { } message && EventMessageFormatter.HasPlaces(message.Text);

    internal bool Has(int id, byte? version, ushort? qualifiers) => Find(id, version, qualifiers) != null;

    private EventProviderMessage? Find(int id, byte? version, ushort? qualifiers) {
        Dictionary<(int, byte?, ushort?), int> places = _places != null && _indexed == (Events, Events.Count) ? _places : Index();
        // The place is remembered and not the text, so a text that somebody replaces counts at once.
        EventProviderMessage? found = Read(places, out bool moved);
        // A replacement can also bring an event that the places don't have.
        return moved || found == null && Events.Exists(item => item.Id == id && !places.ContainsKey(KeyOf(item))) ? Read(Index(), out _) : found;

        EventProviderMessage? Read(Dictionary<(int, byte?, ushort?), int> known, out bool isOther) {
            isOther = false;
            // An event without qualifiers of its own still gets the text of its identifier and version.
            if (known.TryGetValue((id, version ?? 0, qualifiers ?? 0), out int place)) {
                isOther = !KeyOf(Events[place]).Equals((id, version ?? 0, qualifiers ?? 0));
                return Events[place];
            }
            if (known.TryGetValue((id, version ?? 0, null), out place)) {
                isOther = Events[place].Id != id || Events[place].Version != (version ?? 0);
                return Events[place];
            }
            if (known.TryGetValue((id, null, qualifiers ?? 0), out place)) {
                isOther = !KeyOf(Events[place]).Equals((id, null, qualifiers ?? 0));
                return Events[place];
            }
            return null;
        }
    }

    private static (int, byte?, ushort?) KeyOf(EventProviderMessage item) =>
        item.Version != null ? (item.Id, item.Version, item.Qualifiers) : (item.Id, null, item.Qualifiers ?? 0);

    private Dictionary<(int, byte?, ushort?), int> Index() {
        var places = new Dictionary<(int, byte?, ushort?), int>();
        for (int place = 0; place < Events.Count; place++) {
            places[KeyOf(Events[place])] = place;
        }
        for (int place = 0; place < Events.Count; place++) {
            EventProviderMessage item = Events[place];
            if (item.Version != null && item.Qualifiers != null && !places.ContainsKey((item.Id, item.Version, null))) {
                places.Add((item.Id, item.Version, null), place);
            }
        }
        _indexed = (Events, Events.Count);
        return _places = places;
    }

    /// <summary>Takes what is missing here from earlier texts.</summary>
    internal void FillFrom(EventProviderMessages earlier) {
        foreach (EventProviderMessage item in earlier.Events) {
            EventProviderMessage? own = Events.Find(own => own.Id == item.Id && own.Version == item.Version && own.Qualifiers == item.Qualifiers);
            if (own == null) {
                // An earlier file has only one of the events that share an identifier and version, without saying which.
                if (item.Version != null && item.Qualifiers == null && Events.Exists(own => own.Id == item.Id && own.Version == item.Version)) { continue; }
                Events.Add(item);
            } else if (own.Text == item.Text) {
                own.Formats ??= item.Formats;
                own.ValueNames ??= item.ValueNames;
            }
        }
        Fill(Codes, earlier.Codes);
        foreach (KeyValuePair<string, EventValueNames> pair in earlier.ValueNames) {
            if (!ValueNames.TryGetValue(pair.Key, out EventValueNames? own)) {
                ValueNames.Add(pair.Key, new EventValueNames { Flags = pair.Value.Flags, Names = new Dictionary<uint, string>(pair.Value.Names) });
            } else if (own.Flags == pair.Value.Flags) {
                Fill(own.Names, pair.Value.Names);
            }
        }
        Fill(Levels, earlier.Levels);
        Fill(Tasks, earlier.Tasks);
        Fill(Opcodes, earlier.Opcodes);
        Fill(Keywords, earlier.Keywords);

        static void Fill<TKey, TValue>(Dictionary<TKey, TValue> own, Dictionary<TKey, TValue> other) where TKey : notnull {
            foreach (KeyValuePair<TKey, TValue> pair in other) {
                if (!own.ContainsKey(pair.Key)) { own.Add(pair.Key, pair.Value); }
            }
        }
    }

    /// <summary>Whether the other computer has the same texts, so that a file needs them only once.</summary>
    internal bool HasSameTexts(EventProviderMessages other) =>
        IsSameProvider(other)
        && ProviderId == other.ProviderId
        && Events.Count == other.Events.Count
        && Events.Zip(other.Events, static (left, right) => left.Id == right.Id && left.Version == right.Version && left.Qualifiers == right.Qualifiers && left.Text == right.Text
            && Same(left.Formats ?? new(), right.Formats ?? new()) && Same(left.ValueNames ?? new(), right.ValueNames ?? new())).All(static same => same)
        && ValueNames.Count == other.ValueNames.Count
        && ValueNames.All(pair => other.ValueNames.TryGetValue(pair.Key, out EventValueNames? names) && names.Flags == pair.Value.Flags && Same(names.Names, pair.Value.Names))
        && Same(Codes, other.Codes) && Same(Levels, other.Levels) && Same(Tasks, other.Tasks) && Same(Opcodes, other.Opcodes) && Same(Keywords, other.Keywords);

    internal bool IsSameProvider(EventProviderMessages other) =>
        string.Equals(ProviderName, other.ProviderName, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Culture, other.Culture, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a file that somebody else made has everything that reading it needs.</summary>
    internal bool IsComplete => ProviderName != null && Culture != null && Computers != null && !Computers.Contains(null!)
        && Events != null && Events.All(static item => item?.Text != null && item.ValueNames?.ContainsValue(null!) != true) && Codes != null && !Codes.ContainsValue(null!)
        && ValueNames != null && ValueNames.Values.All(static item => item?.Names != null && !item.Names.ContainsValue(null!))
        && new[] { Levels, Tasks, Opcodes, Keywords }.All(static names => names != null && !names.ContainsValue(null!));

    private static bool Same<TKey, TValue>(Dictionary<TKey, TValue> left, Dictionary<TKey, TValue> right) where TKey : notnull =>
        left.Count == right.Count && left.All(pair => right.TryGetValue(pair.Key, out TValue? value) && EqualityComparer<TValue>.Default.Equals(value, pair.Value));
}

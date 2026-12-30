namespace EventViewerX;

/// <summary>Text of the event fields before conversion. A missing field is empty.</summary>
internal sealed class SavedEventXmlFields {
    private int _unnamedIndex;

    internal string ProviderName { get; set; } = string.Empty;
    internal string ProviderId { get; set; } = string.Empty;
    internal string EventId { get; set; } = string.Empty;
    internal string Qualifiers { get; set; } = string.Empty;
    internal string UserId { get; set; } = string.Empty;
    internal string RecordId { get; set; } = string.Empty;
    internal string Channel { get; set; } = string.Empty;
    internal string Computer { get; set; } = string.Empty;
    internal string TimeCreated { get; set; } = string.Empty;
    internal string Version { get; set; } = string.Empty;
    internal string Level { get; set; } = string.Empty;
    internal string Task { get; set; } = string.Empty;
    internal string Opcode { get; set; } = string.Empty;
    internal string Keywords { get; set; } = string.Empty;
    internal string ProcessId { get; set; } = string.Empty;
    internal string ThreadId { get; set; } = string.Empty;
    internal string ActivityId { get; set; } = string.Empty;
    internal string RelatedActivityId { get; set; } = string.Empty;
    internal Dictionary<string, string> Data { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Sizes an empty <see cref="Data"/> for the expected number of values.</summary>
    internal void ReserveData(int count) {
        if (count > 3) {
            Data = new Dictionary<string, string>(count, StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Adds one EventData item. Empty unnamed items keep their position but add no value.</summary>
    internal void AddEventData(string element, string name, string value) {
        // Only Data has a position. Other elements, such as Binary, go by their own name.
        if (name.Length == 0 && element != "Data") { name = element; }
        if (string.IsNullOrWhiteSpace(name)) {
            int index = _unnamedIndex++;
            if (value.Length == 0) {
                return;
            }
            name = $"NoNameA{index}";
        }
        Data[name] = value;
    }
}

namespace EventViewerX;

/// <summary>Event data that a saved-event reader can look up before it creates the event's XML.</summary>
internal interface ISavedEventData {
    /// <summary>
    /// Gets or sets whether a lookup had no certain answer. The caller then ignores its result and reads the
    /// complete event instead.
    /// </summary>
    bool IsUncertain { get; set; }

    /// <summary>Finds the value that <see cref="EventObject.Data"/> of the complete event has for this name.</summary>
    bool TryGetValue(string name, out string value);
}

/// <summary>
/// Returns whether a rule can use an event. The event has its System values but neither XML nor data; the data is
/// passed separately. Readers call this on several threads.
/// </summary>
internal delegate bool SavedEventRuleFilter(EventObject source, ISavedEventData data);

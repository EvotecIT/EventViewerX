namespace EventViewerX.Evtx;

/// <summary>
/// Answers what <see cref="EventObject.Data"/> of the rendered record would hold, without creating the XML and the
/// dictionary. It covers EventData in which every value has a name. Everything else is uncertain.
/// </summary>
internal sealed class EvtxEventData : ISavedEventData {
    private readonly EvtxEventProjector _projector;
    private int _eventData;

    internal EvtxEventData(EvtxEventProjector projector) => _projector = projector;

    public bool IsUncertain { get; set; }

    /// <summary>Starts with another record. Returns false when none of its data can be looked up.</summary>
    internal bool Open() {
        IsUncertain = false;
        return _projector.TryFindNamedData(out _eventData);
    }

    public bool TryGetValue(string name, out string value) {
        if (_eventData >= 0) {
            bool hasColon = false;
            int found = -1;
            for (int index = _projector.FirstChild(_eventData); index >= 0; index = _projector.NextChild(_eventData, index)) {
                // The last value with a name replaces the earlier ones.
                if (string.Equals(_projector.FindAttribute(index, "Name"), name, StringComparison.OrdinalIgnoreCase)) {
                    found = index;
                }
                hasColon = hasColon || _projector.ContainsInValue(index, ':');
            }
            if (found >= 0) {
                value = _projector.ReadValue(found);
                return true;
            }
            // The dictionary also has a field for every "name: value" line inside a value.
            IsUncertain |= hasColon;
        }
        value = string.Empty;
        return false;
    }
}

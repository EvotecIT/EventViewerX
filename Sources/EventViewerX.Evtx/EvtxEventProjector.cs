namespace EventViewerX.Evtx;

/// <summary>
/// Reads the event fields from the text that <see cref="EvtxBinXmlRenderer"/> writes. The renderer reports where
/// each element, attribute and text starts, so the XML is not scanned again. Text that XML cannot represent and
/// other unusual markup makes <see cref="IsReadable"/> false, so that the strict XML parser decides.
/// </summary>
internal sealed class EvtxEventProjector {
    private const int PoolSize = 1024;
    private const int MaximumPooledLength = 64;
    private readonly EvtxTextBuffer _xml;
    // Numbers and System values repeat in almost every record.
    private readonly string?[] _pool = new string?[PoolSize];
    private Element[] _elements = new Element[64];
    private Attribute[] _attributes = new Attribute[64];
    private TextRange[] _texts = new TextRange[64];
    private int _elementCount;
    private int _attributeCount;
    private int _textCount;
    private int _current = -1;
    private int _textStart;
    private bool _isStopped;
    private int _eventIdStart = -1;
    private int _eventIdLength;

    internal EvtxEventProjector(EvtxTextBuffer xml) => _xml = xml;

    /// <summary>Gets whether the fields can be read without the strict XML parser.</summary>
    internal bool IsReadable => !_xml.IsUnusual;

    /// <summary>Gets whether the rest of the event is ignored, see <see cref="ReadsOnlySystem"/>.</summary>
    internal bool IsStopped => _isStopped;

    /// <summary>Gets the number of elements. Element 0 is the event itself.</summary>
    internal int ElementCount => _elementCount;

    internal void Clear() {
        _elementCount = _attributeCount = _textCount = _textStart = 0;
        _current = -1;
        _isStopped = false;
        _eventIdStart = -1;
    }

    /// <summary>Keeps only the event ID, for text that is written without reporting its elements.</summary>
    internal void Stop() => _isStopped = true;

    internal bool HasEventId => _eventIdStart >= 0;

    internal void SetEventId(int start, int length) {
        _eventIdStart = start;
        _eventIdLength = length;
    }

    /// <summary>
    /// Gets or sets whether the elements after System are ignored. Only <see cref="ReadEventId"/> can be used then.
    /// </summary>
    internal bool ReadsOnlySystem { get; set; }

    /// <summary>Adds an element before its start tag is written. Returns the element that contains it.</summary>
    internal int BeginElement(string name) {
        if (_isStopped) {
            return 0;
        }
        int parent = _current;
        if (parent >= 0) {
            EndText();
            _elements[parent].HasChildren = true;
        }
        _current = _elementCount;
        Add(ref _elements, ref _elementCount, new Element {
            Name = name,
            FirstAttribute = _attributeCount,
            EndAttribute = _attributeCount,
            FirstText = _textCount,
            EndText = _textCount
        });
        return parent;
    }

    internal void AddAttribute(string name, string value) =>
        AddAttribute(new Attribute(name, value, 0, 0, EvtxValueType.String));

    /// <summary>Adds an attribute whose escaped value was written from this position on.</summary>
    internal void AddAttribute(string name, int start, byte type) =>
        AddAttribute(new Attribute(name, null, start, _xml.Length - start, type));

    private void AddAttribute(in Attribute attribute) {
        if (_isStopped) {
            return;
        }
        Add(ref _attributes, ref _attributeCount, attribute);
        _elements[_current].EndAttribute = _attributeCount;
    }

    /// <summary>Notes that the only text of the current element is a value of this type.</summary>
    internal void SetValueType(byte type) {
        if (!_isStopped) {
            _elements[_current].ValueType = type;
        }
    }

    /// <summary>Gets the type in which the value of an element is stored, or null when it is text or has several parts.</summary>
    internal byte GetValueType(int element) => _elements[element].ValueType;

    /// <summary>Returns whether this is the System element of the event.</summary>
    internal bool IsSystem(int element) => element > 0 && _elements[element].Name == "System";

    /// <summary>Marks the end of a start tag.</summary>
    internal void BeginContent() => _textStart = _xml.Length;

    /// <summary>Marks the position before an end tag.</summary>
    internal void EndContent() => EndText();

    /// <summary>Marks the end of an element and returns to the one that contains it.</summary>
    internal void EndElement(int parent) {
        if (_isStopped) {
            return;
        }
        _elements[_current].EndElement = _elementCount;
        _elements[_current].EndText = _textCount;
        // Element 0 is the event, so this is its own System element and not one inside event data.
        _isStopped = ReadsOnlySystem && parent == 0 && _elements[_current].Name == "System";
        _current = parent;
        _textStart = _xml.Length;
    }

    private void EndText() {
        if (_xml.Length > _textStart && !_isStopped) {
            Add(ref _texts, ref _textCount, new TextRange(_textStart, _xml.Length - _textStart));
        }
    }

    /// <summary>
    /// Gets whether <see cref="EventObject"/> reads the same data from the raw XML. It names an unnamed element
    /// other than Data after the element, and reads UserData only up to its second level.
    /// </summary>
    internal bool IsDataInXml() {
        if (FindElement("UserData") >= 0) {
            return false;
        }
        int eventData = FindElement("EventData");
        for (int index = eventData + 1; eventData >= 0 && index < _elements[eventData].EndElement;
             index = _elements[index].EndElement) {
            if (_elements[index].Name != "Data" && string.IsNullOrWhiteSpace(FindAttribute(index, "Name")) ||
                FindAttribute(index, "Name") is { Length: > 0 } name && string.IsNullOrWhiteSpace(name)) {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// Finds the EventData that follows System, or -1 when the event has no data. Returns false for data that
    /// <see cref="EventObject"/> names or orders in another way than by the Name attribute.
    /// </summary>
    internal bool TryFindNamedData(out int eventData) {
        eventData = -1;
        if (_elementCount < 2 || _elements[1].Name != "System") {
            return false;
        }
        int payload = _elements[1].EndElement;
        if (FindElement("UserData") >= 0) {
            return false;
        }
        int found = FindElement("EventData");
        if (found < 0) {
            return true;
        }
        if (found != payload) {
            return false;
        }
        for (int index = FirstChild(found); index >= 0; index = NextChild(found, index)) {
            if (string.IsNullOrWhiteSpace(FindAttribute(index, "Name"))) {
                return false;
            }
        }
        eventData = found;
        return true;
    }

    /// <summary>Gets the first element inside another one, or -1.</summary>
    internal int FirstChild(int parent) => parent + 1 < _elements[parent].EndElement ? parent + 1 : -1;

    /// <summary>Gets the element after another one inside the same parent, or -1.</summary>
    internal int NextChild(int parent, int child) =>
        _elements[child].EndElement < _elements[parent].EndElement ? _elements[child].EndElement : -1;

    /// <summary>Returns whether the text of an element has this character, which must not need escaping.</summary>
    internal bool ContainsInValue(int element, char character) {
        for (int index = _elements[element].FirstText; index < _elements[element].EndText; index++) {
            if (Array.IndexOf(_xml.Characters, character, _texts[index].Start, _texts[index].Length) >= 0) {
                return true;
            }
        }
        return false;
    }

    /// <summary>Gets the text of the event ID, or null when the event has no System element.</summary>
    internal string? ReadEventId() {
        if (_eventIdStart >= 0) {
            return ToText(_eventIdStart, _eventIdLength);
        }
        int system = FindElement("System");
        return system < 0 ? null : ReadValue(FindChild(system, "EventID"));
    }

    /// <summary>Reads the fields, or returns false when the event has no System element.</summary>
    internal bool TryRead(SavedEventXmlFields fields, bool includeData) {
        int system = FindElement("System");
        if (system < 0) {
            return false;
        }
        ReadSystem(system, fields);
        if (!includeData) {
            return true;
        }

        // Every element after System can hold one value at most.
        fields.ReserveData(_elementCount - _elements[system].EndElement);
        int eventData = FindElement("EventData");
        for (int index = eventData + 1; eventData >= 0 && index < _elements[eventData].EndElement;
             index = _elements[index].EndElement) {
            fields.AddEventData(_elements[index].Name, ReadAttribute(index, "Name"), ReadValue(index));
        }
        int userData = FindElement("UserData");
        for (int index = userData + 1; userData >= 0 && index < _elements[userData].EndElement; index++) {
            if (!_elements[index].HasChildren) {
                fields.Data[_elements[index].Name] = ReadValue(index);
            }
        }
        // Only the first container, as EventObject reads the event.
        if (userData >= 0 && FirstChild(userData) is >= 0 and int container) {
            ReadNested(container, string.Empty, 1, fields);
        }
        return true;
    }

    /// <summary>Values below the second level also get the names above them, such as SystemInfo/SystemCommitLimit.</summary>
    private void ReadNested(int parent, string path, int level, SavedEventXmlFields fields) {
        for (int child = FirstChild(parent); child >= 0; child = NextChild(parent, child)) {
            if (_elements[child].HasChildren) {
                if (level < EventObject.MaximumNestedLevels - 1) {
                    ReadNested(child, path + _elements[child].Name + "/", level + 1, fields);
                }
            } else if (level > 1) {
                fields.Data[path + _elements[child].Name] = ReadValue(child);
            }
        }
    }

    private void ReadSystem(int system, SavedEventXmlFields fields) {
        // The first element with a name wins, so later ones must not replace its values.
        int end = _elements[system].EndElement;
        int provider = -1, eventId = -1, version = -1, level = -1, task = -1, opcode = -1, keywords = -1, time = -1,
            recordId = -1, correlation = -1, execution = -1, channel = -1, computer = -1, security = -1;
        for (int index = system + 1; index < end; index = _elements[index].EndElement) {
            switch (_elements[index].Name) {
                case "Provider": KeepFirst(ref provider, index); break;
                case "EventID": KeepFirst(ref eventId, index); break;
                case "Version": KeepFirst(ref version, index); break;
                case "Level": KeepFirst(ref level, index); break;
                case "Task": KeepFirst(ref task, index); break;
                case "Opcode": KeepFirst(ref opcode, index); break;
                case "Keywords": KeepFirst(ref keywords, index); break;
                case "TimeCreated": KeepFirst(ref time, index); break;
                case "EventRecordID": KeepFirst(ref recordId, index); break;
                case "Correlation": KeepFirst(ref correlation, index); break;
                case "Execution": KeepFirst(ref execution, index); break;
                case "Channel": KeepFirst(ref channel, index); break;
                case "Computer": KeepFirst(ref computer, index); break;
                case "Security": KeepFirst(ref security, index); break;
            }
        }
        fields.ProviderName = ReadAttribute(provider, "Name");
        fields.ProviderId = ReadAttribute(provider, "Guid");
        fields.EventId = ReadValue(eventId);
        fields.Qualifiers = ReadAttribute(eventId, "Qualifiers");
        fields.UserId = ReadAttribute(security, "UserID");
        fields.RecordId = ReadValue(recordId);
        fields.Channel = ReadValue(channel);
        fields.Computer = ReadValue(computer);
        fields.TimeCreated = ReadAttribute(time, "SystemTime");
        fields.Version = ReadValue(version);
        fields.Level = ReadValue(level);
        fields.Task = ReadValue(task);
        fields.Opcode = ReadValue(opcode);
        fields.Keywords = ReadValue(keywords);
        fields.ProcessId = ReadAttribute(execution, "ProcessID");
        fields.ThreadId = ReadAttribute(execution, "ThreadID");
        fields.ActivityId = ReadAttribute(correlation, "ActivityID");
        fields.RelatedActivityId = ReadAttribute(correlation, "RelatedActivityID");

        static void KeepFirst(ref int found, int index) {
            if (found < 0) {
                found = index;
            }
        }
    }

    private int FindElement(string name) {
        for (int index = 0; index < _elementCount; index++) {
            if (_elements[index].Name == name) {
                return index;
            }
        }
        return -1;
    }

    /// <summary>
    /// Finds the next child with this name after another child, or the first one when <paramref name="after"/>
    /// is negative. Returns -1 when there is none.
    /// </summary>
    internal int FindChild(int parent, string name, int after = -1) {
        for (int index = after < 0 ? parent + 1 : _elements[after].EndElement;
             index < _elements[parent].EndElement;
             index = _elements[index].EndElement) {
            if (_elements[index].Name == name) {
                return index;
            }
        }
        return -1;
    }

    private string ReadAttribute(int element, string name) => FindAttribute(element, name) ?? string.Empty;

    /// <summary>Gets an attribute value, or null when the element does not have it.</summary>
    internal string? FindAttribute(int element, string name) => FindAttribute(element, name, out _);

    /// <summary>Gets an attribute value and the type in which it is stored, or null when the element does not have it.</summary>
    internal string? FindAttribute(int element, string name, out byte type) {
        type = EvtxValueType.Null;
        if (element >= 0) {
            for (int index = _elements[element].FirstAttribute; index < _elements[element].EndAttribute; index++) {
                ref readonly Attribute attribute = ref _attributes[index];
                if (attribute.Name == name) {
                    type = attribute.ValueType;
                    return attribute.Value ?? ToText(attribute.Start, attribute.Length);
                }
            }
        }
        return null;
    }

    /// <summary>Gets the text of an element, including the text of the elements inside it.</summary>
    internal string ReadValue(int element) {
        if (element < 0) {
            return string.Empty;
        }
        int first = _elements[element].FirstText;
        int end = _elements[element].EndText;
        if (first >= end) {
            return string.Empty;
        }
        if (end - first == 1) {
            return ToText(_texts[first].Start, _texts[first].Length);
        }
        var builder = new System.Text.StringBuilder();
        for (int index = first; index < end; index++) {
            builder.Append(ToText(_texts[index].Start, _texts[index].Length));
        }
        return builder.ToString();
    }

    private string ToText(int start, int length) {
        if (length == 0) {
            return string.Empty;
        }
        char[] xml = _xml.Characters;
        if (Array.IndexOf(xml, '&', start, length) >= 0) {
            return Decode(new string(xml, start, length));
        }
        if (length > MaximumPooledLength) {
            return new string(xml, start, length);
        }
        uint hash = (uint)length;
        for (int index = start; index < start + length; index++) {
            hash = unchecked(hash * 31 + xml[index]);
        }
        ref string? slot = ref _pool[hash % PoolSize];
        if (slot == null || !IsSame(slot, xml, start, length)) {
            slot = new string(xml, start, length);
        }
        return slot;
    }

    internal static bool IsSame(string text, char[] characters, int start, int length) {
        if (text.Length != length) {
            return false;
        }
        for (int index = 0; index < length; index++) {
            if (text[index] != characters[start + index]) {
                return false;
            }
        }
        return true;
    }

    /// <summary>Decodes the character references that the renderer writes.</summary>
    internal static string Decode(string text) {
        int reference = text.IndexOf('&');
        if (reference < 0) {
            return text;
        }
        var builder = new System.Text.StringBuilder(text.Length);
        int position = 0;
        while (reference >= 0) {
            builder.Append(text, position, reference - position);
            position = reference;
            foreach ((string escaped, char value) in References) {
                if (string.CompareOrdinal(text, reference, escaped, 0, escaped.Length) == 0) {
                    builder.Append(value);
                    position += escaped.Length;
                    break;
                }
            }
            if (position == reference) {
                throw new InvalidOperationException("The renderer wrote an unknown character reference.");
            }
            reference = text.IndexOf('&', position);
        }
        return builder.Append(text, position, text.Length - position).ToString();
    }

    private static readonly (string Reference, char Value)[] References = {
        ("&#xD;", '\r'), ("&lt;", '<'), ("&gt;", '>'), ("&amp;", '&'),
        ("&quot;", '"'), ("&apos;", '\''), ("&#xA;", '\n'), ("&#x9;", '\t')
    };

    private static void Add<T>(ref T[] items, ref int count, in T item) {
        if (count == items.Length) {
            Array.Resize(ref items, count * 2);
        }
        items[count++] = item;
    }

    private struct Element {
        internal string Name;
        internal int FirstAttribute;
        internal int EndAttribute;
        internal int FirstText;
        internal int EndText;
        internal int EndElement;
        internal bool HasChildren;
        internal byte ValueType;
    }

    private readonly struct Attribute {
        internal Attribute(string name, string? value, int start, int length, byte valueType) {
            Name = name;
            Value = value;
            Start = start;
            Length = length;
            ValueType = valueType;
        }

        internal string Name { get; }
        internal string? Value { get; }
        internal int Start { get; }
        internal int Length { get; }
        internal byte ValueType { get; }
    }

    private readonly struct TextRange {
        internal TextRange(int start, int length) {
            Start = start;
            Length = length;
        }

        internal int Start { get; }
        internal int Length { get; }
    }
}

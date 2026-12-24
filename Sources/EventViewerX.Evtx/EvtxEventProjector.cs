namespace EventViewerX.Evtx;

/// <summary>
/// Reads the event fields straight from the XML that <see cref="EvtxBinXmlRenderer"/> writes, without building
/// a document. It understands only that compact form. Anything else, including text that XML cannot represent,
/// makes <see cref="TryRead"/> return false so that the strict XML parser decides.
/// </summary>
internal sealed class EvtxEventProjector {
    private const int PoolSize = 1024;
    private const int MaximumPooledLength = 64;
    // Field names, numbers and System values repeat in almost every record.
    private readonly string?[] _pool = new string?[PoolSize];
    private Element[] _elements = new Element[64];
    private TextRange[] _attributes = new TextRange[64];
    private TextRange[] _texts = new TextRange[64];
    private int _elementCount;
    private int _attributeCount;
    private int _textCount;
    private string _xml = string.Empty;

    /// <summary>Reads the fields, or returns false when the XML needs the strict parser.</summary>
    internal bool TryRead(string xml, SavedEventXmlFields fields) {
        _xml = xml;
        return TryScan() && TryProject(fields);
    }

    private bool TryScan() {
        _elementCount = _attributeCount = _textCount = 0;
        string xml = _xml;
        int parent = -1;
        int position = 0;
        while (position < xml.Length) {
            if (xml[position] != '<') {
                int start = position;
                if (parent < 0 || !TryScanText(ref position, '<', isAttribute: false)) {
                    return false;
                }
                Add(ref _texts, ref _textCount, new TextRange(0, 0, start, position - start));
                continue;
            }
            if (++position < xml.Length && xml[position] == '/') {
                // The renderer closes elements in order, so the name only has to be skipped.
                if (parent < 0) {
                    return false;
                }
                _elements[parent].EndElement = _elementCount;
                _elements[parent].EndText = _textCount;
                position += _elements[parent].NameLength + 2;
                parent = _elements[parent].Parent;
                continue;
            }
            if (!TryScanStartTag(ref position, ref parent)) {
                return false;
            }
        }
        return parent < 0 && _elementCount > 0;
    }

    private bool TryScanStartTag(ref int position, ref int parent) {
        string xml = _xml;
        if (parent < 0 && _elementCount > 0) {
            return false;
        }
        int nameStart = position;
        if (!TryScanName(ref position)) {
            return false;
        }
        var element = new Element {
            NameStart = nameStart,
            NameLength = position - nameStart,
            Parent = parent,
            FirstAttribute = _attributeCount,
            FirstText = _textCount
        };
        if (parent >= 0) {
            _elements[parent].HasChildren = true;
        }
        while (position + 1 < xml.Length && xml[position] == ' ' && xml[position + 1] != '/') {
            nameStart = ++position;
            if (!TryScanName(ref position)) {
                return false;
            }
            int nameLength = position - nameStart;
            position += 2; // ="
            int valueStart = position;
            if (!TryScanText(ref position, '"', isAttribute: true) ||
                !IsAcceptableAttribute(element.FirstAttribute, nameStart, nameLength, valueStart)) {
                return false;
            }
            Add(ref _attributes, ref _attributeCount, new TextRange(nameStart, nameLength, valueStart, position - valueStart));
            position++;
        }
        element.EndAttribute = _attributeCount;
        bool empty = position < xml.Length && xml[position] == ' ';
        position += empty ? 3 : 1;
        element.EndElement = _elementCount + 1;
        element.EndText = _textCount;
        if (!empty) {
            parent = _elementCount;
        }
        Add(ref _elements, ref _elementCount, element);
        return true;
    }

    /// <summary>The renderer verifies names. Only a prefix or a processing instruction needs the strict parser.</summary>
    private bool TryScanName(ref int position) {
        string xml = _xml;
        int start = position;
        while (position < xml.Length) {
            char character = xml[position];
            if (character is ' ' or '>' or '=') {
                return position > start;
            }
            if (character is ':' or '?' or '!') {
                return false;
            }
            position++;
        }
        return false;
    }

    private bool TryScanText(ref int position, char end, bool isAttribute) {
        string xml = _xml;
        while (position < xml.Length) {
            char character = xml[position];
            if (character is > '>' and < '\uD800') {
                position++;
                continue;
            }
            if (character == end) {
                return true;
            }
            if (character == '&') {
                if (!TryDecode(xml, position, out _, out int length)) {
                    return false;
                }
                position += length;
                continue;
            }
            if (character < ' ' ? isAttribute || character is not ('\t' or '\n') : character > '\uFFFD') {
                return false;
            }
            if (char.IsSurrogate(character)) {
                if (position + 1 >= xml.Length || !char.IsSurrogatePair(character, xml[position + 1])) {
                    return false;
                }
                position++;
            }
            position++;
        }
        return false;
    }

    private bool IsAcceptableAttribute(int firstAttribute, int nameStart, int nameLength, int valueStart) {
        for (int index = firstAttribute; index < _attributeCount; index++) {
            if (_attributes[index].NameLength == nameLength &&
                string.CompareOrdinal(_xml, _attributes[index].NameStart, _xml, nameStart, nameLength) == 0) {
                return false;
            }
        }
        // XML reserves two namespace names that no declaration may use.
        return _attributeCount - firstAttribute < 32 &&
               (!Matches(nameStart, nameLength, "xmlns") ||
                string.CompareOrdinal(_xml, valueStart, "http://www.w3.org/", 0, 18) != 0);
    }

    private bool TryProject(SavedEventXmlFields fields) {
        int system = FindDescendant("System");
        if (system < 0) {
            return false;
        }
        int provider = FindChild(system, "Provider");
        int correlation = FindChild(system, "Correlation");
        int execution = FindChild(system, "Execution");
        int eventId = FindChild(system, "EventID");
        fields.ProviderName = ReadAttribute(provider, "Name");
        fields.ProviderId = ReadAttribute(provider, "Guid");
        fields.EventId = ReadValue(eventId);
        fields.Qualifiers = ReadAttribute(eventId, "Qualifiers");
        fields.UserId = ReadAttribute(FindChild(system, "Security"), "UserID");
        fields.RecordId = ReadValue(FindChild(system, "EventRecordID"));
        fields.Channel = ReadValue(FindChild(system, "Channel"));
        fields.Computer = ReadValue(FindChild(system, "Computer"));
        fields.TimeCreated = ReadAttribute(FindChild(system, "TimeCreated"), "SystemTime");
        fields.Version = ReadValue(FindChild(system, "Version"));
        fields.Level = ReadValue(FindChild(system, "Level"));
        fields.Task = ReadValue(FindChild(system, "Task"));
        fields.Opcode = ReadValue(FindChild(system, "Opcode"));
        fields.Keywords = ReadValue(FindChild(system, "Keywords"));
        fields.ProcessId = ReadAttribute(execution, "ProcessID");
        fields.ThreadId = ReadAttribute(execution, "ThreadID");
        fields.ActivityId = ReadAttribute(correlation, "ActivityID");
        fields.RelatedActivityId = ReadAttribute(correlation, "RelatedActivityID");

        // Every element after System can hold one value at most.
        fields.ReserveData(_elementCount - _elements[system].EndElement);
        int eventData = FindDescendant("EventData");
        for (int index = eventData + 1; eventData >= 0 && index < _elements[eventData].EndElement;
             index = _elements[index].EndElement) {
            fields.AddEventData(ReadAttribute(index, "Name"), ReadValue(index));
        }
        int userData = FindDescendant("UserData");
        for (int index = userData + 1; userData >= 0 && index < _elements[userData].EndElement; index++) {
            if (!_elements[index].HasChildren) {
                fields.Data[ToText(_elements[index].NameStart, _elements[index].NameLength)] = ReadValue(index);
            }
        }
        return true;
    }

    private int FindDescendant(string name) {
        for (int index = 0; index < _elementCount; index++) {
            if (Matches(_elements[index].NameStart, _elements[index].NameLength, name)) {
                return index;
            }
        }
        return -1;
    }

    private int FindChild(int parent, string name) {
        for (int index = parent + 1; index < _elements[parent].EndElement; index = _elements[index].EndElement) {
            if (Matches(_elements[index].NameStart, _elements[index].NameLength, name)) {
                return index;
            }
        }
        return -1;
    }

    private string ReadAttribute(int element, string name) {
        if (element >= 0) {
            for (int index = _elements[element].FirstAttribute; index < _elements[element].EndAttribute; index++) {
                if (Matches(_attributes[index].NameStart, _attributes[index].NameLength, name)) {
                    return ToText(_attributes[index].Start, _attributes[index].Length);
                }
            }
        }
        return string.Empty;
    }

    private string ReadValue(int element) {
        if (element < 0) {
            return string.Empty;
        }
        int first = _elements[element].FirstText;
        int end = _elements[element].EndText;
        string value = first < end ? ToText(_texts[first].Start, _texts[first].Length) : string.Empty;
        if (end - first > 1) {
            var builder = new System.Text.StringBuilder(value);
            for (int index = first + 1; index < end; index++) {
                builder.Append(ToText(_texts[index].Start, _texts[index].Length));
            }
            value = builder.ToString();
        }
        return value;
    }

    private bool Matches(int start, int length, string value) =>
        length == value.Length && string.CompareOrdinal(_xml, start, value, 0, length) == 0;

    private string ToText(int start, int length) {
        if (length == 0) {
            return string.Empty;
        }
        string xml = _xml;
        int firstReference = xml.IndexOf('&', start, length);
        if (firstReference >= 0) {
            var builder = new System.Text.StringBuilder(length);
            int position = start;
            int end = start + length;
            while (position < end) {
                if (xml[position] == '&' && TryDecode(xml, position, out char decoded, out int consumed)) {
                    builder.Append(decoded);
                    position += consumed;
                } else {
                    builder.Append(xml[position++]);
                }
            }
            return builder.ToString();
        }
        if (length > MaximumPooledLength) {
            return xml.Substring(start, length);
        }
        uint hash = (uint)length;
        for (int index = start; index < start + length; index++) {
            hash = unchecked(hash * 31 + xml[index]);
        }
        ref string? slot = ref _pool[hash % PoolSize];
        if (slot == null || slot.Length != length || string.CompareOrdinal(slot, 0, xml, start, length) != 0) {
            slot = xml.Substring(start, length);
        }
        return slot;
    }

    /// <summary>Decodes the character references that the renderer writes.</summary>
    private static bool TryDecode(string xml, int position, out char character, out int length) {
        foreach ((string reference, char value) in References) {
            if (string.CompareOrdinal(xml, position, reference, 0, reference.Length) == 0) {
                character = value;
                length = reference.Length;
                return true;
            }
        }
        character = '\0';
        length = 0;
        return false;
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
        internal int NameStart;
        internal int NameLength;
        internal int Parent;
        internal int FirstAttribute;
        internal int EndAttribute;
        internal int FirstText;
        internal int EndText;
        internal int EndElement;
        internal bool HasChildren;
    }

    private readonly struct TextRange {
        internal TextRange(int nameStart, int nameLength, int start, int length) {
            NameStart = nameStart;
            NameLength = nameLength;
            Start = start;
            Length = length;
        }

        internal int NameStart { get; }
        internal int NameLength { get; }
        internal int Start { get; }
        internal int Length { get; }
    }
}

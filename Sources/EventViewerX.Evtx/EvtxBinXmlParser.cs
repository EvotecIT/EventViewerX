using System.Text;
using System.Xml;

namespace EventViewerX.Evtx;

/// <summary>
/// Reads the BinXML grammar from [MS-EVEN6] 2.2.12 out of one chunk. Chunks store names and template
/// definitions once and refer to them by chunk offset, so both are cached until the next chunk.
/// <see cref="EvtxTemplateCache"/> recognizes a definition that an earlier chunk had as well.
/// </summary>
internal sealed class EvtxBinXmlParser {
    internal const int MaximumDepth = 128;
    internal const int MaximumTokens = 100_000;
    internal const int NameHeaderSize = 8;
    private const int TemplateHeaderSize = 24;

    private readonly Dictionary<uint, EvtxName> _names = new();
    private readonly Dictionary<uint, EvtxTemplateDefinition> _templates = new();
    private readonly EvtxTemplateCache _earlierTemplates = new();
    private readonly List<EvtxNameReference> _definitionNames = new();
    private readonly EvtxTextBuffer _text = new();
    // Records of one kind follow each other, so their values can use the same array.
    private EvtxBinXmlValue[] _recordValues = Array.Empty<EvtxBinXmlValue>();
    private bool _recordValuesUsed;
    private byte[] _chunk = Array.Empty<byte>();
    private int _chunkLength;
    private long _chunkIndex = -1;
    private int _position;
    private int _end;
    private int _tokens;
    private int _definitionTokens;
    // Where the body of the definition starts that is being read, or -1 outside of definitions.
    private int _definitionStart = -1;

    internal byte[] Chunk => _chunk;

    internal void BeginRecord(in EvtxRecord record) {
        if (_chunkIndex != record.ChunkIndex) {
            _names.Clear();
            _templates.Clear();
            _chunkIndex = record.ChunkIndex;
        }
        _chunk = record.Chunk;
        _chunkLength = record.ChunkLength;
        _tokens = _definitionTokens = 0;
        _recordValuesUsed = false;
    }

    /// <summary>
    /// Reads the fragments in a bounded region. A record or nested value contains either template instances
    /// or literal elements, as written by rendered event subscriptions.
    /// </summary>
    internal List<EvtxBinXmlTemplateInstance> ReadFragments(int start, int end) {
        _position = start;
        _end = end;
        var fragments = new List<EvtxBinXmlTemplateInstance>(1);
        while (_position < _end) {
            byte token = _chunk[_position];
            switch (token) {
                case 0x00:
                    return fragments;
                case 0x0C:
                    fragments.Add(ReadTemplateInstance());
                    break;
                case 0x01:
                case 0x41:
                    fragments.Add(new EvtxBinXmlTemplateInstance(
                        ReadElement(0, isTemplate: false),
                        Array.Empty<EvtxBinXmlValue>()));
                    break;
                case 0x0F:
                    ReadFragmentHeader();
                    break;
                default:
                    throw Damaged($"Unsupported BinXML fragment token 0x{token:X2}.");
            }
        }
        return fragments;
    }

    /// <summary>Reads fragments that rendering reads again, so their tokens don't count twice.</summary>
    internal List<EvtxBinXmlTemplateInstance> PeekFragments(int start, int end) {
        int tokens = TokensWithoutDefinitions;
        List<EvtxBinXmlTemplateInstance> fragments = ReadFragments(start, end);
        TokensWithoutDefinitions = tokens;
        return fragments;
    }

    /// <summary>
    /// Gets or sets the tokens of this record apart from template definitions. Definitions stay cached when a record
    /// is written again from the start, so their tokens have to stay counted.
    /// </summary>
    internal int TokensWithoutDefinitions {
        get => _tokens - _definitionTokens;
        set => _tokens = value + _definitionTokens;
    }

    internal void CountToken(int depth) {
        if (depth >= MaximumDepth) {
            throw new InvalidDataException($"The EVTX record nests more than {MaximumDepth} elements.");
        }
        CountTokens(1);
    }

    internal void CountTokens(int count) {
        _tokens += count;
        if (_tokens > MaximumTokens) {
            throw new InvalidDataException($"The EVTX record exceeds {MaximumTokens} tokens.");
        }
    }

    private void ReadFragmentHeader() {
        CountToken(0);
        Require(4);
        _position += 4;
    }

    private EvtxBinXmlTemplateInstance ReadTemplateInstance() {
        CountToken(0);
        Require(10);
        // Token, version and a short template identifier precede the definition offset.
        uint definitionOffset = BitConverter.ToUInt32(_chunk, _position + 6);
        _position += 10;
        EvtxTemplateDefinition definition = ReadTemplateDefinition(definitionOffset);
        if (definitionOffset == (uint)_position) {
            Require(TemplateHeaderSize + definition.Length);
            _position += TemplateHeaderSize + definition.Length;
        }

        uint count = ReadUInt32();
        if (count > (uint)(_end - _position) / 4) {
            throw Damaged("The substitution count is outside the record.");
        }
        // Every declared value costs work, even when nested instances reuse the same bytes.
        CountTokens((int)count);
        EvtxBinXmlValue[] values = GetValueArray((int)count);
        int specification = _position;
        int data = _position + values.Length * 4;
        for (int index = 0; index < values.Length; index++, specification += 4) {
            int length = BitConverter.ToUInt16(_chunk, specification);
            if (length > _end - data) {
                throw Damaged("A substitution value is outside the record.");
            }
            values[index] = new EvtxBinXmlValue(_chunk[specification + 2], data, length);
            data += length;
        }
        _position = data;
        return new EvtxBinXmlTemplateInstance(definition.Root, values);
    }

    /// <summary>Reuses one array for the first instance of each record. Nested instances get their own.</summary>
    private EvtxBinXmlValue[] GetValueArray(int count) {
        if (_recordValuesUsed) {
            return new EvtxBinXmlValue[count];
        }
        _recordValuesUsed = true;
        if (_recordValues.Length != count) {
            _recordValues = new EvtxBinXmlValue[count];
        }
        return _recordValues;
    }

    private EvtxTemplateDefinition ReadTemplateDefinition(uint offset) {
        if (_templates.TryGetValue(offset, out EvtxTemplateDefinition? cached)) {
            return cached;
        }
        if (offset < EvtxContainer.ChunkHeaderSize || offset > _chunkLength - TemplateHeaderSize) {
            throw Damaged("The template definition offset is outside its chunk.");
        }
        int start = (int)offset + TemplateHeaderSize;
        uint length = BitConverter.ToUInt32(_chunk, start - 4);
        if (length > _chunkLength - start) {
            throw Damaged("The template definition is outside its chunk.");
        }
        var id = new Guid(
            BitConverter.ToInt32(_chunk, start - 20), BitConverter.ToInt16(_chunk, start - 16), BitConverter.ToInt16(_chunk, start - 14),
            _chunk[start - 12], _chunk[start - 11], _chunk[start - 10], _chunk[start - 9],
            _chunk[start - 8], _chunk[start - 7], _chunk[start - 6], _chunk[start - 5]);
        if (_earlierTemplates.Find(id, _chunk, _chunkLength, start, (int)length) is { } earlier) {
            CountTokens(earlier.Tokens);
            _definitionTokens += earlier.Tokens;
            _templates.Add(offset, earlier);
            return earlier;
        }

        int savedPosition = _position;
        int savedEnd = _end;
        int savedTokens = _tokens;
        _definitionNames.Clear();
        _definitionStart = start;
        try {
            _position = start;
            _end = start + (int)length;
            while (PeekByte() == 0x0F) {
                ReadFragmentHeader();
            }
            EvtxBinXmlElement root = ReadElement(0, isTemplate: true);
            var definition = new EvtxTemplateDefinition(root, _tokens - savedTokens, _chunk, start, (int)length, _definitionNames);
            _templates.Add(offset, definition);
            _earlierTemplates.Keep(id, definition);
            _definitionTokens += definition.Tokens;
            return definition;
        } finally {
            _position = savedPosition;
            _end = savedEnd;
            _definitionStart = -1;
        }
    }

    private EvtxBinXmlElement ReadElement(int depth, bool isTemplate) {
        CountToken(depth);
        byte token = ReadByte();
        if (token != 0x01 && token != 0x41) {
            throw Damaged($"Expected an open-element token but found 0x{token:X2}.");
        }

        // The dependency identifier always precedes the length in a template definition.
        // Literal fragments normally omit it, but some writers retain it.
        int dependency = EvtxBinXmlElement.NoDependency;
        int layoutStart = _position;
        uint length = isTemplate ? 0 : ReadUInt32();
        if (isTemplate || length > _end - _position) {
            _position = layoutStart;
            dependency = ReadUInt16();
            length = ReadUInt32();
            if (length > _end - _position) {
                throw Damaged("The open-element length is outside its fragment.");
            }
        }
        int elementEnd = _position + (int)length;

        var element = new EvtxBinXmlElement(
            ReadName(),
            isTemplate ? dependency : EvtxBinXmlElement.NoDependency);
        if (token == 0x41) {
            uint attributeBytes = ReadUInt32();
            if (attributeBytes > elementEnd - _position) {
                throw Damaged("The attribute list extends beyond its element.");
            }
            int attributeEnd = _position + (int)attributeBytes;
            while (_position < attributeEnd) {
                ReadAttribute(element, attributeEnd, depth, isTemplate);
            }
            if (_position != attributeEnd) {
                throw Damaged("The attribute list ended at an unexpected offset.");
            }
        }

        byte close = ReadByte();
        if (close == 0x03) {
            _position = elementEnd;
            element.Seal();
            return element;
        }
        if (close != 0x02) {
            throw Damaged($"Expected an element-close token but found 0x{close:X2}.");
        }
        while (_position < elementEnd) {
            byte next = PeekByte();
            if (next == 0x04) {
                _position = elementEnd;
                element.Seal();
                return element;
            }
            element.Content.Add(next == 0x01 || next == 0x41
                ? EvtxBinXmlNode.FromElement(ReadElement(depth + 1, isTemplate))
                : ReadCharacterData(depth, isTemplate, isAttribute: false));
        }
        throw Damaged("An element has no end-element token.");
    }

    private void ReadAttribute(EvtxBinXmlElement element, int attributeEnd, int depth, bool isTemplate) {
        CountToken(depth);
        byte token = ReadByte();
        if (token != 0x06 && token != 0x46) {
            throw Damaged($"Expected an attribute token but found 0x{token:X2}.");
        }
        string name = ReadName();
        var value = new List<EvtxBinXmlNode>(1);
        while (_position < attributeEnd && (_chunk[_position] & 0x3F) != 0x06) {
            value.Add(ReadCharacterData(depth, isTemplate, isAttribute: true));
        }
        element.Attributes.Add(new EvtxBinXmlAttribute(name, value));
    }

    private EvtxBinXmlNode ReadCharacterData(int depth, bool isTemplate, bool isAttribute) {
        CountToken(depth);
        byte token = ReadByte();
        switch (token) {
            case 0x05:
            case 0x45:
                byte valueType = ReadByte();
                if (valueType != EvtxValueType.String) {
                    throw Damaged($"Literal text uses unsupported BinXML value type 0x{valueType:X2}.");
                }
                return ReadEscapedText(isAttribute);
            case 0x07 or 0x47 when !isAttribute:
                // Escaped text has the same XML value and cannot end the section early.
                return ReadEscapedText(isAttribute);
            case 0x08:
            case 0x48:
                char character = (char)ReadUInt16();
                // A forbidden character stays as it is, like in text, so it is not mistaken for damage.
                return EvtxBinXmlNode.FromMarkup(
                    XmlConvert.IsXmlChar(character) ? $"&#{(int)character};" : character.ToString(), isUnusual: true);
            case 0x09:
            case 0x49:
                string entity = ReadName();
                if (entity is not ("quot" or "apos" or "amp" or "lt" or "gt")) {
                    throw Damaged("The record uses an undeclared XML entity.");
                }
                return EvtxBinXmlNode.FromMarkup($"&{entity};");
            case 0x0A when !isAttribute:
                string target = ReadName();
                if (ReadByte() != 0x0B) {
                    throw Damaged("A processing instruction has no data token.");
                }
                string data = ReadText();
                if (data.Contains("?>")) {
                    throw Damaged("A processing instruction contains its own terminator.");
                }
                return EvtxBinXmlNode.FromMarkup($"<?{target} {data}?>", isUnusual: true);
            case 0x0D or 0x0E when isTemplate:
                int slot = ReadUInt16();
                ReadByte(); // The instance carries the authoritative value type.
                return EvtxBinXmlNode.FromSubstitution(slot, optional: token == 0x0E);
            default:
                throw Damaged($"Unsupported BinXML token 0x{token:X2}.");
        }
    }

    private EvtxBinXmlNode ReadEscapedText(bool isAttribute) {
        Require(2);
        int bytes = BitConverter.ToUInt16(_chunk, _position) * 2;
        _position += 2;
        Require(bytes);
        _text.Clear();
        // The length is explicit, so a final NUL belongs to the text.
        _text.AppendEscaped(_chunk, _position, _position + bytes, isAttribute);
        _position += bytes;
        return EvtxBinXmlNode.FromMarkup(_text.ToString(), _text.IsUnusual);
    }

    private string ReadText() {
        int bytes = ReadUInt16() * 2;
        Require(bytes);
        string value = Encoding.Unicode.GetString(_chunk, _position, bytes);
        _position += bytes;
        return value;
    }

    private string ReadName() {
        uint offset = ReadUInt32();
        if (!_names.TryGetValue(offset, out EvtxName? name)) {
            if (offset < EvtxContainer.ChunkHeaderSize || offset > _chunkLength - NameHeaderSize) {
                throw Damaged("A BinXML name offset is outside its chunk.");
            }
            int start = (int)offset + NameHeaderSize;
            int bytes = BitConverter.ToUInt16(_chunk, start - 2) * 2;
            if (bytes > _chunkLength - start - 2) {
                throw Damaged("A BinXML name is truncated.");
            }
            string value = Encoding.Unicode.GetString(_chunk, start, bytes);
            try {
                XmlConvert.VerifyName(value);
            } catch (Exception exception) when (exception is XmlException or ArgumentException) {
                throw Damaged("A BinXML name is not a valid XML name.");
            }
            name = new EvtxName(value, NameHeaderSize + bytes + 2);
            _names.Add(offset, name);
        }
        bool isInline = offset == (uint)_position;
        if (_definitionStart >= 0) {
            _definitionNames.Add(new EvtxNameReference(_position - 4 - _definitionStart, name.Value, isInline));
        }
        if (isInline) {
            Require(name.Size);
            _position += name.Size;
        }
        return name.Value;
    }

    private byte PeekByte() {
        Require(1);
        return _chunk[_position];
    }

    private byte ReadByte() {
        Require(1);
        return _chunk[_position++];
    }

    private ushort ReadUInt16() {
        Require(2);
        ushort value = BitConverter.ToUInt16(_chunk, _position);
        _position += 2;
        return value;
    }

    private uint ReadUInt32() {
        Require(4);
        uint value = BitConverter.ToUInt32(_chunk, _position);
        _position += 4;
        return value;
    }

    private void Require(int bytes) {
        if (bytes > _end - _position) {
            throw Damaged("The BinXML data is truncated.");
        }
    }

    private static EvtxDamagedDataException Damaged(string message) => new(message);

    private sealed class EvtxName {
        internal EvtxName(string value, int size) {
            Value = value;
            Size = size;
        }

        internal string Value { get; }
        internal int Size { get; }
    }
}

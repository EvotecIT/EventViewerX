using System.Text;
using EventViewerX.Evtx;

namespace EventViewerX.Portability.Tests;

/// <summary>Builds small EVTX files from BinXML pieces, so tests can state exact bytes without real event logs.</summary>
internal sealed class SyntheticEvtx {
    private const int FileHeaderSize = 4096;
    private const int ChunkSize = 65536;
    private const int FirstRecord = 512;
    private readonly List<byte[]> _chunks = new();
    private MemoryStream _chunk = new();
    private readonly Dictionary<string, uint> _names = new(StringComparer.Ordinal);
    private long _nextRecord = 1;
    private long _firstRecord = 1;
    private uint _lastRecordOffset;

    internal SyntheticEvtx() => StartChunk();

    internal static readonly DateTime Written = new(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
    internal uint Position => (uint)_chunk.Position;

    /// <summary>Adds one record and returns its chunk offset.</summary>
    internal uint AddRecord(Action<SyntheticEvtx> payload) {
        uint start = Position;
        U32(0x2A2A).U32(0).U64((ulong)_nextRecord++).U64((ulong)Written.ToFileTimeUtc());
        payload(this);
        while ((Position + 4 - start) % 8 != 0) {
            U8(0);
        }
        uint size = Position + 4 - start;
        U32(size);
        Patch(start + 4, size);
        _lastRecordOffset = start;
        return start;
    }

    /// <summary>Adds an event whose EventData elements are written by the caller inside a template definition.</summary>
    internal uint AddTemplateEvent(Action<SyntheticEvtx> eventData, params (byte Type, byte[] Data)[] values) =>
        AddRecord(chunk => chunk.Fragment().TemplateInstance(definition => definition.Event(eventData), values));

    internal void EndChunk() {
        byte[] bytes = _chunk.ToArray();
        uint free = (uint)bytes.Length;
        Array.Resize(ref bytes, ChunkSize);
        Encoding.ASCII.GetBytes("ElfChnk\0").CopyTo(bytes, 0);
        BitConverter.GetBytes(_firstRecord).CopyTo(bytes, 8);
        BitConverter.GetBytes(_nextRecord - 1).CopyTo(bytes, 16);
        BitConverter.GetBytes(_firstRecord).CopyTo(bytes, 24);
        BitConverter.GetBytes(_nextRecord - 1).CopyTo(bytes, 32);
        BitConverter.GetBytes(128u).CopyTo(bytes, 40);
        BitConverter.GetBytes(_lastRecordOffset).CopyTo(bytes, 44);
        BitConverter.GetBytes(free).CopyTo(bytes, 48);
        BitConverter.GetBytes(EvtxChecksum.Compute(bytes, FirstRecord, (int)free - FirstRecord)).CopyTo(bytes, 52);
        var header = new byte[120 + 384];
        bytes.AsSpan(0, 120).CopyTo(header);
        bytes.AsSpan(128, 384).CopyTo(header.AsSpan(120));
        BitConverter.GetBytes(EvtxChecksum.Compute(header, 0, header.Length)).CopyTo(bytes, 124);
        _chunks.Add(bytes);
        StartChunk();
    }

    internal byte[] ToArray() {
        if (Position > FirstRecord) {
            EndChunk();
        }
        var file = new byte[FileHeaderSize + _chunks.Count * ChunkSize];
        Encoding.ASCII.GetBytes("ElfFile\0").CopyTo(file, 0);
        BitConverter.GetBytes((long)_chunks.Count - 1).CopyTo(file, 16);
        BitConverter.GetBytes(_nextRecord).CopyTo(file, 24);
        BitConverter.GetBytes(128u).CopyTo(file, 32);
        BitConverter.GetBytes((ushort)1).CopyTo(file, 36);
        BitConverter.GetBytes((ushort)3).CopyTo(file, 38);
        BitConverter.GetBytes((ushort)FileHeaderSize).CopyTo(file, 40);
        BitConverter.GetBytes((ushort)_chunks.Count).CopyTo(file, 42);
        BitConverter.GetBytes(EvtxChecksum.Compute(file, 0, 120)).CopyTo(file, 124);
        for (int index = 0; index < _chunks.Count; index++) {
            _chunks[index].CopyTo(file, FileHeaderSize + index * ChunkSize);
        }
        return file;
    }

    internal SyntheticEvtx U8(byte value) { _chunk.WriteByte(value); return this; }
    internal SyntheticEvtx U16(ushort value) => Raw(BitConverter.GetBytes(value));
    internal SyntheticEvtx U32(uint value) => Raw(BitConverter.GetBytes(value));
    internal SyntheticEvtx U64(ulong value) => Raw(BitConverter.GetBytes(value));
    internal SyntheticEvtx Raw(byte[] value) { _chunk.Write(value); return this; }
    internal SyntheticEvtx Fragment() => U8(0x0F).U8(1).U8(1).U8(0);

    internal SyntheticEvtx Text(string value) {
        U8(0x05).U8(0x01).U16((ushort)value.Length);
        return Raw(Encoding.Unicode.GetBytes(value));
    }

    internal SyntheticEvtx Substitution(ushort slot, byte type = 0x01, bool optional = false) =>
        U8(optional ? (byte)0x0E : (byte)0x0D).U16(slot).U8(type);

    internal SyntheticEvtx Name(string value) {
        if (_names.TryGetValue(value, out uint offset)) {
            return U32(offset);
        }
        offset = Position + 4;
        _names[value] = offset;
        uint hash = 0;
        foreach (char character in value) {
            hash = unchecked(hash * 65599 + character);
        }
        U32(offset).U32(0).U16((ushort)hash).U16((ushort)value.Length);
        return Raw(Encoding.Unicode.GetBytes(value)).U16(0);
    }

    /// <summary>Writes an element. Template elements carry a dependency identifier; literal elements do not.</summary>
    internal SyntheticEvtx Element(
        string name,
        Action<SyntheticEvtx>? content = null,
        (string Name, Action<SyntheticEvtx> Value)[]? attributes = null,
        ushort? dependency = 0xFFFF) {

        bool hasAttributes = attributes is { Length: > 0 };
        U8(hasAttributes ? (byte)0x41 : (byte)0x01);
        if (dependency.HasValue) {
            U16(dependency.Value);
        }
        uint length = Position;
        U32(0).Name(name);
        if (hasAttributes) {
            uint attributeLength = Position;
            U32(0);
            for (int index = 0; index < attributes!.Length; index++) {
                U8(index + 1 < attributes.Length ? (byte)0x46 : (byte)0x06).Name(attributes[index].Name);
                attributes[index].Value(this);
            }
            Patch(attributeLength, Position - attributeLength - 4);
        }
        if (content == null) {
            U8(0x03);
        } else {
            U8(0x02);
            content(this);
            U8(0x04);
        }
        Patch(length, Position - length - 4);
        return this;
    }

    /// <summary>Writes a complete Event element with the System fields that the reader requires.</summary>
    internal SyntheticEvtx Event(Action<SyntheticEvtx> eventData, ushort? dependency = 0xFFFF) {
        const string eventNamespace = "http://schemas.microsoft.com/win/2004/08/events/event";
        string number = (_nextRecord - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return Element("Event", root => root
            .Element("System", system => system
                .Element("Provider", null, [("Name", value => value.Text("Synthetic"))], dependency)
                .Element("EventID", value => value.Text("7"), null, dependency)
                .Element("TimeCreated", null, [("SystemTime", value => value.Text("2026-01-02T03:04:05.0000000Z"))], dependency)
                .Element("EventRecordID", value => value.Text(number), null, dependency)
                .Element("Channel", value => value.Text("Synthetic"), null, dependency)
                .Element("Computer", value => value.Text("host.example.test"), null, dependency), null, dependency)
            .Element("EventData", eventData, null, dependency),
            [("xmlns", value => value.Text(eventNamespace))], dependency);
    }

    internal SyntheticEvtx TemplateInstance(
        Action<SyntheticEvtx> definition,
        params (byte Type, byte[] Data)[] values) {

        uint offset = Position + 10;
        TemplateReference(offset).U32(0).Raw(new byte[16]);
        uint length = Position;
        U32(0).Fragment();
        definition(this);
        U8(0);
        Patch(length, Position - length - 4);
        return Values(values);
    }

    internal SyntheticEvtx TemplateReference(uint definitionOffset) => U8(0x0C).U8(1).U32(1).U32(definitionOffset);

    internal SyntheticEvtx Values(params (byte Type, byte[] Data)[] values) {
        U32((uint)values.Length);
        foreach ((byte type, byte[] data) in values) {
            U16((ushort)data.Length).U8(type).U8(0);
        }
        foreach ((_, byte[] data) in values) {
            Raw(data);
        }
        return this;
    }

    /// <summary>Makes later names independent of the ones already stored in this chunk.</summary>
    internal void ForgetNames() => _names.Clear();

    internal void Patch(uint offset, uint value) {
        long position = _chunk.Position;
        _chunk.Position = offset;
        U32(value);
        _chunk.Position = position;
    }

    private void StartChunk() {
        _chunk = new MemoryStream();
        _chunk.Write(new byte[FirstRecord]);
        _names.Clear();
        _firstRecord = _nextRecord;
        _lastRecordOffset = 0;
    }
}

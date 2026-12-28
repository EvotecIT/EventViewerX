using System.Runtime.InteropServices;

namespace EventViewerX.Evtx;

/// <summary>
/// Keeps parsed template definitions for later chunks. Every chunk stores the templates it uses again, and parsing
/// them takes a large part of a read. A definition is used again only if its bytes are the same, apart from the
/// chunk offsets of names, and if those offsets lead to the same names.
/// </summary>
internal sealed class EvtxTemplateCache {
    // Real files need far less. The limits keep a crafted file from filling the memory.
    private const int MaximumDefinitions = 1024;
    private const int MaximumWeight = 1024 * 1024;
    private readonly Dictionary<(Guid Id, int Length), EvtxTemplateDefinition> _definitions = new();
    private int _weight;

    /// <summary>Finds the definition whose body starts at an offset. The body must be inside the chunk.</summary>
    internal EvtxTemplateDefinition? Find(Guid id, byte[] chunk, int chunkLength, int start, int length) =>
        _definitions.TryGetValue((id, length), out EvtxTemplateDefinition? definition) &&
        definition.IsSame(chunk, chunkLength, start)
            ? definition
            : null;

    internal void Keep(Guid id, EvtxTemplateDefinition definition) {
        (Guid, int) key = (id, definition.Length);
        if (_definitions.TryGetValue(key, out EvtxTemplateDefinition? previous)) {
            _definitions.Remove(key);
            _weight -= previous.Weight;
        }
        if (_definitions.Count >= MaximumDefinitions || _weight + definition.Weight > MaximumWeight) {
            _definitions.Clear();
            _weight = 0;
        }
        if (definition.Weight <= MaximumWeight) {
            _definitions.Add(key, definition);
            _weight += definition.Weight;
        }
    }
}

/// <summary>A parsed template definition, which holds nothing that depends on its chunk.</summary>
internal sealed class EvtxTemplateDefinition {
    private readonly byte[] _body;
    private readonly EvtxNameReference[] _names;

    internal EvtxTemplateDefinition(
        EvtxBinXmlElement root, int tokens, byte[] chunk, int start, int length, List<EvtxNameReference> names) {

        Root = root;
        Tokens = tokens;
        _body = new byte[length];
        Buffer.BlockCopy(chunk, start, _body, 0, length);
        _names = names.ToArray();
        // Many elements can refer to one long name, and each keeps its own text.
        long weight = length;
        foreach (EvtxNameReference name in _names) {
            weight += name.Value.Length;
        }
        Weight = (int)Math.Min(int.MaxValue / 2, weight);
    }

    internal EvtxBinXmlElement Root { get; }
    /// <summary>Gets the tokens that parsing counted.</summary>
    internal int Tokens { get; }
    /// <summary>Gets the length of the body without the definition's header.</summary>
    internal int Length => _body.Length;
    /// <summary>Gets a measure of the memory that the definition needs.</summary>
    internal int Weight { get; }

    /// <summary>Returns whether parsing the body at an offset would give this definition.</summary>
    internal bool IsSame(byte[] chunk, int chunkLength, int start) {
        ReadOnlySpan<byte> body = _body;
        ReadOnlySpan<byte> other = chunk.AsSpan(start, _body.Length);
        int position = 0;
        foreach (EvtxNameReference name in _names) {
            int length = name.Position - position;
            if (!body.Slice(position, length).SequenceEqual(other.Slice(position, length))) {
                return false;
            }
            position = name.Position + 4;
            uint offset = BitConverter.ToUInt32(chunk, start + name.Position);
            if (offset == (uint)(start + position) != name.IsInline) {
                return false;
            }
            if (name.IsInline) {
                // The name follows, and its first four bytes are the offset of another name.
                position += 4;
            } else if (!IsSameName(name.Value, chunk, chunkLength, offset)) {
                return false;
            }
        }
        return body.Slice(position).SequenceEqual(other.Slice(position));
    }

    private static bool IsSameName(string name, byte[] chunk, int chunkLength, uint offset) {
        int bytes = name.Length * 2;
        if (offset < EvtxContainer.ChunkHeaderSize || offset > chunkLength - EvtxBinXmlParser.NameHeaderSize - bytes - 2) {
            return false;
        }
        int start = (int)offset + EvtxBinXmlParser.NameHeaderSize;
        return BitConverter.ToUInt16(chunk, start - 2) == name.Length &&
               MemoryMarshal.AsBytes(name.AsSpan()).SequenceEqual(chunk.AsSpan(start, bytes));
    }
}

/// <summary>A place in a template definition that names an element, an attribute or an entity by chunk offset.</summary>
internal readonly struct EvtxNameReference {
    internal EvtxNameReference(int position, string value, bool isInline) {
        Position = position;
        Value = value;
        IsInline = isInline;
    }

    /// <summary>Gets where the offset is, counted from the start of the definition's body.</summary>
    internal int Position { get; }
    internal string Value { get; }
    /// <summary>Gets whether the name itself follows the offset.</summary>
    internal bool IsInline { get; }
}

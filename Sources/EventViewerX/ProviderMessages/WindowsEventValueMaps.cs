using System.Buffers.Binary;
using System.Text;

namespace EventViewerX.Native;

/// <summary>A list of numbers and the texts that stand for them, by the numbers of the texts in the message table.</summary>
internal sealed class WindowsEventValueMap {
    internal WindowsEventValueMap(string name, bool flags, IReadOnlyList<KeyValuePair<uint, uint>> texts) {
        Name = name;
        Flags = flags;
        Texts = texts;
    }

    internal string Name { get; }
    /// <summary>Whether a value can have several of the texts, one for each bit.</summary>
    internal bool Flags { get; }
    internal IReadOnlyList<KeyValuePair<uint, uint>> Texts { get; }
}

/// <summary>
/// Finds which values of an event Windows replaces by words, such as "Absent" for 5000. Windows doesn't tell this
/// about a provider, so it is read from the compiled manifest in the program file (WEVT_TEMPLATE).
/// </summary>
internal static class WindowsEventValueMaps {
    private const int EventSize = 48;
    private const int ItemSize = 20;

    /// <summary>The maps of the events by the position of the value, starting with 1.</summary>
    internal static Dictionary<(int Id, byte Version), Dictionary<int, WindowsEventValueMap>> Parse(byte[] manifest, Guid provider) {
        var result = new Dictionary<(int, byte), Dictionary<int, WindowsEventValueMap>>();
        try {
            int events = FindEvents(manifest, provider);
            int count = events < 0 ? 0 : Int32(manifest, events + 8);
            var known = new Dictionary<int, WindowsEventValueMap?>();
            for (int index = 0; index < count; index++) {
                ReadOnlySpan<byte> item = manifest.AsSpan(events + 16 + index * EventSize, EventSize);
                int template = BinaryPrimitives.ReadInt32LittleEndian(item.Slice(20));
                if (template != 0 && ReadTemplate(manifest, template, known) is { Count: > 0 } maps) {
                    result[(BinaryPrimitives.ReadUInt16LittleEndian(item), item[2])] = maps;
                }
            }
        } catch (ArgumentOutOfRangeException) {
            // A damaged manifest gives what was read so far. The values then stay numbers.
        }
        return result;
    }

    private static int FindEvents(byte[] manifest, Guid provider) {
        if (!Has(manifest, 0, "CRIM")) {
            return -1;
        }
        int providers = Int32(manifest, 12);
        for (int index = 0; index < providers; index++) {
            int entry = 16 + index * 20;
            if (new Guid(manifest.AsSpan(entry, 16).ToArray()) != provider) {
                continue;
            }
            int offset = Int32(manifest, entry + 16);
            int parts = Int32(manifest, offset + 12);
            for (int part = 0; part < parts; part++) {
                int start = Int32(manifest, offset + 20 + part * 8);
                if (Has(manifest, start, "EVNT")) {
                    return start;
                }
            }
        }
        return -1;
    }

    private static Dictionary<int, WindowsEventValueMap> ReadTemplate(byte[] manifest, int template, Dictionary<int, WindowsEventValueMap?> known) {
        var maps = new Dictionary<int, WindowsEventValueMap>();
        if (!Has(manifest, template, "TEMP")) {
            return maps;
        }
        // Members of a structure follow the values of the event itself.
        int values = Int32(manifest, template + 8);
        int items = Int32(manifest, template + 16);
        for (int index = 0; index < values; index++) {
            int offset = Int32(manifest, items + index * ItemSize + 8);
            if (offset == 0) {
                continue;
            }
            if (!known.TryGetValue(offset, out WindowsEventValueMap? map)) {
                known[offset] = map = ReadMap(manifest, offset);
            }
            if (map != null) {
                maps[index + 1] = map;
            }
        }
        return maps;
    }

    private static WindowsEventValueMap? ReadMap(byte[] manifest, int offset) {
        bool flags = Has(manifest, offset, "BMAP");
        if (!flags && !Has(manifest, offset, "VMAP")) {
            return null;
        }
        int count = Int32(manifest, offset + 16);
        var texts = new List<KeyValuePair<uint, uint>>();
        for (int index = 0; index < count; index++) {
            texts.Add(new KeyValuePair<uint, uint>((uint)Int32(manifest, offset + 20 + index * 8), (uint)Int32(manifest, offset + 24 + index * 8)));
        }
        int name = Int32(manifest, offset + 8);
        return new WindowsEventValueMap(Encoding.Unicode.GetString(manifest.AsSpan(name + 4, Int32(manifest, name) - 4).ToArray()).TrimEnd('\0'), flags, texts);
    }

    private static int Int32(byte[] manifest, int offset) => BinaryPrimitives.ReadInt32LittleEndian(manifest.AsSpan(offset, 4));

    private static bool Has(byte[] manifest, int offset, string signature) {
        ReadOnlySpan<byte> found = manifest.AsSpan(offset, 4);
        return found[0] == signature[0] && found[1] == signature[1] && found[2] == signature[2] && found[3] == signature[3];
    }
}

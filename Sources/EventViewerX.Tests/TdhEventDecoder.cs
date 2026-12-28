using System.Runtime.InteropServices;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>
/// Decodes an event with the Windows trace decoder. It reads the provider DLL
/// directly, so no provider is installed and nothing is written to a log.
/// </summary>
internal static unsafe class TdhEventDecoder {
    private const int EventRecordSize = 112;
    private const int EventInformationHeaderSize = 112;
    private const int PropertyInformationSize = 24;
    private const int PropertyParameterLength = 2;
    private const int PropertyParameterCount = 4;
    private const uint InsufficientBuffer = 122;

    internal sealed class DecodedEvent {
        internal string Level { get; init; } = string.Empty;
        internal string Channel { get; init; } = string.Empty;
        internal string Keywords { get; init; } = string.Empty;
        internal string Task { get; init; } = string.Empty;
        internal string Opcode { get; init; } = string.Empty;
        internal string Message { get; init; } = string.Empty;
        internal Dictionary<string, string> Fields { get; } = new(StringComparer.Ordinal);
        internal int UnreadBytes { get; set; }
    }

    internal static void Load(string providerDll) =>
        Assert.Equal(0U, TdhLoadManifestFromBinary(providerDll));

    internal static DecodedEvent Decode(ManifestEventDefinition definition, IReadOnlyList<object?> payload) {
        using var buffer = new ManifestEventPayloadBuffer(definition, payload);
        byte[] data = Join(buffer.Descriptors);
        byte* record = stackalloc byte[EventRecordSize];
        new Span<byte>(record, EventRecordSize).Clear();
        fixed (byte* userData = data) {
            *(ushort*)record = 80;
            *(ushort*)(record + 4) = (ushort)(IntPtr.Size == 8 ? 0x40 : 0x20);
            *(Guid*)(record + 24) = definition.ProviderId;
            *(ushort*)(record + 40) = (ushort)definition.Id;
            record[42] = definition.Version;
            record[43] = definition.Channel;
            record[44] = definition.Level;
            record[45] = definition.Opcode;
            *(ushort*)(record + 46) = definition.Task;
            *(long*)(record + 48) = definition.Keywords;
            *(ushort*)(record + 86) = (ushort)data.Length;
            *(byte**)(record + 96) = userData;
            return Decode(record, userData, data.Length);
        }
    }

    private static DecodedEvent Decode(byte* record, byte* data, int remaining) {
        uint size = 0;
        Assert.Equal(InsufficientBuffer, TdhGetEventInformation(record, 0, null, null, ref size));
        byte[] information = new byte[size];
        fixed (byte* info = information) {
            Assert.Equal(0U, TdhGetEventInformation(record, 0, null, info, ref size));
            var result = new DecodedEvent {
                Level = Text(info, 56),
                Channel = Text(info, 60),
                Keywords = TextList(info, 64),
                Task = Text(info, 68),
                Opcode = Text(info, 72),
                Message = Text(info, 76)
            };
            int count = *(int*)(info + 104);
            var numbers = new int[count];
            for (int index = 0; index < count; index++) {
                byte* property = info + EventInformationHeaderSize + index * PropertyInformationSize;
                int flags = *(int*)property;
                ushort inputType = *(ushort*)(property + 8);
                int items = *(ushort*)(property + 16);
                int length = *(ushort*)(property + 18);
                if ((flags & PropertyParameterCount) != 0) items = numbers[items];
                if ((flags & PropertyParameterLength) != 0) length = numbers[length];
                if (inputType == 6) numbers[index] = *(ushort*)data;
                if (inputType == 8) numbers[index] = *(int*)data;

                byte[]? map = Map(record, info, *(int*)(property + 12));
                var values = new List<string>();
                var text = new char[70000];
                for (int item = 0; item < items; item++) {
                    uint textSize = (uint)text.Length * sizeof(char);
                    fixed (char* output = text)
                    fixed (byte* mapInfo = map) {
                        uint status = TdhFormatProperty(
                            info, mapInfo, (uint)IntPtr.Size, inputType, *(ushort*)(property + 10),
                            (ushort)length, (ushort)remaining, data, ref textSize, output, out ushort used);
                        Assert.Equal(0U, status);
                        values.Add(new string(output).Trim());
                        data += used;
                        remaining -= used;
                    }
                }
                result.Fields.Add(Text(info, *(int*)(property + 4), isOffset: true), string.Join("|", values));
            }
            result.UnreadBytes = remaining;
            return result;
        }
    }

    private static byte[]? Map(byte* record, byte* info, int nameOffset) {
        if (nameOffset == 0) return null;
        char* name = (char*)(info + nameOffset);
        uint size = 0;
        Assert.Equal(InsufficientBuffer, TdhGetEventMapInformation(record, name, null, ref size));
        byte[] map = new byte[size];
        fixed (byte* output = map) {
            Assert.Equal(0U, TdhGetEventMapInformation(record, name, output, ref size));
        }
        return map;
    }

    private static string Text(byte* info, int position, bool isOffset = false) {
        int offset = isOffset ? position : *(int*)(info + position);
        return offset == 0 ? string.Empty : new string((char*)(info + offset)).Trim();
    }

    // Several texts in a row, ended by an empty one.
    private static string TextList(byte* info, int position) {
        int offset = *(int*)(info + position);
        var items = new List<string>();
        for (char* text = (char*)(info + offset); offset != 0 && *text != 0;) {
            string item = new(text);
            items.Add(item.Trim());
            text += item.Length + 1;
        }
        return string.Join("|", items);
    }

    private static byte[] Join(WindowsManifestEventProvider.EventDataDescriptor[] descriptors) {
        using var output = new MemoryStream();
        foreach (WindowsManifestEventProvider.EventDataDescriptor item in descriptors) {
            output.Write(new ReadOnlySpan<byte>((void*)item.Pointer, (int)item.Size));
        }
        return output.ToArray();
    }

    [DllImport("tdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint TdhLoadManifestFromBinary(string path);

    [DllImport("tdh.dll", ExactSpelling = true)]
    private static extern uint TdhGetEventInformation(
        byte* record, uint contextCount, void* context, byte* buffer, ref uint size);

    [DllImport("tdh.dll", ExactSpelling = true)]
    private static extern uint TdhGetEventMapInformation(
        byte* record, char* name, byte* buffer, ref uint size);

    [DllImport("tdh.dll", ExactSpelling = true)]
    private static extern uint TdhFormatProperty(
        byte* info, byte* map, uint pointerSize, ushort inputType, ushort outputType, ushort length,
        ushort dataLength, byte* data, ref uint size, char* buffer, out ushort consumed);
}

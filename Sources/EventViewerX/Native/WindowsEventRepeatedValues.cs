using System;
using System.Security.Principal;

namespace EventViewerX.Native;

/// <summary>
/// Hands out one string for the names that nearly every event of a query repeats, such as its provider and computer, and
/// one object for a repeated SID. It keeps the last value of each slot, so it stays small. One thread uses an instance.
/// </summary>
internal sealed unsafe class WindowsEventRepeatedValues {
    private const int Slots = 64;
    private const int SidHeaderBytes = 8;
    private readonly string?[] _texts = new string?[Slots];
    private readonly (byte[] Bytes, SecurityIdentifier Sid)[] _sids = new (byte[], SecurityIdentifier)[Slots];

    internal string GetText(IntPtr pointer) {
        if (pointer == IntPtr.Zero) {
            return string.Empty;
        }
        char* text = (char*)pointer;
        uint hash = 2166136261;
        int length = 0;
        for (; text[length] != '\0'; length++) {
            hash = (hash ^ text[length]) * 16777619;
        }
        if (length == 0) {
            return string.Empty;
        }
        ref string? known = ref _texts[GetSlot(hash)];
        if (known == null || !Matches(known, text, length)) {
            known = new string(text, 0, length);
        }
        return known;
    }

    internal SecurityIdentifier? GetSid(IntPtr pointer) {
        if (pointer == IntPtr.Zero) {
            return null;
        }
        byte* sid = (byte*)pointer;
        int length = SidHeaderBytes + sid[1] * sizeof(uint);
        uint hash = 2166136261;
        for (int index = 0; index < length; index++) {
            hash = (hash ^ sid[index]) * 16777619;
        }
        ref (byte[] Bytes, SecurityIdentifier Sid) known = ref _sids[GetSlot(hash)];
        if (known.Bytes == null || !Matches(known.Bytes, sid, length)) {
            var bytes = new byte[length];
            for (int index = 0; index < length; index++) {
                bytes[index] = sid[index];
            }
            known = (bytes, new SecurityIdentifier(pointer));
        }
        return known.Sid;
    }

    private static int GetSlot(uint hash) => (int)((hash ^ (hash >> 15)) % Slots);

    private static bool Matches(string known, char* text, int length) {
        if (known.Length != length) {
            return false;
        }
        for (int index = 0; index < length; index++) {
            if (known[index] != text[index]) {
                return false;
            }
        }
        return true;
    }

    private static bool Matches(byte[] known, byte* sid, int length) {
        if (known.Length != length) {
            return false;
        }
        for (int index = 0; index < length; index++) {
            if (known[index] != sid[index]) {
                return false;
            }
        }
        return true;
    }
}

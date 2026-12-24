namespace EventViewerX.Evtx;

/// <summary>CRC-32 (reflected polynomial 0xEDB88320) used by EVTX file headers.</summary>
internal static class EvtxChecksum {
    private static readonly uint[] Table = CreateTable();

    internal static uint Compute(byte[] data, int offset, int count) {
        uint checksum = uint.MaxValue;
        for (int index = offset; index < offset + count; index++) {
            checksum = (checksum >> 8) ^ Table[(byte)(checksum ^ data[index])];
        }
        return ~checksum;
    }

    private static uint[] CreateTable() {
        var table = new uint[256];
        for (uint index = 0; index < table.Length; index++) {
            uint value = index;
            for (int bit = 0; bit < 8; bit++) {
                value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
            }
            table[index] = value;
        }
        return table;
    }
}

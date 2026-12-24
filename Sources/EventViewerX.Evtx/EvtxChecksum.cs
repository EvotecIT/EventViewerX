namespace EventViewerX.Evtx;

/// <summary>CRC-32 (reflected polynomial 0xEDB88320) used by EVTX file headers.</summary>
internal static class EvtxChecksum {
    // Eight tables let one step process eight bytes.
    private static readonly uint[][] Tables = CreateTables();

    internal static uint Compute(byte[] data, int offset, int count) {
        uint checksum = uint.MaxValue;
        uint[] t0 = Tables[0], t1 = Tables[1], t2 = Tables[2], t3 = Tables[3];
        uint[] t4 = Tables[4], t5 = Tables[5], t6 = Tables[6], t7 = Tables[7];
        int index = offset;
        int end = offset + count;
        for (; index <= end - 8; index += 8) {
            uint low = checksum ^ (uint)(data[index] | data[index + 1] << 8 | data[index + 2] << 16 | data[index + 3] << 24);
            checksum = t7[(byte)low] ^ t6[(byte)(low >> 8)] ^ t5[(byte)(low >> 16)] ^ t4[low >> 24] ^
                       t3[data[index + 4]] ^ t2[data[index + 5]] ^ t1[data[index + 6]] ^ t0[data[index + 7]];
        }
        for (; index < end; index++) {
            checksum = (checksum >> 8) ^ t0[(byte)(checksum ^ data[index])];
        }
        return ~checksum;
    }

    private static uint[][] CreateTables() {
        var tables = new uint[8][];
        for (int table = 0; table < tables.Length; table++) {
            tables[table] = new uint[256];
            for (uint index = 0; index < 256; index++) {
                uint value = table == 0 ? index : tables[table - 1][index];
                for (int bit = 0; bit < 8; bit++) {
                    value = (value & 1) != 0 ? (value >> 1) ^ 0xEDB88320u : value >> 1;
                }
                tables[table][index] = value;
            }
        }
        return tables;
    }
}

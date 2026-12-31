namespace EventViewerX.Evtx;

/// <summary>Walks the file header, chunks and record headers of an EVTX container without trusting any stored offset.</summary>
internal sealed class EvtxContainer {
    internal const int FileHeaderSize = 4096;
    internal const int ChunkSize = 65536;
    internal const int ChunkHeaderSize = 512;
    internal const int RecordHeaderSize = 24;
    internal const int RecordTrailerSize = 4;
    internal const long ChunkSignature = 0x006B6E6843666C45;
    private const long FileSignature = 0x00656C6946666C45;
    internal const int RecordSignature = 0x00002A2A;
    private const int MinimumRecordSize = RecordHeaderSize + RecordTrailerSize;

    private EvtxContainer(int declaredChunkCount, uint storedChecksum, uint calculatedChecksum) {
        DeclaredChunkCount = declaredChunkCount;
        StoredChecksum = storedChecksum;
        CalculatedChecksum = calculatedChecksum;
    }

    internal int DeclaredChunkCount { get; }
    internal uint StoredChecksum { get; }
    internal uint CalculatedChecksum { get; }

    internal static EvtxContainer Open(Stream stream) {
        var header = new byte[128];
        stream.Position = 0;
        if (stream.Length < FileHeaderSize || ReadAvailable(stream, header, 0, header.Length) != header.Length) {
            throw new InvalidDataException("The EVTX container is shorter than its file header.");
        }
        if (BitConverter.ToInt64(header, 0) != FileSignature) {
            throw new InvalidDataException("The file does not have an EVTX file-header signature.");
        }
        return new EvtxContainer(
            BitConverter.ToUInt16(header, 42),
            BitConverter.ToUInt32(header, 124),
            EvtxChecksum.Compute(header, 0, 120));
    }

    internal static long GetChunkOffset(long chunkIndex) => FileHeaderSize + chunkIndex * ChunkSize;

    /// <summary>
    /// Streams structurally valid records in container order. The buffer of a returned record is reused for the
    /// next chunk, so callers finish with a record before they advance.
    /// </summary>
    internal static IEnumerable<EvtxRecord> ReadRecords(
        Stream stream,
        Action<EvtxDamage>? damageHandler,
        CancellationToken cancellationToken,
        bool verifyChecksums = false) {

        long chunks = CountChunks(stream);
        var buffer = new byte[ChunkSize];
        for (long chunkIndex = 0; chunkIndex < chunks; chunkIndex++) {
            cancellationToken.ThrowIfCancellationRequested();
            int length = ReadChunk(stream, chunkIndex, buffer);
            if (length == 0) {
                continue;
            }
            foreach (EvtxRecord record in ReadRecords(
                         buffer, length, chunkIndex, damageHandler, cancellationToken, verifyChecksums)) {
                yield return record;
            }
        }
    }

    /// <summary>Reads one chunk region. Returns zero when it does not start with a chunk header.</summary>
    internal static int ReadChunk(Stream stream, long chunkIndex, byte[] buffer) {
        stream.Position = GetChunkOffset(chunkIndex);
        int length = ReadAvailable(stream, buffer, 0, ChunkSize);
        return length < ChunkHeaderSize || BitConverter.ToInt64(buffer, 0) != ChunkSignature ? 0 : length;
    }

    /// <summary>Streams the structurally valid records of one chunk in their stored order.</summary>
    internal static IEnumerable<EvtxRecord> ReadRecords(
        byte[] buffer,
        int length,
        long chunkIndex,
        Action<EvtxDamage>? damageHandler,
        CancellationToken cancellationToken,
        bool verifyChecksums) {

        long chunkOffset = GetChunkOffset(chunkIndex);
        // Records store their identifier. The numbers at 0x08 and 0x10 only count records.
        long firstRecordNumber = BitConverter.ToInt64(buffer, 0x18);
        long lastRecordNumber = BitConverter.ToInt64(buffer, 0x20);
        uint lastRecordOffset = BitConverter.ToUInt32(buffer, 0x2C);
        uint freeSpaceOffset = BitConverter.ToUInt32(buffer, 0x30);
        bool consistent = freeSpaceOffset >= ChunkHeaderSize && freeSpaceOffset <= ChunkSize &&
                          (lastRecordOffset == 0 ||
                           (lastRecordOffset >= ChunkHeaderSize &&
                            lastRecordOffset + (long)MinimumRecordSize <= freeSpaceOffset));
        if (!consistent) {
            // Without a usable end offset, reused chunk space can hold older records.
            // Accept only record numbers that the chunk header itself claims.
            damageHandler?.Invoke(new EvtxDamage(
                EvtxDamageKind.ChunkLayout,
                firstRecordNumber,
                chunkOffset,
                "The chunk has inconsistent record and free-space offsets."));
        } else if (verifyChecksums && damageHandler != null && freeSpaceOffset <= length &&
                   BitConverter.ToUInt32(buffer, 0x34) !=
                   EvtxChecksum.Compute(buffer, ChunkHeaderSize, (int)freeSpaceOffset - ChunkHeaderSize)) {
            damageHandler(new EvtxDamage(
                EvtxDamageKind.ChunkChecksum,
                firstRecordNumber,
                chunkOffset,
                "The chunk's event-data checksum is invalid."));
        }
        int end = consistent ? Math.Min((int)freeSpaceOffset, length) : length;
        bool truncated = consistent && freeSpaceOffset > length;
        if (truncated) {
            damageHandler?.Invoke(new EvtxDamage(
                EvtxDamageKind.Truncation, firstRecordNumber, chunkOffset, "The file ends inside the chunk's records."));
        }
        int offset = ChunkHeaderSize;
        long expectedRecordNumber = firstRecordNumber;
        while (offset <= end - MinimumRecordSize) {
            cancellationToken.ThrowIfCancellationRequested();
            if (!TryReadHeader(buffer, offset, end, out int size, out long recordNumber)) {
                int next = FindNextRecord(buffer, offset + 8, end);
                bool padding = next < 0 && offset > lastRecordOffset && lastRecordOffset != 0 &&
                               IsZero(buffer, offset, end);
                if (consistent && !padding && !(truncated && next < 0)) {
                    damageHandler?.Invoke(new EvtxDamage(
                        EvtxDamageKind.Record,
                        expectedRecordNumber,
                        chunkOffset + offset,
                        BitConverter.ToInt32(buffer, offset) != RecordSignature
                            ? "The chunk has an invalid record signature before its declared free-space offset."
                            : "The record has an invalid size, trailer or number."));
                }
                if (next < 0) {
                    break;
                }
                offset = next;
                continue;
            }
            if (consistent || (recordNumber >= firstRecordNumber && recordNumber <= lastRecordNumber)) {
                // Names and templates behind the used space belong to older records.
                yield return new EvtxRecord(buffer, end, chunkIndex, offset, size, recordNumber);
            }
            expectedRecordNumber = recordNumber + 1;
            offset += size;
        }
    }

    internal static int ReadAvailable(Stream stream, byte[] buffer, int offset, int count) {
        int total = 0;
        while (total < count) {
            int read = stream.Read(buffer, offset + total, count - total);
            if (read == 0) {
                break;
            }
            total += read;
        }
        return total;
    }

    /// <summary>Counts the chunk regions present in the file, including a final partial region.</summary>
    internal static long CountChunks(Stream stream) =>
        (Math.Max(0, stream.Length - FileHeaderSize) + ChunkSize - 1) / ChunkSize;

    /// <summary>
    /// Returns the chunks from the oldest to the newest, or null when the file stores them in that order. A full log
    /// writes its new chunks over the oldest ones, so they can come first in the file. Only the first and the last
    /// chunk are compared unless that happened.
    /// </summary>
    internal static long[]? GetWrappedOrder(Stream stream, long chunks, CancellationToken cancellationToken) {
        var header = new byte[ChunkHeaderSize + RecordHeaderSize];
        long first = 0;
        for (long index = 0; index < chunks && first == 0; index++) {
            cancellationToken.ThrowIfCancellationRequested();
            first = ReadFirstRecordNumber(stream, index, header);
        }
        long last = 0;
        for (long index = chunks - 1; index > 0 && first > 0 && last == 0; index--) {
            cancellationToken.ThrowIfCancellationRequested();
            last = ReadFirstRecordNumber(stream, index, header);
        }
        if (last == 0 || first <= last) {
            return null;
        }
        var order = new long[chunks];
        var numbers = new long[chunks];
        for (long index = 0; index < chunks; index++) {
            cancellationToken.ThrowIfCancellationRequested();
            order[index] = index;
            // A chunk without a usable number stays behind the chunk before it.
            long number = ReadFirstRecordNumber(stream, index, header);
            numbers[index] = number > 0 || index == 0 ? number : numbers[index - 1];
        }
        return order.OrderBy(index => numbers[index]).ToArray();
    }

    /// <summary>Returns zero for a region without a chunk or a chunk without a usable number.</summary>
    private static long ReadFirstRecordNumber(Stream stream, long chunkIndex, byte[] header) {
        long declared;
        long number;
        uint size;
        try {
            stream.Position = GetChunkOffset(chunkIndex);
            if (ReadAvailable(stream, header, 0, header.Length) < header.Length ||
                BitConverter.ToInt64(header, 0) != ChunkSignature) {
                return 0;
            }
            declared = Math.Max(0, BitConverter.ToInt64(header, 0x18));
            // The record itself counts. The number in the chunk header can be damaged on its own.
            size = BitConverter.ToUInt32(header, ChunkHeaderSize + 4);
            number = BitConverter.ToInt64(header, ChunkHeaderSize + 8);
            if (number == declared || number <= 0 ||
                BitConverter.ToInt32(header, ChunkHeaderSize) != RecordSignature ||
                size < MinimumRecordSize || size > ChunkSize - ChunkHeaderSize || (size & 7) != 0) {
                return declared;
            }
        } catch (IOException) {
            // Reported when the chunk itself is read, after the events before it.
            return 0;
        }
        try {
            // Both numbers are plausible but differ. Only a whole record, which ends with its size, is read later.
            stream.Position = GetChunkOffset(chunkIndex) + ChunkHeaderSize + size - RecordTrailerSize;
            return ReadAvailable(stream, header, 0, RecordTrailerSize) == RecordTrailerSize &&
                   BitConverter.ToUInt32(header, 0) == size ? number : declared;
        } catch (IOException) {
            return declared;
        }
    }

    private static bool IsZero(byte[] buffer, int start, int end) {
        for (int index = start; index < end; index++) {
            if (buffer[index] != 0) {
                return false;
            }
        }
        return true;
    }

    private static int FindNextRecord(byte[] buffer, int start, int end) {
        for (int candidate = (start + 7) & ~7; candidate <= end - MinimumRecordSize; candidate += 8) {
            if (TryReadHeader(buffer, candidate, end, out _, out _)) {
                return candidate;
            }
        }
        return -1;
    }

    private static bool TryReadHeader(byte[] buffer, int offset, int end, out int size, out long recordNumber) {
        size = 0;
        recordNumber = 0;
        if (BitConverter.ToInt32(buffer, offset) != RecordSignature) {
            return false;
        }
        uint declaredSize = BitConverter.ToUInt32(buffer, offset + 4);
        if (declaredSize < MinimumRecordSize || declaredSize > end - offset || (declaredSize & 7) != 0 ||
            BitConverter.ToUInt32(buffer, offset + (int)declaredSize - RecordTrailerSize) != declaredSize) {
            return false;
        }
        size = (int)declaredSize;
        recordNumber = BitConverter.ToInt64(buffer, offset + 8);
        return recordNumber > 0;
    }
}

/// <summary>One structurally valid record inside its chunk buffer.</summary>
internal readonly struct EvtxRecord {
    internal EvtxRecord(byte[] chunk, int chunkLength, long chunkIndex, int offset, int size, long recordNumber) {
        Chunk = chunk;
        ChunkLength = chunkLength;
        ChunkIndex = chunkIndex;
        Offset = offset;
        Size = size;
        RecordNumber = recordNumber;
    }

    internal byte[] Chunk { get; }
    internal int ChunkLength { get; }
    internal long ChunkIndex { get; }
    internal int Offset { get; }
    internal int Size { get; }
    internal long RecordNumber { get; }
    internal long FileOffset => EvtxContainer.GetChunkOffset(ChunkIndex) + Offset;
    internal int PayloadStart => Offset + EvtxContainer.RecordHeaderSize;
    internal int PayloadEnd => Offset + Size - EvtxContainer.RecordTrailerSize;

    /// <summary>Gets the written time, or null when the stored FILETIME is outside the supported range.</summary>
    internal DateTime? WrittenUtc {
        get {
            long fileTime = BitConverter.ToInt64(Chunk, Offset + 16);
            return EvtxValueFormatter.IsSupportedFileTime(fileTime) ? EvtxValueFormatter.ToDateTime(fileTime) : null;
        }
    }
}

internal enum EvtxDamageKind {
    /// <summary>A record was skipped.</summary>
    Record,
    /// <summary>Chunk offsets are unusable; its records were located by their own headers.</summary>
    ChunkLayout,
    /// <summary>The file ends before the used space of the chunk does.</summary>
    Truncation,
    /// <summary>Chunk data changed after its checksum was written; its records are still read.</summary>
    ChunkChecksum,
    /// <summary>Text of a record has characters that XML cannot represent. They were replaced.</summary>
    ReplacedText
}

/// <summary>Damage found while reading a container.</summary>
internal readonly struct EvtxDamage {
    internal EvtxDamage(EvtxDamageKind kind, long recordNumber, long fileOffset, string message) {
        Kind = kind;
        RecordNumber = recordNumber;
        FileOffset = fileOffset;
        Message = message;
    }

    internal EvtxDamageKind Kind { get; }
    internal long RecordNumber { get; }
    internal long FileOffset { get; }
    internal string Message { get; }
}

using System.Globalization;
using System.Text;

namespace EventViewerX.Evtx;

/// <summary>Writes typed values in the canonical text form that Windows uses for event XML.</summary>
internal static class EvtxValueFormatter {
    private const string HexDigits = "0123456789ABCDEF";
    // DateTime.MaxValue expressed as a FILETIME.
    private const long MaximumFileTime = 2_650_467_743_999_999_999;
    // Ticks of 1601-01-01.
    private const long FileTimeEpochTicks = 504_911_232_000_000_000;
    // DateTime.FromFileTimeUtc asks Windows about every value, because a time can include leap seconds. While Windows
    // counts none up to now, every time until now only needs an addition.
    private static readonly long LastPlainFileTime = GetLastPlainFileTime();
#if NETFRAMEWORK
    private static readonly Encoding Ansi = Encoding.GetEncoding(1252);
#else
    private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;
#endif

    internal static bool IsSupportedFileTime(long fileTime) => fileTime >= 0 && fileTime <= MaximumFileTime;

    /// <summary>Converts a supported FILETIME to the UTC time that Windows shows for it.</summary>
    internal static DateTime ToDateTime(long fileTime) => fileTime <= LastPlainFileTime
        ? new DateTime(FileTimeEpochTicks + fileTime, DateTimeKind.Utc)
        : DateTime.FromFileTimeUtc(fileTime);

    /// <summary>Appends one scalar value as element text or as part of an attribute value.</summary>
    internal static void Append(
        EvtxTextBuffer output,
        byte[] data,
        int offset,
        int length,
        byte type,
        bool isAttribute) {

        switch (type) {
            case EvtxValueType.Null:
                break;
            case EvtxValueType.String:
                AppendUnicode(output, data, offset, length, isAttribute);
                break;
            case EvtxValueType.AnsiString:
                while (length > 0 && data[offset + length - 1] == 0) {
                    length--;
                }
                foreach (char character in Ansi.GetString(data, offset, length)) {
                    output.AppendEscaped(character, isAttribute);
                }
                break;
            case EvtxValueType.Int8:
                RequireLength(length, 1);
                output.Append(unchecked((sbyte)data[offset]));
                break;
            case EvtxValueType.UInt8:
                RequireLength(length, 1);
                output.Append((long)data[offset]);
                break;
            case EvtxValueType.Int16:
                RequireLength(length, 2);
                output.Append(BitConverter.ToInt16(data, offset));
                break;
            case EvtxValueType.UInt16:
                RequireLength(length, 2);
                output.Append(BitConverter.ToUInt16(data, offset));
                break;
            case EvtxValueType.Int32:
                RequireLength(length, 4);
                output.Append(BitConverter.ToInt32(data, offset));
                break;
            case EvtxValueType.UInt32:
                RequireLength(length, 4);
                output.Append(BitConverter.ToUInt32(data, offset));
                break;
            case EvtxValueType.Int64:
                RequireLength(length, 8);
                output.Append(BitConverter.ToInt64(data, offset));
                break;
            case EvtxValueType.UInt64:
                RequireLength(length, 8);
                output.AppendUnsigned(BitConverter.ToUInt64(data, offset));
                break;
            case EvtxValueType.Real32:
                RequireLength(length, 4);
                AppendReal(output, BitConverter.ToSingle(data, offset), BitConverter.ToSingle(data, offset).ToString("G7", CultureInfo.InvariantCulture));
                break;
            case EvtxValueType.Real64:
                RequireLength(length, 8);
                AppendReal(output, BitConverter.ToDouble(data, offset), BitConverter.ToDouble(data, offset).ToString("G15", CultureInfo.InvariantCulture));
                break;
            case EvtxValueType.Bool:
                // The protocol documents one byte; Windows stores a four-byte BOOL in files.
                if (length is 1) {
                    output.Append(data[offset] != 0 ? "true" : "false");
                } else {
                    RequireLength(length, 4);
                    output.Append(BitConverter.ToInt32(data, offset) != 0 ? "true" : "false");
                }
                break;
            case EvtxValueType.Binary:
                for (int index = offset; index < offset + length; index++) {
                    output.Append(HexDigits[data[index] >> 4]).Append(HexDigits[data[index] & 0x0F]);
                }
                break;
            case EvtxValueType.Guid:
                RequireLength(length, 16);
                AppendGuid(output, data, offset);
                break;
            case EvtxValueType.SizeT:
                if (length == 4) {
                    AppendHex(output, BitConverter.ToUInt32(data, offset));
                } else {
                    RequireLength(length, 8);
                    AppendHex(output, BitConverter.ToUInt64(data, offset));
                }
                break;
            case EvtxValueType.HexInt32:
                RequireLength(length, 4);
                AppendHex(output, BitConverter.ToUInt32(data, offset));
                break;
            case EvtxValueType.HexInt64:
                RequireLength(length, 8);
                AppendHex(output, BitConverter.ToUInt64(data, offset));
                break;
            case EvtxValueType.FileTime:
                RequireLength(length, 8);
                AppendFileTime(output, BitConverter.ToInt64(data, offset));
                break;
            case EvtxValueType.SystemTime:
                RequireLength(length, 16);
                AppendSystemTime(output, data, offset);
                break;
            case EvtxValueType.Sid:
                GetSidLength(data, offset, length);
                AppendSid(output, data, offset);
                break;
            default:
                throw new EvtxDamagedDataException($"The record uses unsupported value type 0x{type:X2}.");
        }
    }

    /// <summary>
    /// Gets the byte length of the array item at an offset, including any terminator, and the length of its value.
    /// </summary>
    internal static int GetArrayItemLength(byte[] data, int offset, int available, byte type, out int valueLength) {
        switch (type) {
            case EvtxValueType.String:
                for (int index = 0; index + 1 < available; index += 2) {
                    if (data[offset + index] == 0 && data[offset + index + 1] == 0) {
                        valueLength = index;
                        return index + 2;
                    }
                }
                valueLength = available;
                return available;
            case EvtxValueType.AnsiString:
                int terminator = Array.IndexOf(data, (byte)0, offset, available);
                valueLength = terminator < 0 ? available : terminator - offset;
                return terminator < 0 ? available : valueLength + 1;
            case EvtxValueType.Sid:
                valueLength = GetSidLength(data, offset, available);
                return valueLength;
            default:
                valueLength = type switch {
                    EvtxValueType.Int8 or EvtxValueType.UInt8 => 1,
                    EvtxValueType.Int16 or EvtxValueType.UInt16 => 2,
                    EvtxValueType.Int32 or EvtxValueType.UInt32 or EvtxValueType.Real32 or
                        EvtxValueType.Bool or EvtxValueType.HexInt32 => 4,
                    EvtxValueType.Int64 or EvtxValueType.UInt64 or EvtxValueType.Real64 or
                        EvtxValueType.SizeT or EvtxValueType.FileTime or EvtxValueType.HexInt64 => 8,
                    EvtxValueType.Guid or EvtxValueType.SystemTime => 16,
                    _ => throw new EvtxDamagedDataException($"The record uses unsupported array type 0x{type:X2}.")
                };
                if (valueLength > available) {
                    throw new EvtxDamagedDataException("An array value ends inside an item.");
                }
                return valueLength;
        }
    }

    /// <summary>Appends UTF-16 text as XML character data, ignoring trailing terminators.</summary>
    internal static void AppendUnicode(EvtxTextBuffer output, byte[] data, int offset, int length, bool isAttribute) {
        if ((length & 1) != 0) {
            throw new EvtxDamagedDataException("A Unicode value has an odd byte length.");
        }
        while (length > 0 && data[offset + length - 1] == 0 && data[offset + length - 2] == 0) {
            length -= 2;
        }
        output.AppendEscaped(data, offset, offset + length, isAttribute);
    }

    private static void AppendHex(EvtxTextBuffer output, ulong value) =>
        output.Append("0x").AppendLowerHex(value);

    private static void AppendFileTime(EvtxTextBuffer output, long fileTime) {
        if (!IsSupportedFileTime(fileTime)) {
            // Keep the evidence instead of inventing a date outside the calendar range.
            AppendHex(output, unchecked((ulong)fileTime));
            return;
        }
        DateTime time = ToDateTime(fileTime);
        output.AppendDigits((ulong)time.Year, 4).Append('-').AppendDigits((ulong)time.Month, 2).Append('-')
            .AppendDigits((ulong)time.Day, 2).Append('T').AppendDigits((ulong)time.Hour, 2).Append(':')
            .AppendDigits((ulong)time.Minute, 2).Append(':').AppendDigits((ulong)time.Second, 2).Append('.')
            .AppendDigits((ulong)(time.Ticks % TimeSpan.TicksPerSecond), 7).Append('Z');
    }

    private static long GetLastPlainFileTime() {
        long now = DateTime.UtcNow.Ticks - FileTimeEpochTicks;
        return DateTime.FromFileTimeUtc(now).Ticks == FileTimeEpochTicks + now ? now : -1;
    }

    private static void AppendSystemTime(EvtxTextBuffer output, byte[] data, int offset) {
        int year = BitConverter.ToUInt16(data, offset);
        int month = BitConverter.ToUInt16(data, offset + 2);
        int day = BitConverter.ToUInt16(data, offset + 6);
        int hour = BitConverter.ToUInt16(data, offset + 8);
        int minute = BitConverter.ToUInt16(data, offset + 10);
        int second = BitConverter.ToUInt16(data, offset + 12);
        int millisecond = BitConverter.ToUInt16(data, offset + 14);
        if ((year | month | day | hour | minute | second | millisecond) == 0) {
            // Windows shows an unset SYSTEMTIME as the start of the FILETIME range.
            AppendFileTime(output, 0);
            return;
        }
        output.Append(string.Format(
            CultureInfo.InvariantCulture,
            "{0:D4}-{1:D2}-{2:D2}T{3:D2}:{4:D2}:{5:D2}.{6:D3}0000Z",
            year, month, day, hour, minute, second, millisecond));
    }

    // Windows formats floating-point values with the C runtime: three exponent digits and named specials.
    private static void AppendReal(EvtxTextBuffer output, double value, string text) {
        if (double.IsNaN(value)) {
            output.Append(BitConverter.DoubleToInt64Bits(value) < 0 ? "-1.#IND" : "1.#QNAN");
            return;
        }
        if (double.IsInfinity(value)) {
            output.Append(value < 0 ? "-1.#INF" : "1.#INF");
            return;
        }
        int exponent = text.IndexOf('E');
        if (exponent < 0) {
            // .NET Framework drops the sign of negative zero.
            output.Append(value == 0 && BitConverter.DoubleToInt64Bits(value) < 0 ? "-0" : text);
            return;
        }
        output.Append(text.Substring(0, exponent)).Append('e').Append(text[exponent + 1])
            .Append(text.Substring(exponent + 2).PadLeft(3, '0'));
    }

    private static int GetSidLength(byte[] data, int offset, int available) {
        int length = available < 8 ? int.MaxValue : 8 + data[offset + 1] * 4;
        return length <= available
            ? length
            : throw new EvtxDamagedDataException("A security identifier is truncated.");
    }

    private static void AppendSid(EvtxTextBuffer output, byte[] data, int offset) {
        ulong authority = 0;
        for (int index = 2; index < 8; index++) {
            authority = authority << 8 | data[offset + index];
        }
        output.Append("S-").AppendUnsigned(data[offset]).Append('-');
        if (authority > uint.MaxValue) {
            AppendHex(output, authority);
        } else {
            output.AppendUnsigned(authority);
        }
        for (int index = 0; index < data[offset + 1]; index++) {
            output.Append('-').AppendUnsigned(BitConverter.ToUInt32(data, offset + 8 + index * 4));
        }
    }

    // The first three GUID parts are stored as little-endian numbers.
    private static void AppendGuid(EvtxTextBuffer output, byte[] data, int offset) {
        output.Append('{');
        for (int index = 0; index < 16; index++) {
            if (index is 4 or 6 or 8 or 10) {
                output.Append('-');
            }
            int position = index < 4 ? 3 - index : index < 8 ? index ^ 1 : index;
            output.AppendLowerHex(data[offset + position]);
        }
        output.Append('}');
    }

    private static void RequireLength(int actual, int expected) {
        if (actual < expected) {
            throw new EvtxDamagedDataException("A substitution value is too short for its type.");
        }
    }
}

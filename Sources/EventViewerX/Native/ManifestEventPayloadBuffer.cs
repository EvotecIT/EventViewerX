using System.Collections;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace EventViewerX.Native;

internal sealed class ManifestEventPayloadBuffer : IDisposable {
    // An ETW event, including its 80-byte header, cannot exceed 64 KB.
    // Windows accepts this payload and rejects one that is 8 bytes larger.
    internal const int MaximumPayloadBytes = 65448;
    private const uint Utf8CodePage = 65001;
    private const uint NoBestFitCharacters = 0x400;
    private static readonly Encoding StrictUtf8 =
        new UTF8Encoding(false, throwOnInvalidBytes: true);
    private readonly List<IntPtr> _allocations = new();

    internal ManifestEventPayloadBuffer(
        ManifestEventDefinition definition,
        IReadOnlyList<object?> payload) {

        if (definition.PayloadFields.Count != payload.Count) {
            throw new ArgumentException(
                $"Event {definition.Id} version {definition.Version} expects " +
                $"{definition.PayloadFields.Count} payload value(s), but " +
                $"{payload.Count} were supplied.",
                nameof(payload));
        }
        if (payload.Count > 128) {
            throw new ArgumentOutOfRangeException(
                nameof(payload),
                "Windows ETW events support at most 128 payload values.");
        }

        Descriptors = new WindowsManifestEventProvider.EventDataDescriptor[
            payload.Count];
        try {
            for (int i = 0; i < payload.Count; i++) {
                byte[] bytes = Encode(
                    definition.PayloadFields,
                    payload,
                    i,
                    MaximumPayloadBytes - TotalBytes);
                Add(bytes, i);
            }
        } catch {
            Dispose();
            throw;
        }
    }

    internal WindowsManifestEventProvider.EventDataDescriptor[] Descriptors {
        get;
    }

    private int TotalBytes { get; set; }

    public void Dispose() {
        foreach (IntPtr allocation in _allocations) {
            Marshal.FreeHGlobal(allocation);
        }
        _allocations.Clear();
    }

    private void Add(byte[] bytes, int index) {
        if (bytes.Length == 0) {
            Descriptors[index] =
                new WindowsManifestEventProvider.EventDataDescriptor {
                    Pointer = 0,
                    Size = 0
                };
            return;
        }
        if (TotalBytes > MaximumPayloadBytes - bytes.Length) {
            throw new ArgumentOutOfRangeException(
                "payload",
                $"The encoded event payload exceeds {MaximumPayloadBytes} bytes.");
        }

        IntPtr pointer = Marshal.AllocHGlobal(bytes.Length);
        _allocations.Add(pointer);
        Marshal.Copy(bytes, 0, pointer, bytes.Length);
        Descriptors[index] =
            new WindowsManifestEventProvider.EventDataDescriptor {
                Pointer = unchecked((ulong)pointer.ToInt64()),
                Size = checked((uint)bytes.Length)
            };
        TotalBytes += bytes.Length;
    }

    private static byte[] Encode(
        IReadOnlyList<ManifestEventPayloadField> fields,
        IReadOnlyList<object?> payload,
        int index,
        int remainingBytes) {

        ManifestEventPayloadField field = fields[index];
        object? value = payload[index];
        int? count = ResolveDimension(
            field.Count,
            "count",
            field,
            fields,
            payload);
        int? length = ResolveDimension(
            field.Length,
            "length",
            field,
            fields,
            payload);
        string inputType = NormalizeInputType(field.InputType);

        if (inputType == "binary" &&
            !length.HasValue) {
            throw new InvalidOperationException(
                $"Manifest binary payload field '{field.Name}' does not declare a length.");
        }

        if (count.HasValue) {
            return EncodeArray(
                field,
                value,
                inputType,
                count.Value,
                length,
                remainingBytes);
        }

        return EncodeScalar(
            field,
            value,
            inputType,
            length,
            remainingBytes);
    }

    private static byte[] EncodeScalar(
        ManifestEventPayloadField field,
        object? value,
        string inputType,
        int? length,
        int remainingBytes) {

        switch (inputType) {
            case "unicodestring":
                return EncodeUnicodeString(
                    field,
                    value,
                    length,
                    remainingBytes);
            case "ansistring":
                return EncodeAnsiString(
                    field,
                    value,
                    length,
                    remainingBytes);
            case "int8":
                return new[] {
                    unchecked((byte)Convert.ToSByte(
                        RequireValue(field, value),
                        CultureInfo.InvariantCulture))
                };
            case "uint8":
                return new[] {
                    Convert.ToByte(
                        RequireValue(field, value),
                        CultureInfo.InvariantCulture)
                };
            case "int16":
                return BitConverter.GetBytes(Convert.ToInt16(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "uint16":
                return BitConverter.GetBytes(Convert.ToUInt16(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "int32":
                return BitConverter.GetBytes(Convert.ToInt32(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "hexint32":
                return BitConverter.GetBytes(ConvertHexInt32(
                    field,
                    value));
            case "uint32":
                return BitConverter.GetBytes(Convert.ToUInt32(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "int64":
                return BitConverter.GetBytes(Convert.ToInt64(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "hexint64":
                return BitConverter.GetBytes(ConvertHexInt64(
                    field,
                    value));
            case "uint64":
                return BitConverter.GetBytes(Convert.ToUInt64(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "float":
                return BitConverter.GetBytes(ConvertSingle(field, value));
            case "double":
                return BitConverter.GetBytes(Convert.ToDouble(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture));
            case "boolean":
                return BitConverter.GetBytes(Convert.ToBoolean(
                    RequireValue(field, value),
                    CultureInfo.InvariantCulture) ? 1 : 0);
            case "binary":
                byte[] bytes = EncodeBinary(field, value);
                ValidateEncodedLength(
                    field,
                    bytes.Length,
                    length);
                ValidateFitsPayload(
                    field,
                    bytes.Length,
                    remainingBytes);
                return bytes;
            case "guid":
                return ConvertGuid(field, value).ToByteArray();
            case "pointer":
                return IntPtr.Size == 8
                    ? BitConverter.GetBytes(ConvertPointer64(field, value))
                    : BitConverter.GetBytes(ConvertPointer32(field, value));
            case "filetime":
                return BitConverter.GetBytes(
                    ConvertDateTime(field, value).ToFileTimeUtc());
            case "systemtime":
                return EncodeSystemTime(ConvertDateTime(field, value));
            case "sid":
                return EncodeSid(field, value);
            default:
                throw new NotSupportedException(
                    $"Manifest payload field '{field.Name}' uses unsupported " +
                    $"input type '{field.InputType}'.");
        }
    }

    private static byte[] EncodeArray(
        ManifestEventPayloadField field,
        object? value,
        string inputType,
        int count,
        int? elementLength,
        int remainingBytes) {

        if (count < 0) {
            throw new ArgumentOutOfRangeException(
                field.Name,
                $"Manifest payload field '{field.Name}' has a negative count.");
        }
        if (count > MaximumPayloadBytes) {
            throw new ArgumentOutOfRangeException(
                field.Name,
                $"Manifest payload field '{field.Name}' count {count} exceeds the bounded event payload capacity.");
        }
        if (count == 0 &&
            value == null) {
            return Array.Empty<byte>();
        }
        int minimumElementBytes =
            GetMinimumEncodedSize(
                inputType,
                elementLength);
        if (minimumElementBytes > 0 &&
            count > remainingBytes /
                minimumElementBytes) {
            throw new ArgumentOutOfRangeException(
                field.Name,
                $"Manifest payload field '{field.Name}' cannot encode {count} values within the remaining {remainingBytes}-byte event payload budget.");
        }
        if (inputType == "binary" &&
            value is byte[] binaryValue) {
            if (count == 1) {
                return EncodeScalar(
                    field,
                    binaryValue,
                    inputType,
                    elementLength,
                    remainingBytes);
            }
            if (count == 0 &&
                binaryValue.Length == 0) {
                return Array.Empty<byte>();
            }
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' requires {count} binary values.",
                field.Name);
        }
        if (value is string ||
            value is not IEnumerable enumerable) {
            if (count == 1) {
                return EncodeScalar(
                    field,
                    value,
                    inputType,
                    elementLength,
                    remainingBytes);
            }
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' requires {count} values.",
                field.Name);
        }

        var values = new List<object?>();
        foreach (object? item in enumerable) {
            if (values.Count >= count) {
                throw new ArgumentException(
                    $"Manifest payload field '{field.Name}' requires {count} values, but more values were supplied.",
                    field.Name);
            }
            values.Add(item);
        }
        if (values.Count != count) {
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' requires {count} values, but {values.Count} were supplied.",
                field.Name);
        }

        using var stream = new MemoryStream();
        foreach (object? item in values) {
            byte[] encoded = EncodeScalar(
                field,
                item,
                inputType,
                elementLength,
                remainingBytes -
                checked((int)stream.Length));
            ValidateFitsPayload(
                field,
                encoded.Length,
                remainingBytes -
                checked((int)stream.Length));
            stream.Write(
                encoded,
                0,
                encoded.Length);
        }
        return stream.ToArray();
    }

    private static int? ResolveDimension(
        string expression,
        string attributeName,
        ManifestEventPayloadField field,
        IReadOnlyList<ManifestEventPayloadField> fields,
        IReadOnlyList<object?> payload) {

        if (string.IsNullOrWhiteSpace(expression)) {
            return null;
        }
        string normalized = expression.Trim();
        int value;
        if (!int.TryParse(
                normalized,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out value)) {

            int referencedIndex = -1;
            for (int i = 0; i < fields.Count; i++) {
                if (string.Equals(
                        fields[i].Name,
                        normalized,
                        StringComparison.Ordinal)) {
                    referencedIndex = i;
                    break;
                }
            }
            if (referencedIndex < 0) {
                throw new InvalidOperationException(
                    $"Manifest payload field '{field.Name}' {attributeName} references unknown field '{normalized}'.");
            }
            try {
                value = Convert.ToInt32(
                    RequireValue(
                        fields[referencedIndex],
                        payload[referencedIndex]),
                    CultureInfo.InvariantCulture);
            } catch (Exception exception)
                when (exception is FormatException ||
                      exception is InvalidCastException ||
                      exception is OverflowException) {
                throw new ArgumentException(
                    $"Manifest payload field '{field.Name}' {attributeName} reference '{normalized}' must contain a non-negative 32-bit integer.",
                    field.Name,
                    exception);
            }
        }

        if (value < 0) {
            throw new ArgumentOutOfRangeException(
                field.Name,
                $"Manifest payload field '{field.Name}' {attributeName} cannot be negative.");
        }
        return value;
    }

    private static string NormalizeInputType(string inputType) {
        string normalized = NormalizeTypeName(inputType);
        return normalized.Length == 0
            ? "unicodestring"
            : normalized;
    }

    private static string NormalizeTypeName(string typeName) {
        string normalized = typeName?.Trim() ?? string.Empty;
        int separator = normalized.IndexOf(':');
        if (separator >= 0) {
            normalized = normalized.Substring(separator + 1);
        }
        return normalized.ToLowerInvariant();
    }

    private static object RequireValue(
        ManifestEventPayloadField field,
        object? value) {

        return value ?? throw new ArgumentNullException(
            field.Name,
            $"Manifest payload field '{field.Name}' cannot be null for " +
            $"input type '{field.InputType}'.");
    }

    private static byte[] EncodeUnicodeString(
        ManifestEventPayloadField field,
        object? value,
        int? length,
        int remainingBytes) {

        string text = Convert.ToString(
            value,
            CultureInfo.InvariantCulture) ?? string.Empty;
        if (!length.HasValue) {
            RejectNullCharacter(field, text);
            ValidateFitsPayload(
                field,
                ((long)text.Length + 1) * sizeof(char),
                remainingBytes);
            return Encoding.Unicode.GetBytes(text + '\0');
        }

        ValidateFitsPayload(
            field,
            (long)length.Value * sizeof(char),
            remainingBytes);
        ValidateFixedLength(
            field,
            text.Length,
            length.Value,
            "character(s)");
        return Encoding.Unicode.GetBytes(
            text.PadRight(length.Value, '\0'));
    }

    private static byte[] EncodeAnsiString(
        ManifestEventPayloadField field,
        object? value,
        int? length,
        int remainingBytes) {

        string text = Convert.ToString(
            value,
            CultureInfo.InvariantCulture) ?? string.Empty;
        if (!length.HasValue) {
            RejectNullCharacter(field, text);
            // A character needs at least one byte, so this limits the work.
            ValidateFitsPayload(
                field,
                (long)text.Length + 1,
                remainingBytes);
            byte[] encoded = EncodeNarrowText(field, text);
            ValidateFitsPayload(
                field,
                (long)encoded.Length + 1,
                remainingBytes);
            Array.Resize(ref encoded, encoded.Length + 1);
            return encoded;
        }

        ValidateFitsPayload(
            field,
            length.Value,
            remainingBytes);
        // A character needs at least one byte, so longer text cannot fit.
        ValidateFixedLength(
            field,
            text.Length,
            length.Value,
            "byte(s)");
        byte[] fixedText = EncodeNarrowText(field, text);
        ValidateFixedLength(
            field,
            fixedText.Length,
            length.Value,
            "byte(s)");
        Array.Resize(ref fixedText, length.Value);
        return fixedText;
    }

    /// <summary>
    /// Encodes 8-bit text the way the output type is decoded: UTF-8 for
    /// win:Utf8, win:Json, and win:Xml, otherwise the Windows ANSI code page.
    /// </summary>
    private static byte[] EncodeNarrowText(
        ManifestEventPayloadField field,
        string text) {

        if (text.Length == 0) {
            return Array.Empty<byte>();
        }
        bool utf8 = NormalizeTypeName(field.OutputType) is
            "utf8" or "json" or "xml" ||
            GetACP() == Utf8CodePage;
        if (utf8) {
            try {
                return StrictUtf8.GetBytes(text);
            } catch (EncoderFallbackException exception) {
                throw new ArgumentException(
                    $"Manifest payload field '{field.Name}' contains an incomplete Unicode character.",
                    field.Name,
                    exception);
            }
        }

        // One UTF-16 character never needs more than two ANSI bytes.
        byte[] bytes = new byte[checked(text.Length * 2)];
        int written = WideCharToMultiByte(
            0,
            NoBestFitCharacters,
            text,
            text.Length,
            bytes,
            bytes.Length,
            IntPtr.Zero,
            out int lostCharacters);
        if (written == 0) {
            throw new System.ComponentModel.Win32Exception(
                Marshal.GetLastWin32Error(),
                "Failed to encode the ANSI event payload.");
        }
        if (lostCharacters != 0) {
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' contains characters that the Windows ANSI code page cannot store. Use a UnicodeString field, or the output type win:Utf8.",
                field.Name);
        }
        Array.Resize(ref bytes, written);
        return bytes;
    }

    private static void RejectNullCharacter(
        ManifestEventPayloadField field,
        string text) {

        if (text.IndexOf('\0') >= 0) {
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' contains a null character. Windows ends the text there and would read the fields after it incorrectly.",
                field.Name);
        }
    }

    internal static int GetMinimumEncodedSize(
        string inputType,
        int? elementLength) {

        return inputType switch {
            "unicodestring" => elementLength.HasValue
                ? elementLength.Value >
                  MaximumPayloadBytes / sizeof(char)
                    ? MaximumPayloadBytes + 1
                    : elementLength.Value * sizeof(char)
                : sizeof(char),
            "ansistring" => elementLength.HasValue &&
                            elementLength.Value >
                            MaximumPayloadBytes
                ? MaximumPayloadBytes + 1
                : elementLength ?? 1,
            "int8" or "uint8" => 1,
            "int16" or "uint16" => 2,
            "int32" or "uint32" or "hexint32" or
            "float" or "boolean" => 4,
            "int64" or "uint64" or "hexint64" or
            "double" or "filetime" => 8,
            "guid" or "systemtime" => 16,
            "pointer" => IntPtr.Size,
            "binary" => elementLength.HasValue &&
                        elementLength.Value >
                        MaximumPayloadBytes
                ? MaximumPayloadBytes + 1
                : elementLength ?? 0,
            "sid" => 8,
            _ => 0
        };
    }

    private static void ValidateFitsPayload(
        ManifestEventPayloadField field,
        long encodedBytes,
        int remainingBytes) {

        if (encodedBytes < 0 ||
            encodedBytes > remainingBytes) {
            throw new ArgumentOutOfRangeException(
                field.Name,
                $"Manifest payload field '{field.Name}' requires {encodedBytes} encoded bytes, exceeding the remaining {remainingBytes}-byte event payload budget.");
        }
    }

    private static void ValidateFixedLength(
        ManifestEventPayloadField field,
        int actual,
        int length,
        string unit) {

        if (actual > length) {
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' allows at most {length} {unit}, but {actual} were supplied.",
                field.Name);
        }
    }

    private static void ValidateEncodedLength(
        ManifestEventPayloadField field,
        int actual,
        int? expected) {

        if (expected.HasValue &&
            actual != expected.Value) {
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' requires length {expected.Value}, but the encoded value has length {actual}.",
                field.Name);
        }
    }

    private static byte[] EncodeBinary(
        ManifestEventPayloadField field,
        object? value) {

        if (value is byte[] bytes) {
            return bytes;
        }
        if (value is IEnumerable values and not string) {
            var converted = new List<byte>();
            foreach (object? item in values) {
                if (converted.Count >= MaximumPayloadBytes) {
                    throw new ArgumentOutOfRangeException(
                        field.Name,
                        $"Manifest payload field '{field.Name}' exceeds {MaximumPayloadBytes} bytes.");
                }
                converted.Add(Convert.ToByte(
                    RequireValue(field, item),
                    CultureInfo.InvariantCulture));
            }
            return converted.ToArray();
        }
        throw new ArgumentException(
            $"Manifest payload field '{field.Name}' requires a byte array.",
            field.Name);
    }

    private static Guid ConvertGuid(
        ManifestEventPayloadField field,
        object? value) {

        if (value is Guid guid) {
            return guid;
        }
        string text = Convert.ToString(
            RequireValue(field, value),
            CultureInfo.InvariantCulture) ?? string.Empty;
        if (Guid.TryParse(text, out Guid parsed)) {
            return parsed;
        }
        throw new ArgumentException(
            $"Manifest payload field '{field.Name}' requires a GUID.",
            field.Name);
    }

    private static DateTime ConvertDateTime(
        ManifestEventPayloadField field,
        object? value) {

        if (value is DateTime dateTime) {
            return dateTime.Kind == DateTimeKind.Utc
                ? dateTime
                : dateTime.ToUniversalTime();
        }
        if (value is DateTimeOffset offset) {
            return offset.UtcDateTime;
        }
        string text = Convert.ToString(
            RequireValue(field, value),
            CultureInfo.InvariantCulture) ?? string.Empty;
        if (DateTimeOffset.TryParse(
                text,
                CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal |
                DateTimeStyles.AdjustToUniversal,
                out DateTimeOffset parsed)) {
            return parsed.UtcDateTime;
        }
        throw new ArgumentException(
            $"Manifest payload field '{field.Name}' requires a date and time.",
            field.Name);
    }

    private static int ConvertHexInt32(
        ManifestEventPayloadField field,
        object? value) {

        if (value is string text) {
            string normalized = RemoveHexPrefix(text);
            if (uint.TryParse(
                    normalized,
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out uint parsed)) {
                return unchecked((int)parsed);
            }
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' requires a 32-bit " +
                "hexadecimal integer.",
                field.Name);
        }
        long number = Convert.ToInt64(
            RequireValue(field, value),
            CultureInfo.InvariantCulture);
        if (number < int.MinValue || number > uint.MaxValue) {
            throw new OverflowException(
                $"Manifest payload field '{field.Name}' requires a 32-bit value.");
        }
        return unchecked((int)number);
    }

    private static long ConvertHexInt64(
        ManifestEventPayloadField field,
        object? value) {

        if (value is string text) {
            string normalized = RemoveHexPrefix(text);
            if (ulong.TryParse(
                    normalized,
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out ulong parsed)) {
                return unchecked((long)parsed);
            }
            throw new ArgumentException(
                $"Manifest payload field '{field.Name}' requires a 64-bit " +
                "hexadecimal integer.",
                field.Name);
        }
        // PowerShell reads a decimal literal above Int64 as a decimal.
        if (value is ulong ||
            value is decimal number && number > long.MaxValue) {
            return unchecked((long)Convert.ToUInt64(
                value,
                CultureInfo.InvariantCulture));
        }
        return Convert.ToInt64(
            RequireValue(field, value),
            CultureInfo.InvariantCulture);
    }

    private static float ConvertSingle(
        ManifestEventPayloadField field,
        object? value) {

        object required = RequireValue(field, value);
        float number = Convert.ToSingle(
            required,
            CultureInfo.InvariantCulture);
        // Text such as "1e500" converts to infinity too, so only text without digits can mean it.
        bool infinite = required is string text
            ? !text.Any(char.IsDigit)
            : double.IsInfinity(Convert.ToDouble(
                required,
                CultureInfo.InvariantCulture));
        if (float.IsInfinity(number) && !infinite) {
            throw new OverflowException(
                $"Manifest payload field '{field.Name}' is too large for a 32-bit floating-point number.");
        }
        return number;
    }

    private static ulong ConvertPointer64(
        ManifestEventPayloadField field,
        object? value) {

        if (value is IntPtr pointer) {
            return unchecked((ulong)pointer.ToInt64());
        }
        if (value is UIntPtr unsignedPointer) {
            return unsignedPointer.ToUInt64();
        }
        return Convert.ToUInt64(
            RequireValue(field, value),
            CultureInfo.InvariantCulture);
    }

    private static uint ConvertPointer32(
        ManifestEventPayloadField field,
        object? value) {

        if (value is IntPtr pointer) {
            return unchecked((uint)pointer.ToInt32());
        }
        if (value is UIntPtr unsignedPointer) {
            return unsignedPointer.ToUInt32();
        }
        return Convert.ToUInt32(
            RequireValue(field, value),
            CultureInfo.InvariantCulture);
    }

    private static string RemoveHexPrefix(string value) {
        string normalized = value.Trim();
        return normalized.StartsWith(
            "0x",
            StringComparison.OrdinalIgnoreCase)
            ? normalized.Substring(2)
            : normalized;
    }

    private static byte[] EncodeSystemTime(DateTime value) {
        DateTime utc = value.Kind == DateTimeKind.Utc
            ? value
            : value.ToUniversalTime();
        byte[] bytes = new byte[16];
        WriteUInt16(bytes, 0, checked((ushort)utc.Year));
        WriteUInt16(bytes, 2, checked((ushort)utc.Month));
        WriteUInt16(bytes, 4, checked((ushort)utc.DayOfWeek));
        WriteUInt16(bytes, 6, checked((ushort)utc.Day));
        WriteUInt16(bytes, 8, checked((ushort)utc.Hour));
        WriteUInt16(bytes, 10, checked((ushort)utc.Minute));
        WriteUInt16(bytes, 12, checked((ushort)utc.Second));
        WriteUInt16(bytes, 14, checked((ushort)utc.Millisecond));
        return bytes;
    }

    private static byte[] EncodeSid(
        ManifestEventPayloadField field,
        object? value) {

        SecurityIdentifier sid;
        if (value is SecurityIdentifier securityIdentifier) {
            sid = securityIdentifier;
        } else {
            string text = Convert.ToString(
                RequireValue(field, value),
                CultureInfo.InvariantCulture) ?? string.Empty;
            try {
                sid = new SecurityIdentifier(text);
            } catch (ArgumentException exception) {
                throw new ArgumentException(
                    $"Manifest payload field '{field.Name}' requires a SID.",
                    field.Name,
                    exception);
            }
        }
        byte[] bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static void WriteUInt16(
        byte[] bytes,
        int offset,
        ushort value) {

        byte[] encoded = BitConverter.GetBytes(value);
        bytes[offset] = encoded[0];
        bytes[offset + 1] = encoded[1];
    }

    [DllImport(
        "kernel32.dll",
        CharSet = CharSet.Unicode,
        SetLastError = true)]
    private static extern int WideCharToMultiByte(
        uint codePage,
        uint flags,
        string wideText,
        int wideCharacterCount,
        byte[] multiByteText,
        int multiByteCount,
        IntPtr defaultCharacter,
        out int usedDefaultCharacter);

    [DllImport("kernel32.dll", ExactSpelling = true)]
    private static extern uint GetACP();
}

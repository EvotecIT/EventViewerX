using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>How a provider shows a value of an event in its text.</summary>
public enum EventValueFormat {
    /// <summary>As it is.</summary>
    Plain,
    /// <summary>A hexadecimal number, such as 0x1F.</summary>
    Hexadecimal,
    /// <summary>Bytes as one hexadecimal number.</summary>
    Binary,
    /// <summary>A time with nine digits after the second.</summary>
    FileTime,
    /// <summary>A time with three digits after the second.</summary>
    SystemTime,
    /// <summary>The text of a Windows error.</summary>
    Win32Error,
    /// <summary>The text of an HRESULT.</summary>
    HResult,
    /// <summary>The text of an NTSTATUS.</summary>
    NtStatus
}

internal static class EventValueFormatter {
    private static readonly Lazy<IReadOnlyDictionary<uint, string>> StatusTexts = new(static () => WindowsMessageTable.Read(@"%SystemRoot%\System32\ntdll.dll"));

    internal static EventValueFormat Find(string? inType, string? outType) {
        string shown = Name(outType), stored = Name(inType);
        return shown.StartsWith("HexInt", StringComparison.OrdinalIgnoreCase) || Is(shown, "ErrorCode") ? EventValueFormat.Hexadecimal
            : Is(shown, "Win32Error") ? EventValueFormat.Win32Error
            : Is(shown, "HResult") ? EventValueFormat.HResult
            : Is(shown, "NTStatus") ? EventValueFormat.NtStatus
            : Is(stored, "Binary") && (shown.Length == 0 || Is(shown, "hexBinary")) ? EventValueFormat.Binary
            : Is(stored, "FILETIME") ? EventValueFormat.FileTime
            : Is(stored, "SYSTEMTIME") ? EventValueFormat.SystemTime
            : EventValueFormat.Plain;

        static string Name(string? type) => type == null ? string.Empty : type.Substring(type.IndexOf(':') + 1);
        static bool Is(string left, string right) => string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    internal static string Format(EventValueFormat format, string value) => format switch {
        EventValueFormat.Hexadecimal => EventMessageFormatter.ToHex(value),
        EventValueFormat.Binary => value.Length == 0 ? value : "0x" + value,
        EventValueFormat.FileTime => Time(value, 9),
        EventValueFormat.SystemTime => Time(value, 3),
        EventValueFormat.Win32Error or EventValueFormat.HResult or EventValueFormat.NtStatus => Error(format, value),
        _ => value
    };

    private static string Time(string value, int digits) {
        int dot = value.LastIndexOf('.');
        return dot > 0 && value.EndsWith("Z", StringComparison.Ordinal) && value.Length - dot - 2 is > 0 and < 10
            ? value.Substring(0, value.Length - 1).PadRight(dot + 10, '0').Substring(0, dot + 1 + digits) + "Z" : value;
    }

    /// <summary>Only Windows has the texts of its errors. Elsewhere the number is the best there is.</summary>
    private static string Error(EventValueFormat format, string value) {
        if (!EventMessageFormatter.TryReadNumber(value, out uint number)) { return value; }
        string hexadecimal = "0x" + number.ToString("x", CultureInfo.InvariantCulture);
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) { return hexadecimal; }
        if (format == EventValueFormat.NtStatus) {
            return StatusTexts.Value.TryGetValue(number, out string? status) ? status.TrimEnd() : $"Unknown NTSTATUS Error code: {hexadecimal}";
        }
        string text = new Win32Exception(unchecked((int)number)).Message;
        return !text.StartsWith("Unknown error", StringComparison.Ordinal) ? text.TrimEnd()
            : format == EventValueFormat.HResult ? $"Unknown HResult Error code: {hexadecimal}" : $"Unknown Win32 Error code: {hexadecimal}";
    }
}

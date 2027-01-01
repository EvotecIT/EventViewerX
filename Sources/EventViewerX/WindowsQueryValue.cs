using System.Globalization;
using System.Text.RegularExpressions;

namespace EventViewerX;

/// <summary>
/// How Windows compares the value of an event with the text in a query. The portable reader and the filter for
/// ForwardedEvents use the same rules, so that every way of reading finds the same events.
/// </summary>
internal static class WindowsQueryValue {
    private static readonly Regex TimeLiteral = new(
        @"^\s*([0-9]{1,4})-([0-9]{1,2})-([0-9]{1,2})T([0-9]{1,2}):([0-9]{1,2}):([0-9]{1,2})(?:\.([0-9]{1,9}))?Z",
        RegexOptions.CultureInvariant);

    /// <summary>Compares two times in whole milliseconds. Windows leaves out the rest of both.</summary>
    internal static int CompareTime(DateTime value, DateTime expected) =>
        (value.Ticks / TimeSpan.TicksPerMillisecond).CompareTo(expected.Ticks / TimeSpan.TicksPerMillisecond);

    /// <summary>
    /// Reads a time in a query. Windows wants the form <c>2026-01-02T03:04:05.678Z</c>, without an offset, and no comparison
    /// with another text finds an event. A time that doesn't exist is older than every event.
    /// </summary>
    internal static bool TryReadTime(string text, out DateTime time) {
        time = DateTime.MinValue;
        Match match = TimeLiteral.Match(text);
        if (!match.Success) { return false; }
        int Part(int index) => int.Parse(match.Groups[index].Value, CultureInfo.InvariantCulture);
        int year = Part(1), month = Part(2), day = Part(3), hour = Part(4), minute = Part(5), second = Part(6);
        if (year < 1601 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month) || hour > 23 || minute > 59 || second > 59) {
            return true;
        }
        string fraction = match.Groups[7].Value.PadRight(7, '0').Substring(0, 7);
        time = new DateTime(year, month, day, hour, minute, second, DateTimeKind.Utc).AddTicks(int.Parse(fraction, CultureInfo.InvariantCulture));
        return true;
    }

    /// <summary>
    /// Reads a number in a query, which can be decimal or start with 0x. Nothing counts as 0. No comparison of a stored number
    /// with another text finds an event, not even one with <c>!=</c>.
    /// </summary>
    internal static bool TryReadNumber(string text, out decimal number) =>
        // Windows takes the largest number for a failed conversion.
        TryReadStoredNumber(text, out number) && number < ulong.MaxValue;

    /// <summary>Reads a number of an event, which can also be the largest one.</summary>
    internal static bool TryReadStoredNumber(string text, out decimal number) {
        number = 0;
        if (text.Length == 0) { return true; }
        int sign = text[0] is '+' or '-' ? 1 : 0;
        if (string.CompareOrdinal(text, sign, "0x", 0, 2) == 0 || string.CompareOrdinal(text, sign, "0X", 0, 2) == 0) {
            if (!ulong.TryParse(text.Substring(sign + 2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong bits)) { return false; }
            number = text[0] == '-' ? -(decimal)bits : bits;
            return true;
        }
        return decimal.TryParse(text, NumberStyles.AllowLeadingWhite | NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Compares the bytes of identifiers. Windows counts the one with the higher byte as smaller.</summary>
    internal static int CompareBytes(byte[] value, byte[] expected) {
        for (int index = 0; index < value.Length && index < expected.Length; index++) {
            if (value[index] != expected[index]) { return expected[index].CompareTo(value[index]); }
        }
        return expected.Length.CompareTo(value.Length);
    }

    /// <summary>Reads a security identifier into the bytes that Windows compares.</summary>
    internal static byte[]? ReadSid(string text) {
        string[] parts = text.Split('-');
        if (parts.Length is < 4 or > 18 || parts[0] is not ("S" or "s") || parts[1] != "1" ||
            !long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long authority) || authority >> 48 != 0) {
            return null;
        }
        var bytes = new byte[8 + (parts.Length - 3) * 4];
        bytes[0] = 1;
        bytes[1] = (byte)(parts.Length - 3);
        for (int index = 0; index < 6; index++) { bytes[7 - index] = (byte)(authority >> (index * 8)); }
        for (int index = 3; index < parts.Length; index++) {
            if (!uint.TryParse(parts[index], NumberStyles.None, CultureInfo.InvariantCulture, out uint part)) { return null; }
            BitConverter.GetBytes(part).CopyTo(bytes, 8 + (index - 3) * 4);
        }
        return bytes;
    }

    /// <summary>Compares a stored text with the text in a query. Windows counts the longer one as smaller and ignores the case of A to Z.</summary>
    internal static int CompareText(string value, string expected) => value.Length != expected.Length
        ? expected.Length.CompareTo(value.Length)
        : WindowsTextComparer.Compare(value, expected);

    /// <summary>Applies a comparison to the order of a value and the one in the query.</summary>
    internal static bool Matches(int order, string comparison) => comparison switch {
        "=" => order == 0,
        "!=" => order != 0,
        ">=" => order >= 0,
        "<=" => order <= 0,
        ">" => order > 0,
        "<" => order < 0,
        _ => throw new ArgumentOutOfRangeException(nameof(comparison))
    };
}

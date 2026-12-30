using System.Globalization;
using System.Text;

namespace EventViewerX;

/// <summary>Puts the values of an event into the text of its provider, as Windows does.</summary>
internal static class EventMessageFormatter {
    internal static string Format(string text, IReadOnlyList<string> values, IReadOnlyDictionary<uint, string> codes) {
        var result = new StringBuilder(text.Length + values.Count * 16);
        for (int index = 0; index < text.Length; index++) {
            char current = text[index];
            if (current != '%' || index + 1 == text.Length) {
                result.Append(current);
                continue;
            }
            char next = text[++index];
            switch (next) {
                case '0':
                    return End(result);
                case 'n':
                    result.Append("\r\n");
                    break;
                case 'r':
                    result.Append('\r');
                    break;
                case 't':
                    result.Append('\t');
                    break;
                case 'b':
                    result.Append(' ');
                    break;
                case '%':
                    if (ReadCode(text, index + 1, out int end) is { } code) {
                        AppendCode(result, code, text, index - 1, end, codes);
                        index = end - 1;
                    } else {
                        result.Append('%');
                    }
                    break;
                case >= '1' and <= '9':
                    int number = next - '0';
                    if (index + 1 < text.Length && text[index + 1] is >= '0' and <= '9') {
                        number = number * 10 + (text[++index] - '0');
                    }
                    SkipFormat(text, ref index);
                    if (number <= values.Count) {
                        AppendValue(result, values[number - 1], codes);
                    } else {
                        result.Append('%').Append(number.ToString(CultureInfo.InvariantCulture));
                    }
                    break;
                case '.':
                case '!':
                    result.Append(next);
                    break;
                default:
                    result.Append('%').Append(next);
                    break;
            }
        }
        return End(result);
    }

    /// <summary>Whether a text has places such as %1 for values.</summary>
    internal static bool HasPlaces(string text) {
        for (int index = 0; index + 1 < text.Length; index++) {
            if (text[index] != '%') { continue; }
            char next = text[++index];
            if (next is >= '1' and <= '9') { return true; }
            // Windows ends the text here.
            if (next == '0') { return false; }
        }
        return false;
    }

    /// <summary>A number in the form that Windows uses for a hexadecimal one. Other values stay as they are.</summary>
    internal static string ToHex(string value) =>
        value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? "0x" + value.Substring(2).ToUpperInvariant()
        : ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out ulong number) ? "0x" + number.ToString("X", CultureInfo.InvariantCulture)
        : long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long negative)
            ? "0x" + (negative >= int.MinValue ? unchecked((uint)negative).ToString("X", CultureInfo.InvariantCulture) : negative.ToString("X", CultureInfo.InvariantCulture))
        : value;

    internal static bool TryReadNumber(string value, out uint number) {
        if (value.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) {
            return uint.TryParse(value.Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
        }
        bool read = long.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long signed) && signed is >= int.MinValue and <= uint.MaxValue;
        number = unchecked((uint)signed);
        return read;
    }

    /// <summary>A value can have codes such as %%2313 among its words.</summary>
    private static void AppendValue(StringBuilder result, string value, IReadOnlyDictionary<uint, string> codes) {
        int start = 0;
        for (int found = value.IndexOf("%%", StringComparison.Ordinal); found >= 0; found = value.IndexOf("%%", start, StringComparison.Ordinal)) {
            result.Append(value, start, found - start);
            if (ReadCode(value, found + 2, out int end) is { } code) {
                AppendCode(result, code, value, found, end, codes);
                start = end;
            } else {
                result.Append("%%");
                start = found + 2;
            }
        }
        result.Append(value, start, value.Length - start);
    }

    private static uint? ReadCode(string text, int start, out int end) {
        end = start;
        while (end < text.Length && text[end] is >= '0' and <= '9') {
            end++;
        }
        return end > start && uint.TryParse(text.Substring(start, end - start), NumberStyles.None, CultureInfo.InvariantCulture, out uint code) ? code : null;
    }

    /// <summary>An unknown code stays as it is, so that somebody can look it up.</summary>
    private static void AppendCode(StringBuilder result, uint code, string source, int start, int end, IReadOnlyDictionary<uint, string> codes) {
        if (codes.TryGetValue(code, out string? text)) {
            result.Append(text.TrimEnd());
        } else {
            result.Append(source, start, end - start);
        }
    }

    /// <summary>Skips a format such as !s! or !08X!. The values are text already.</summary>
    private static void SkipFormat(string text, ref int index) {
        if (index + 1 < text.Length && text[index + 1] == '!') {
            int end = text.IndexOf('!', index + 2);
            if (end > 0) {
                index = end;
            }
        }
    }

    private static string End(StringBuilder result) {
        while (result.Length > 0 && result[result.Length - 1] is '\r' or '\n' or ' ') {
            result.Length--;
        }
        return result.ToString();
    }
}

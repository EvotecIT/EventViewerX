using System.Globalization;
using System.Text.RegularExpressions;

namespace PSEventViewer;

/// <summary>Reads event IDs, record IDs, levels and keywords without rounding them or dropping separators.</summary>
internal static class WholeNumber {
    internal static bool IsHexadecimal(string text) => Regex.IsMatch(text, @"^\s*0[xX][0-9a-fA-F]{1,16}\s*$");

    /// <summary>Reads a whole number, decimal text as Get-WinEvent takes it, such as '7040' and '7040.0', and text such as '0x1B80'.</summary>
    internal static bool TryRead(object? value, out long number) {
        number = 0;
        switch (value) {
            case Enum item:
                number = item.GetTypeCode() == TypeCode.UInt64
                    ? unchecked((long)Convert.ToUInt64(item, CultureInfo.InvariantCulture))
                    : Convert.ToInt64(item, CultureInfo.InvariantCulture);
                return true;
            case sbyte or byte or short or ushort or int or uint or long:
                number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                return true;
            case ulong item when item <= long.MaxValue:
                number = (long)item;
                return true;
            case decimal item:
                return TryReadText(item.ToString(CultureInfo.InvariantCulture), out number);
            // From here on, a double no longer holds every whole number.
            case double or float when Math.Abs(Convert.ToDouble(value, CultureInfo.InvariantCulture)) <= 9007199254740992d:
                double real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                number = (long)real;
                return number == real;
            case string or char:
                string text = Convert.ToString(value, CultureInfo.InvariantCulture)!;
                return TryReadText(text, out number);
            default:
                return false;
        }
    }

    internal static string Describe(object? value) => PowerShellEventInput.IsNull(value)
        ? "One of its values is empty."
        : $"'{Convert.ToString(value, CultureInfo.InvariantCulture)}' is not a whole number. Use a number such as 4624 or its hexadecimal form 0x1210.";

    private static bool TryReadText(string text, out long number) {
        if (IsHexadecimal(text)) {
            return long.TryParse(text.Trim().Substring(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out number);
        }
        Match match = Regex.Match(text, @"^\s*(-?[0-9]+)(\.0+)?\s*$");
        number = 0;
        return match.Success && long.TryParse(match.Groups[1].Value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }
}

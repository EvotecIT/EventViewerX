using System;
using System.Globalization;
using System.Collections.Concurrent;
using System.Linq;
using System.Text.RegularExpressions;

namespace EventViewerX.Rules;

internal static class RuleHelpers
{
    /// <summary>
    /// Parses the common <c>NoNameA0</c>/<c>NoNameA1</c> date and time fragments emitted by many OS events into UTC.
    /// </summary>
    /// <param name="e">Source event whose data dictionary contains the unlabeled date/time fields.</param>
    /// <returns>UTC <see cref="DateTime"/> when both fragments are present and parseable; otherwise <c>null</c>.</returns>
    /// <remarks>Windows writes the date in the language of the computer. When both day and month orders are possible, the one shortly before the event counts.</remarks>
    /// <example>
    /// When Directory Service events store date in <c>NoNameA1</c> (e.g., "2025-02-12") and time in <c>NoNameA0</c> (e.g., "08:51:44"),
    /// call <c>ParseUnlabeledOsTimestamp(evt)</c> to normalise to UTC without hand-written concatenation logic.
    /// </example>
    internal static DateTime? ParseUnlabeledOsTimestamp(EventObject e)
    {
        if (e == null) return null;

        var date = e.GetValueFromDataDictionary("NoNameA1");
        var time = e.GetValueFromDataDictionary("NoNameA0");

        // Windows inserts directional formatting marks into localized shutdown timestamps.
        date = new string(date.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray());
        time = new string(time.Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray());

        if (string.IsNullOrWhiteSpace(date) || string.IsNullOrWhiteSpace(time))
        {
            return null;
        }

        // Some languages write 10.06.28, which would be read as a date.
        time = Regex.Replace(time, @"^(\s*\d{1,2})\.(\d{1,2})(?:\.(\d{1,2}))?(?!\d)", static match =>
            match.Groups[1].Value + ":" + match.Groups[2].Value + (match.Groups[3].Success ? ":" + match.Groups[3].Value : string.Empty));
        if (!DateTime.TryParse(time, CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out var clock))
        {
            return null;
        }
        var readings = ReadDates(date)
            .Select(day => DateTime.SpecifyKind(day + clock.TimeOfDay, DateTimeKind.Local).ToUniversalTime())
            .Distinct().ToArray();
        if (e.TimeCreated == DateTime.MinValue)
        {
            return readings.Length == 1 ? readings[0] : null;
        }
        // The text is in the time zone of the other computer, so it can be up to a day ahead here.
        var latest = e.TimeCreated.ToUniversalTime().AddDays(1);
        // Swapping day and month moves a date by at least 27 days, so at most one reading is this close.
        var near = readings.Where(reading => reading <= latest && reading > latest.AddDays(-27)).ToArray();
        if (near.Length == 1)
        {
            return near[0];
        }
        return readings.Length == 1 && readings[0] <= latest ? readings[0] : null;
    }

    /// <summary>Lists the dates that a numeric date can mean, because the event doesn't say in which order it was written.</summary>
    private static IEnumerable<DateTime> ReadDates(string date)
    {
        if (date.Any(char.IsLetter))
        {
            // The name of the month leaves only one reading.
            if (DateTime.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.None, out var named))
            {
                yield return named.Date;
            }
            yield break;
        }
        string[] formats = { "yyyy-M-d", "M-d-yyyy", "d-M-yyyy", "M-d-yy", "d-M-yy", "yy-M-d" };
        string numbers = Regex.Replace(date.Trim().TrimEnd('.'), @"[^0-9]+", "-");
        foreach (var format in formats)
        {
            if (DateTime.TryParseExact(numbers, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
            {
                yield return day;
            }
        }
    }

    /// <summary>
    /// Reads when Windows last noted that it was running, which event 6008 keeps. The binary data has the time in UTC.
    /// The text has it in the time zone of the computer that wrote it, so only the text of this computer is used.
    /// </summary>
    internal static DateTime? ReadLastRunning(EventObject e) =>
        ReadBinaryUtc(e) ?? (EventLogTarget.IsLocalMachine(e.ComputerName) ? ParseUnlabeledOsTimestamp(e) : null);

    /// <summary>The binary data starts with the same moment as local time and as UTC, in 16 bytes each.</summary>
    private static DateTime? ReadBinaryUtc(EventObject e)
    {
        string hex = e.GetValueFromDataDictionary("Binary");
        if (hex.Length < 64) return null;
        if (ReadSystemTime(hex, 0) is not { } local || ReadSystemTime(hex, 32) is not { } utc) return null;
        // Other data must not be taken for a time. No time zone is further than this from UTC.
        if (Math.Abs((local - utc).TotalHours) > 14) return null;
        return e.TimeCreated == DateTime.MinValue || utc <= e.TimeCreated.ToUniversalTime().AddDays(1) ? utc : null;
    }

    private static DateTime? ReadSystemTime(string hex, int start)
    {
        var parts = new int[8];
        for (int index = 0; index < parts.Length; index++)
        {
            // Every part has its low byte first.
            if (!int.TryParse(hex.Substring(start + index * 4 + 2, 2) + hex.Substring(start + index * 4, 2),
                    NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out parts[index])) return null;
        }
        if (parts[0] is < 1601 or > 9999 || parts[1] is < 1 or > 12 || parts[3] < 1 || parts[3] > DateTime.DaysInMonth(parts[0], parts[1]) ||
            parts[4] > 23 || parts[5] > 59 || parts[6] > 59 || parts[7] > 999) return null;
        return new DateTime(parts[0], parts[1], parts[3], parts[4], parts[5], parts[6], parts[7], DateTimeKind.Utc);
    }

    /// <summary>
    /// Reads when Windows started or stopped: from the event data, or the time of the event when it holds no usable one.
    /// </summary>
    internal static DateTime ReadOsTimestamp(EventObject e) =>
        ParseUnlabeledOsTimestamp(e)
        ?? ParseDateTimeLoose(e.GetValueFromDataDictionary("StartTime"))
        ?? ParseDateTimeLoose(e.GetValueFromDataDictionary("StopTime"))
        ?? e.TimeCreated.ToUniversalTime();

    /// <summary>
    /// Attempts to parse a loosely formatted date/time value and returns the result in UTC.
    /// </summary>
    /// <param name="value">String containing a date/time representation; can be any culture-invariant format accepted by <see cref="DateTime.TryParse(string?, IFormatProvider?, DateTimeStyles, out DateTime)"/>.</param>
    /// <returns>UTC <see cref="DateTime"/> when parsed; otherwise <c>null</c>.</returns>
    internal static DateTime? ParseDateTimeLoose(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var dt))
        {
            return dt.ToUniversalTime();
        }
        return null;
    }

    /// <summary>
    /// Backward-compatibility shim for older rule files expecting <c>ParseUnlabeledDateTime</c>.
    /// </summary>
    /// <param name="e">Event containing <c>NoNameA0</c>/<c>NoNameA1</c> fragments.</param>
    /// <returns>UTC timestamp or <c>null</c> if unavailable.</returns>
    internal static DateTime? ParseUnlabeledDateTime(EventObject e) => ParseUnlabeledOsTimestamp(e);

    /// <summary>Reads a code that Windows writes as a decimal or 0x number.</summary>
    internal static uint? ParseCode(string? value)
    {
        string text = value?.Trim() ?? string.Empty;
        bool hex = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
        return uint.TryParse(hex ? text.Substring(2) : text, hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None,
            CultureInfo.InvariantCulture, out uint number) ? number : null;
    }

    /// <summary>
    /// Checks if an event originates from any of the specified providers (case-insensitive).
    /// </summary>
    /// <param name="e">Event to inspect.</param>
    /// <param name="providers">One or more provider names to match.</param>
    /// <returns><c>true</c> when the provider matches; otherwise <c>false</c>.</returns>
    internal static bool IsProvider(EventObject e, params string[] providers)
    {
        if (e == null || providers == null) return false;
        foreach (var p in providers)
        {
            if (string.Equals(e.ProviderName, p, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Checks if an event belongs to any of the specified channels (case-insensitive).
    /// </summary>
    /// <param name="e">Event to inspect.</param>
    /// <param name="channels">One or more channel names (e.g., <c>Security</c>, <c>System</c>).</param>
    /// <returns><c>true</c> when the channel matches; otherwise <c>false</c>.</returns>
    internal static bool IsChannel(EventObject e, params string[] channels)
    {
        if (e == null || channels == null) return false;
        foreach (var c in channels)
        {
            if (string.Equals(e.OriginalLogName, c, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    /// <summary>
    /// Reads the first integer value from the event's data dictionary using the provided keys.
    /// </summary>
    /// <param name="e">Event whose data dictionary should be queried.</param>
    /// <param name="keys">Candidate field names to probe in order.</param>
    /// <returns>Parsed integer when found; otherwise <c>null</c>.</returns>
    internal static int? GetInt(EventObject e, params string[] keys)
    {
        if (e == null || keys == null) return null;
        foreach (var k in keys)
        {
            var v = e.GetValueFromDataDictionary(k);
            if (!string.IsNullOrWhiteSpace(v) && int.TryParse(v, out var i)) return i;
        }
        return null;
    }

    /// <summary>
    /// Normalizes IPv6-mapped and loopback addresses to friendlier IPv4/localhost strings.
    /// </summary>
    internal static string NormalizeIp(string? ip)
    {
        if (string.IsNullOrWhiteSpace(ip)) return string.Empty;
        var trimmedIp = ip!.Trim();
        if (trimmedIp.Equals("::1", StringComparison.OrdinalIgnoreCase)) return "127.0.0.1";
        return EventAddress.Normalize(trimmedIp);
    }

    // Cache to avoid repeated reflection when describing flags.
    private static readonly ConcurrentDictionary<Type, EnumFlag[]> _enumFlagCache = new();

    private sealed class EnumFlag
    {
        public EnumFlag(Enum value, ulong raw, string name)
        {
            Value = value;
            Raw = raw;
            Name = name;
        }

        public Enum Value { get; }
        public ulong Raw { get; }
        public string Name { get; }
    }

    /// <summary>
    /// Returns a comma-separated list of flagged enum names, falling back to the raw value when no flags are set.
    /// </summary>
    internal static string DescribeFlags<TEnum>(TEnum? value) where TEnum : struct, Enum
    {
        if (!value.HasValue) return string.Empty;

        var enumType = typeof(TEnum);
        var flags = _enumFlagCache.GetOrAdd(enumType, static _ =>
#if NET8_0_OR_GREATER
            Enum.GetValues<TEnum>()
                .Select(static value => (Enum)(object)value)
#else
            Enum.GetValues(typeof(TEnum))
                .Cast<Enum>()
#endif
                .Select(static enumValue => new EnumFlag(
                    enumValue,
                    Convert.ToUInt64(enumValue),
                    enumValue.ToString()))
                .ToArray());

        var rawValue = Convert.ToUInt64(value.Value);
        var names = flags
            .Where(f => f.Raw != 0 && (rawValue & f.Raw) == f.Raw)
            .Select(f => f.Name)
            .ToList();

        return names.Count == 0 ? value.Value.ToString() : string.Join(", ", names);
    }

    /// <summary>
    /// Returns the best-available message text for an event, preferring the richest content among subject, rendered message,
    /// unlabeled data (<c>NoNameA0</c>), and <c>#text</c> payloads. Useful when remote queries omit the rendered message.
    /// </summary>
    /// <param name="e">Event whose message text should be resolved.</param>
    /// <returns>Non-null string containing the longest available message fragment.</returns>
    /// <example>
    /// Remote Security log queries sometimes return an empty <c>Message</c>; calling <c>GetMessage(evt)</c> will fall back to
    /// <c>NoNameA0</c> or <c>#text</c> so parsers can still display a meaningful description.
    /// </example>
    internal static string GetMessage(EventObject e)
    {
        if (e == null) return string.Empty;

        var subject = e.MessageSubject;
        var rendered = e.Message;
        var data = e.GetValueFromDataDictionary("NoNameA0");
        var text = e.GetValueFromDataDictionary("#text");

        // Prefer the longest non-empty payload so we keep rich details when rendered message is truncated.
        string best = string.Empty;
        if (!string.IsNullOrWhiteSpace(subject)) best = subject;
        if (!string.IsNullOrWhiteSpace(rendered) && rendered.Length > best.Length) best = rendered;
        if (!string.IsNullOrWhiteSpace(data) && data.Length > best.Length) best = data;
        if (!string.IsNullOrWhiteSpace(text) && text.Length > best.Length) best = text;

        return best ?? string.Empty;
    }
}

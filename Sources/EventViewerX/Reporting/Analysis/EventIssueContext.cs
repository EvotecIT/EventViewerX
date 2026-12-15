using System.Globalization;

namespace EventViewerX.Reporting;

/// <summary>The events one issue is made of, with the questions rules ask about them.</summary>
internal sealed class EventIssueContext {
    internal EventIssueContext(string? subject, IReadOnlyList<EventReportRow> rows, IReadOnlyList<EventReportRow> relatedRows) {
        Subject = subject;
        Rows = NewestFirst(rows);
        RelatedRows = NewestFirst(relatedRows);
        Computers = CountComputers(Rows);
    }

    internal string? Subject { get; }
    internal IReadOnlyList<EventReportRow> Rows { get; }
    internal IReadOnlyList<EventReportRow> RelatedRows { get; }
    internal IReadOnlyList<EventReportComputerCount> Computers { get; }
    internal DateTime FirstSeenUtc => EventAggregationEngine.NormalizeDateTimeUtc(Rows[Rows.Count - 1].TimeCreated);
    internal DateTime LastSeenUtc => EventAggregationEngine.NormalizeDateTimeUtc(Rows[0].TimeCreated);
    internal int Count => Rows.Count;

    /// <summary>"26 times", "once".</summary>
    internal string Times => TimesText(Count);

    /// <summary>"26 times", "once".</summary>
    internal static string TimesText(int count) => count switch {
        1 => "once",
        2 => "twice",
        _ => Number(count) + " times"
    };

    /// <summary>" on PC01" or " on 3 computers"; empty when the events name no computer.</summary>
    internal string OnComputers => Computers.Count switch {
        0 => string.Empty,
        1 => " on " + ShortName(Computers[0].Computer),
        _ => " on " + Number(Computers.Count) + " computers"
    };

    /// <summary>The same issue narrowed to certain events; may be empty.</summary>
    internal EventIssueContext Only(params int[] eventIds) =>
        new(Subject, Rows.Where(row => Array.IndexOf(eventIds, row.EventId) >= 0).ToArray(), Array.Empty<EventReportRow>());

    /// <summary>Distinct values of the first field each event carries, most common first.</summary>
    internal IReadOnlyList<KeyValuePair<string, int>> Values(params string[] fields) => Values(row => Field(row, fields));

    private IReadOnlyList<KeyValuePair<string, int>> Values(Func<EventReportRow, string?> read) => Rows
        .Select(read)
        .Where(static value => value != null)
        .GroupBy(static value => value!, StringComparer.OrdinalIgnoreCase)
        .Select(static group => new KeyValuePair<string, int>(group.Key, group.Count()))
        .OrderByDescending(static item => item.Value)
        .ThenBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    /// <summary>The value at least half the events share, or null.</summary>
    internal string? Common(params string[] fields) => Common(row => Field(row, fields));

    internal string? Common(Func<EventReportRow, string?> read) {
        IReadOnlyList<KeyValuePair<string, int>> values = Values(read);
        return values.Count > 0 && values[0].Value * 2 >= Count ? values[0].Key : null;
    }

    /// <summary>"ntdll.dll" when every event agrees, otherwise "ntdll.dll (20), other.dll (6)".</summary>
    internal string? Summary(string[] fields, Func<string, string>? format = null, int maximum = 4) => Summary(row => Field(row, fields), format, maximum);

    internal string? Summary(Func<EventReportRow, string?> read, Func<string, string>? format = null, int maximum = 4) {
        IReadOnlyList<KeyValuePair<string, int>> values = Values(read);
        if (values.Count == 0) {
            return null;
        }
        string Text(string value) => format == null ? value : format(value);
        if (values.Count == 1 && values[0].Value == Count) {
            return Text(values[0].Key);
        }
        string text = string.Join(", ", values.Take(maximum).Select(item => Text(item.Key) + " (" + Number(item.Value) + ")"));
        return values.Count > maximum ? text + " and " + Number(values.Count - maximum) + " more" : text;
    }

    /// <summary>The first field with a value, read from typed and raw records alike.</summary>
    internal static string? Field(EventReportRow row, params string[] fields) {
        foreach (string field in fields) {
            if (row.Values.TryGetValue(field, out object? value) || TryFind(row.Values, field, out value)) {
                string text = Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
                if (text.Length > 0 && text.Trim('-', '\\', '/', ' ').Length > 0) {
                    return Readable(text);
                }
            }
        }
        return null;
    }

    internal static IReadOnlyList<EventReportComputerCount> CountComputers(IEnumerable<EventReportRow> rows) => rows
        .Where(static row => !string.IsNullOrWhiteSpace(row.SourceComputer))
        .GroupBy(static row => row.SourceComputer.Trim(), StringComparer.OrdinalIgnoreCase)
        .Select(static group => new EventReportComputerCount(group.Key, group.Count()))
        .OrderByDescending(static item => item.Count)
        .ThenBy(static item => item.Computer, StringComparer.OrdinalIgnoreCase)
        .ToArray();

    internal static string Number(int value) => value.ToString("N0", CultureInfo.InvariantCulture);

    internal static string Plural(int count, string singular, string? plural = null) =>
        Number(count) + " " + (count == 1 ? singular : plural ?? singular + "s");

    /// <summary>A pseudonym from a privacy-reduced report, shortened so it can be read and still told apart.</summary>
    internal static string Readable(string value) {
        const string prefix = "hmac-sha256:";
        return value.StartsWith(prefix, StringComparison.Ordinal) && value.Length > prefix.Length + 8
            ? "hidden-" + value.Substring(prefix.Length, 8)
            : value;
    }

    /// <summary>The host part of a full computer name; addresses and tokens stay whole.</summary>
    internal static string ShortName(string computer) {
        computer = Readable(computer);
        int dot = computer.IndexOf('.');
        return dot > 0 && !System.Net.IPAddress.TryParse(computer, out _) ? computer.Substring(0, dot) : computer;
    }

    private static EventReportRow[] NewestFirst(IReadOnlyList<EventReportRow> rows) =>
        rows.OrderByDescending(static row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated)).ToArray();

    // Persisted rows may carry a case-sensitive dictionary.
    private static bool TryFind(IReadOnlyDictionary<string, object?> values, string field, out object? value) {
        foreach (KeyValuePair<string, object?> item in values) {
            if (string.Equals(item.Key, field, StringComparison.OrdinalIgnoreCase)) {
                value = item.Value;
                return true;
            }
        }
        value = null;
        return false;
    }
}
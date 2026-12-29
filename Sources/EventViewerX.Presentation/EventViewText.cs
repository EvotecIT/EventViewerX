using System.Collections;
using System.Globalization;
using System.Text;
using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>Turns event values into short literal text. Nothing from an event is ever read as markup.</summary>
internal static class EventViewText {
    private const int LongestValue = 400;

    internal static string Value(object? value) {
        string text = value switch {
            null => string.Empty,
            string literal => literal,
            Enum item => Words(item.ToString()),
            bool flag => flag ? "yes" : "no",
            DateTime date => Time(date),
            IEnumerable items => string.Join(", ", items.Cast<object?>().Take(5).Select(Value)),
            IFormattable number => number.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty
        };
        text = OneLine(text);
        return text is "N/A" || text.All(static letter => letter is '-' or '\\') ? string.Empty : text;
    }

    internal static string Time(DateTime value) =>
        (value.Kind == DateTimeKind.Utc ? value.ToLocalTime() : value).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);

    /// <summary>A period, with the date once when it starts and ends on the same day.</summary>
    internal static string Period(DateTime first, DateTime last) {
        string start = Time(first), end = Time(last);
        return start == end ? start : start + " – " + (start.Substring(0, 10) == end.Substring(0, 10) ? end.Substring(11) : end);
    }

    /// <summary>Provider names without the prefix that Event Viewer leaves out too.</summary>
    internal static string Provider(string? name) => name != null && name.StartsWith("Microsoft-Windows-", StringComparison.OrdinalIgnoreCase)
        ? name.Substring(18) : name ?? string.Empty;

    /// <summary>Services that log through .NET write their category and event ID before the message.</summary>
    internal static string? WithoutLoggerPrefix(string? message) {
        if (message == null || !message.StartsWith("Category: ", StringComparison.Ordinal)) { return message; }
        int start = message.IndexOf("\nEventId: ", StringComparison.Ordinal);
        int end = start < 0 ? -1 : message.IndexOf('\n', start + 1);
        return end < 0 || string.IsNullOrWhiteSpace(message.Substring(end)) ? message : message.Substring(end + 1);
    }

    /// <summary>Computer names without their domain, unless two domains have a computer of the same name.</summary>
    internal static string[] ShortNames(IEnumerable<string> computers) => computers.Distinct(StringComparer.OrdinalIgnoreCase)
        .GroupBy(ShortName, StringComparer.OrdinalIgnoreCase)
        .SelectMany(static same => same.Where(static name => name.IndexOf('.') >= 0).Skip(1).Any() ? same.AsEnumerable() : new[] { same.Key }).ToArray();

    /// <summary>A computer name without its domain. Addresses stay complete.</summary>
    internal static string ShortName(string? computer) {
        int dot = computer?.IndexOf('.') ?? -1;
        return dot <= 0 || System.Net.IPAddress.TryParse(computer, out _) ? computer ?? string.Empty : computer!.Substring(0, dot);
    }

    internal static TableCell Cell(object? value) {
        string text = Value(value);
        return text.Length == 0 ? new TableCell("[muted]—[/]") : new TableCell(Markup.Escape(text));
    }

    internal static TableCell Muted(string text) => new("[muted]" + Markup.Escape(text) + "[/]");

    /// <summary>What was added or removed reads at a glance; other actions stay plain.</summary>
    internal static TableCell Action(object? value) {
        string text = Value(value);
        if (text.Length == 0) { return new TableCell("[muted]—[/]"); }
        if (Contains(text, "removed") || Contains(text, "unlinked") || Contains(text, "deleted") || Contains(text, "disabled") || Contains(text, "locked out")) {
            return new TableCell("[warn]" + Markup.Escape(text) + "[/]");
        }
        return Contains(text, "added") || Contains(text, "created") || Contains(text, "enabled")
            ? new TableCell("[info]" + Markup.Escape(text) + "[/]")
            : new TableCell(Markup.Escape(text));
    }

    /// <summary>Security events all have the level Information, so a failed audit is shown instead of it.</summary>
    internal static TableCell Level(byte? level, string? name, bool failedAudit) => level switch {
        1 => TableCell.ForStatus(StatusKind.Fail, "Critical"),
        2 => TableCell.ForStatus(StatusKind.Fail, "Error"),
        3 => TableCell.ForStatus(StatusKind.Warn, "Warning"),
        _ when failedAudit => TableCell.ForStatus(StatusKind.Fail, "Audit failure"),
        _ => Muted(string.IsNullOrWhiteSpace(name) ? "Information" : name!)
    };

    /// <summary>The level as text, or the audit result of a security event.</summary>
    internal static string LevelName(EventReportRow row) => row.LevelValue switch {
        1 => "Critical",
        2 => "Error",
        3 => "Warning",
        _ when row.AuditSucceeded == false => "Audit failure",
        _ => string.IsNullOrWhiteSpace(row.Level) ? "Information" : OneLine(row.Level)
    };

    /// <summary>A field or enum name as words: "NewValue" reads "New value".</summary>
    internal static string Words(string name) {
        var words = new StringBuilder(name.Length + 8);
        for (int index = 0; index < name.Length; index++) {
            char letter = name[index];
            bool starts = index > 0 && char.IsUpper(letter) &&
                (char.IsLower(name[index - 1]) || index + 1 < name.Length && char.IsLower(name[index + 1]) && char.IsUpper(name[index - 1]));
            if (starts && words[words.Length - 1] != ' ') { words.Append(' '); }
            bool acronym = index + 1 < name.Length && char.IsUpper(name[index + 1]) || index > 0 && !starts;
            words.Append(starts && !acronym ? char.ToLowerInvariant(letter) : letter);
        }
        return words.ToString();
    }

    /// <summary>The first line that says something, without control characters that could move the cursor.</summary>
    internal static string OneLine(string? text) {
        return Literal(text, LongestValue);
    }

    private static string Literal(string? text, int limit) {
        if (string.IsNullOrWhiteSpace(text)) { return string.Empty; }
        var line = new StringBuilder(Math.Min(text!.Length, limit));
        bool gap = false;
        foreach (char letter in text) {
            if (char.IsWhiteSpace(letter) || char.IsControl(letter)) {
                if ((letter is '\r' or '\n') && line.Length > 0) { break; }
                gap = line.Length > 0;
                continue;
            }
            if (gap) { line.Append(' '); gap = false; }
            line.Append(letter);
            if (line.Length >= limit) { line.Append('…'); break; }
        }
        return line.ToString();
    }

    /// <summary>A text for the middle of a line. An abbreviation or a name such as WinRM keeps its letters.</summary>
    internal static string Lower(string text) => text.Length > 1 && char.IsUpper(text[1]) ? text : text.Length == 0 ? text : char.ToLowerInvariant(text[0]) + text.Substring(1);

    internal static string Number(long value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>A whole value for the view of one event: every line and every item.</summary>
    internal static string FullValue(object? value) => value switch {
        string text => string.Join("\n", Lines(text)).Trim(),
        IEnumerable items and not string => string.Join(", ", items.Cast<object?>().Select(FullValue)),
        _ => Value(value)
    };

    /// <summary>All text lines, complete, without empty ones and without control characters.</summary>
    internal static string[] Lines(string? text) => (text ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
        .Select(static line => (line.Length - line.TrimStart().Length > 0 ? "  " : string.Empty) + Literal(line, int.MaxValue))
        .Where(static line => line.Trim().Length > 0)
        .ToArray();

    private static bool Contains(string text, string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;
}

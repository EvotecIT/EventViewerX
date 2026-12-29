using System.Collections;
using System.Globalization;

namespace EventViewerX.Presentation;

/// <summary>Values as text, for both kinds of output.</summary>
internal static class ResultText {
    // The result of a command is not the place for a complete log.
    private const int RowLimit = 1000;
    private static readonly string[] Units = { "B", "KB", "MB", "GB", "TB", "PB" };

    internal static string Of(ResultColumn column, object item) {
        object? value = column.Read(item);
        return column.Kind switch {
            ResultKind.Size => value is long bytes ? Size(bytes) : string.Empty,
            ResultKind.Share => value is double share ? Percent(share) : string.Empty,
            _ => Value(value)
        };
    }

    internal static string Size(long bytes) {
        double scaled = Math.Abs((double)bytes);
        int unit = 0;
        while (scaled >= 1024 && unit < Units.Length - 1) {
            scaled /= 1024;
            unit++;
        }
        string format = unit == 0 || scaled >= 100 ? "#,0" : scaled >= 10 ? "0.#" : "0.##";
        return (bytes < 0 ? -scaled : scaled).ToString(format, CultureInfo.CurrentCulture) + " " + Units[unit];
    }

    internal static string Percent(double share) => Math.Round(share * 100).ToString("0", CultureInfo.InvariantCulture) + "%";

    /// <summary>Any other value on one line. A missing time or an empty list is an empty text.</summary>
    internal static string Value(object? value) => value switch {
        ResultState state => state.Text,
        DateTime time => time == DateTime.MinValue ? string.Empty : EventViewText.Time(time),
        DateTimeOffset moment => moment == DateTimeOffset.MinValue ? string.Empty : EventViewText.Time(moment.LocalDateTime),
        TimeSpan duration => Duration(duration),
        Guid id => id == Guid.Empty ? string.Empty : id.ToString(),
        int or long => ((IFormattable)value).ToString("N0", CultureInfo.CurrentCulture),
        IEnumerable items and not string => Names(items.Cast<object?>()),
        _ => EventViewText.Value(value)
    };

    /// <summary>The first names of a list, and how many follow.</summary>
    internal static string Names(IEnumerable<object?> items, int limit = 6) {
        string[] names = items.Select(static item => item switch {
                int number => number.ToString(CultureInfo.InvariantCulture),
                // The name that the -Type parameter takes.
                EventType type => type.ToString(),
                _ => EventViewText.Value(item)
            })
            .Where(static name => name.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return string.Join(", ", names.Take(limit)) + (names.Length > limit ? " and " + (names.Length - limit).ToString("N0", CultureInfo.CurrentCulture) + " more" : string.Empty);
    }

    internal static string Duration(TimeSpan duration) =>
        duration.TotalSeconds < 1 ? duration.TotalMilliseconds.ToString("0", CultureInfo.InvariantCulture) + " ms"
        : duration.TotalMinutes < 1 ? duration.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s"
        : duration.TotalHours < 1 ? $"{(int)duration.TotalMinutes} min {duration.Seconds} s"
        : duration.TotalDays < 1 ? $"{(int)duration.TotalHours} h {duration.Minutes} min"
        : $"{(int)duration.TotalDays} d {duration.Hours} h";

    /// <summary>The rows of a section, one line each.</summary>
    internal static string Of(ResultSection section, object item) {
        IReadOnlyList<object> rows = section.Read(item);
        if (rows.Count == 0) { return section.Empty ?? string.Empty; }
        string text = string.Join("\n", rows.Take(RowLimit).Select(static row => ResultViews.Find(row.GetType()) is ResultView view
            ? string.Join(" | ", view.Columns.Where(static column => !column.IsDetail).Select(column => Of(column, row)).Where(static text => text.Length > 0))
            : EventViewText.Value(row)));
        return rows.Count > RowLimit ? text + "\n... and " + EventViewText.Number(rows.Count - RowLimit) + " more" : text;
    }

    /// <summary>The text in characters that every console can write. A number keeps only its digits, as in the other properties.</summary>
    internal static string Plain(string text) => text.Replace("\u00A0", string.Empty).Replace("\u202F", string.Empty).Replace(" – ", " to ").Replace("…", "...").Replace(" · ", ", ").Replace("—", "-").Replace("→", "->");
}

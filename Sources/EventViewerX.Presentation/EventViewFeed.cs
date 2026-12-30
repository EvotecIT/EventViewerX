using ConsoleMonster.Styling;
using ConsoleMonster.Text;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

/// <summary>One line for an event of any type, so that events of different types fit in one list.</summary>
internal static class EventViewFeed {
    /// <summary>The event type, or the ID and provider of an event without a type.</summary>
    internal static string Name(EventReportSection layout, EventReportRow row) => layout.Kind != EventReportSectionKind.Generic ? layout.DisplayName
        : row.EventId.ToString(System.Globalization.CultureInfo.InvariantCulture) + "  " + EventViewText.Provider(row.Provider);

    /// <summary>The name, with a sign when the event reports a problem. Names without a sign start below the others.</summary>
    internal static TableCell NameCell(EventReportSection layout, EventReportRow row) => EventSummary.Weight(row) switch {
        EventWeight.Serious => TableCell.ForStatus(StatusKind.Fail, Name(layout, row)),
        EventWeight.Warning => TableCell.ForStatus(StatusKind.Warn, Name(layout, row)),
        _ => new TableCell("  " + Markup.Escape(EventViewText.OneLine(Name(layout, row))))
    };

    /// <summary>What was done, such as a member that was added or removed.</summary>
    internal static string Action(EventReportRow row) => EventViewValues.Text(row, "Action");

    /// <summary>What happened: the most telling values with their names, or the message.</summary>
    /// <param name="layout">Section that names the columns.</param>
    /// <param name="row">Event to describe.</param>
    /// <param name="action">Whether to say what was done. Without other actions the event type says it already.</param>
    internal static string Text(EventReportSection layout, EventReportRow row, bool action) {
        if (layout.Kind == EventReportSectionKind.Generic) { return EventConsoleViews.Description(row); }
        return string.Join(", ", EventConsoleViews.ColumnsOf(layout).Columns.Where(column => action || column.Name != "Action")
            .Select(column => (column.Heading, Text: EventViewValues.Text(row, column.Name)))
            .Where(static item => item.Text.Length > 0)
            .Select(static item => item.Heading switch { "From" => "from " + item.Text, "By" => "by " + item.Text, _ => item.Text }));
    }
}

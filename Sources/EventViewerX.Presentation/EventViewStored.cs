using ConsoleMonster.Layout;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

public static partial class EventConsoleViews {
    /// <summary>Builds the view of stored events, with one frame per event type like the events of a log.</summary>
    /// <param name="rows">Stored events.</param>
    /// <returns>The view.</returns>
    public static IWidget Stored(IReadOnlyList<EventReportRow> rows) {
        if (rows == null) { throw new ArgumentNullException(nameof(rows)); }
        EventReportSectionSchema[] schemas = rows.GroupBy(static row => row.Type, StringComparer.OrdinalIgnoreCase).Select(static type => Schema(type.Key, type)).ToArray();
        return Report(EventReportEngine.CreateStored(rows, schemas), ConsoleMonster.Frames.FrameHint.EveryRow);
    }

    /// <summary>Builds rows alone, for stored events of any type that are still arriving.</summary>
    /// <param name="rows">Stored events.</param>
    /// <returns>The table.</returns>
    public static Table StoredRows(IReadOnlyList<EventReportRow> rows) => GenericRows(Single(rows ?? throw new ArgumentNullException(nameof(rows))), computers: true);

    /// <summary>Rows don't carry the schema of the store. A type of its own keeps the fields that its rows have.</summary>
    private static EventReportSectionSchema Schema(string type, IEnumerable<EventReportRow> rows) {
        if (type.Equals("Generic", StringComparison.OrdinalIgnoreCase)) { return EventReportSectionSchema.CreateGeneric(); }
        EventReportSectionSchema schema = Enum.GetNames(typeof(EventType)).FirstOrDefault(name => name.Equals(type, StringComparison.OrdinalIgnoreCase)) is string known
            ? EventReportSectionSchema.FromType((EventType)Enum.Parse(typeof(EventType), known))
            : new EventReportSectionSchema { Name = type, DisplayName = EventViewText.Words(type), Kind = EventReportSectionKind.Custom };
        schema.Columns = schema.Columns.Concat(rows.SelectMany(static row => row.Values.Keys).Distinct(StringComparer.OrdinalIgnoreCase)
            .Except(schema.Columns.Select(static column => column.Name), StringComparer.OrdinalIgnoreCase)
            .Select(static name => new EventReportColumnSchema { Name = name, DisplayName = EventViewColumns.Heading(name) })).ToArray();
        return schema;
    }
}

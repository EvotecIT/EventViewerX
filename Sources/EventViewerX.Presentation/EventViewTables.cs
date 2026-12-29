using System.Globalization;
using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using ConsoleMonster.Styling;
using ConsoleMonster.Widgets;

namespace EventViewerX.Presentation;

public static partial class EventConsoleViews {
    /// <summary>Builds a table of counts and other measures.</summary>
    /// <param name="result">Aggregation to show.</param>
    /// <param name="more">Text after the number of rows that do not fit, such as how to get all of them.</param>
    /// <returns>The view.</returns>
    public static IWidget Measures(EventAggregationResult result, string? more = null) {
        if (result == null) { throw new ArgumentNullException(nameof(result)); }
        DashboardFrame frame = Ui.DashboardFrame("Measures").Fact(Count(result.InputRows, "event"));
        if (!result.IsComplete) { frame.State(HealthState.Warning, 1, "incomplete"); }
        string empty = result.InputRows == 0 ? "No events found."
            : result.AggregationComplete ? "No event has a value to group by."
            : "The rows were left out because the result is too large.";
        if (result.Rows.Count == 0) { return Notes(frame.Section("Result", content => content.Add(TextBlock.Plain(empty, ThemeToken.Muted))), new[] { result.Diagnostic }); }

        string[] groups = result.Rows[0].Group.Keys.ToArray();
        string[] measures = result.Rows[0].Measures.Keys.ToArray();
        bool buckets = result.Rows.Any(static row => row.BucketLabel != null);
        Table table = NewTable();
        if (buckets) { table.Column(new TableColumn("Period") { Priority = 100, MinWidth = 10 }); }
        foreach (string name in groups) { table.Column(new TableColumn(EventViewColumns.Heading(name)) { IsKey = true, Priority = 95, MinWidth = 10, MaxLines = 1 }); }
        foreach (string name in measures) { table.Column(new TableColumn(EventViewColumns.Heading(name)) { Priority = 90, MinWidth = 5, Alignment = HorizontalAlignment.Right }); }
        foreach (EventAggregationRow row in result.Rows.Take(RowLimit)) {
            var cells = new List<TableCell>();
            if (buckets) { cells.Add(EventViewText.Cell(row.BucketLabel)); }
            cells.AddRange(groups.Select(name => EventViewText.Cell(row.Group.TryGetValue(name, out object? value) ? value : null)));
            cells.AddRange(measures.Select(name => Measure(row.Measures.TryGetValue(name, out object? value) ? value : null)));
            table.Row(cells.ToArray());
        }
        return Notes(Rows(frame, "Result", table, result.Rows.Count - RowLimit, more), new[] { result.Diagnostic });
    }

    /// <summary>Builds a table of the accounts and services that still use RC4.</summary>
    /// <param name="report">Kerberos RC4 report to show.</param>
    /// <param name="more">Text after the number of rows that do not fit, such as how to get all of them.</param>
    /// <returns>The view.</returns>
    public static IWidget KerberosImpact(KerberosRc4ImpactReport report, string? more = null) {
        if (report == null) { throw new ArgumentNullException(nameof(report)); }
        DashboardFrame frame = Ui.DashboardFrame("Kerberos RC4").Fact(Count(report.EventsObserved, "event"));
        if (!report.SelectedWindowComplete) { frame.State(HealthState.Warning, 1, "incomplete"); }
        Table table = NewTable();
        table.Column(new TableColumn("Account") { IsKey = true, Priority = 95, MinWidth = 12, MaxLines = 1 });
        table.Column(new TableColumn("Service") { Priority = 90, MinWidth = 12, MaxLines = 2 });
        table.Column(new TableColumn("Impact") { Priority = 85, MinWidth = 10 });
        table.Column(new TableColumn("Issue") { Priority = 60, MinWidth = 16, Flexible = true, MaxLines = 2 });
        table.Column(new TableColumn("Events") { Priority = 80, MinWidth = 6, Alignment = HorizontalAlignment.Right });
        table.Column(new TableColumn("Latest") { Priority = 75, MinWidth = 19 });
        table.Column(new TableColumn("Domain controller") { Priority = 50, MinWidth = 17, MaxWidth = 32 });
        foreach (KerberosRc4ImpactGroup group in report.Groups.Take(RowLimit)) {
            table.Row(EventViewText.Cell(group.AccountName), EventViewText.Cell(group.ServiceName), new TableCell(EventViewText.Words(group.Impact.ToString())),
                new TableCell(EventViewText.Words(group.Issue.ToString())), new TableCell(group.EventCount.ToString("N0", CultureInfo.CurrentCulture)),
                new TableCell(EventViewText.Time(group.LatestEventUtc)), EventViewText.Cell(EventViewText.ShortName(group.DomainController)));
        }
        frame = report.Groups.Count == 0
            ? frame.Section("Result", static content => content.Add(TextBlock.Plain("No RC4 events found.", ThemeToken.Muted)))
            : Rows(frame, "Accounts and services", table, report.Groups.Count - RowLimit, more);
        // No events is not the same as no RC4, so the view says what it covers.
        Notes(frame, new[] { report.CoverageStatement }, "Coverage");
        return Notes(frame, new[] { report.CompletenessDiagnostic });
    }

    /// <summary>Builds the list of event types, by category.</summary>
    /// <param name="definitions">Event types to list.</param>
    /// <returns>The view.</returns>
    public static IWidget Types(IReadOnlyCollection<EventTypeDefinition> definitions) {
        if (definitions == null) { throw new ArgumentNullException(nameof(definitions)); }
        DashboardFrame frame = Ui.DashboardFrame("Event types").Fact(Count(definitions.Count, "type"));
        foreach (IGrouping<string, EventTypeDefinition> category in definitions.GroupBy(static item => EventViewText.Words(item.Category.ToString())).OrderBy(static group => group.Key, StringComparer.OrdinalIgnoreCase)) {
            Table table = NewTable();
            table.Column(new TableColumn("Type") { IsKey = true, Priority = 100, MinWidth = 38 });
            table.Column(new TableColumn("Shows") { Priority = 80, MinWidth = 24, Flexible = true, MaxLines = 1 });
            table.Column(new TableColumn("Log") { Priority = 60, MinWidth = 10, MaxWidth = 34, MaxLines = 1 });
            table.Column(new TableColumn("Event IDs") { Priority = 70, MinWidth = 9, MaxWidth = 26, MaxLines = 1 });
            foreach (EventTypeDefinition item in category.OrderBy(static item => item.Name, StringComparer.OrdinalIgnoreCase)) {
                table.Row(new TableCell(item.Name),
                    item.UnavailableReason == null ? EventViewText.Cell(item.DisplayName) : TableCell.ForStatus(StatusKind.Warn, "Not available: " + EventViewText.OneLine(item.UnavailableReason)),
                    EventViewText.Cell(string.Join(", ", item.Sources.Select(static source => EventViewText.Provider(source.LogName)).Distinct(StringComparer.OrdinalIgnoreCase))),
                    EventViewText.Cell(string.Join(", ", item.Sources.SelectMany(static source => source.EventIds).Distinct())));
            }
            frame.Section(category.Key, content => content.Add(table), static part => part.FullWidth = true);
        }
        return frame;
    }

    /// <summary>Builds one event type or custom definition with the fields that can be filtered and grouped.</summary>
    /// <param name="name">Name used in commands.</param>
    /// <param name="displayName">Readable name.</param>
    /// <param name="description">What the type shows.</param>
    /// <param name="unavailableReason">Why the type cannot be read, or null.</param>
    /// <param name="sources">Logs with their event IDs and providers.</param>
    /// <param name="fields">Fields of the type.</param>
    /// <param name="hint">How to get more about the fields.</param>
    /// <returns>The view.</returns>
    public static IWidget Type(string name, string displayName, string? description, string? unavailableReason,
        IEnumerable<(string LogName, IReadOnlyList<int> EventIds, IReadOnlyList<string> ProviderNames)> sources, IReadOnlyList<EventPredicateField> fields,
        string hint = "Use --json for the operators and aliases of each field.") {
        if (sources == null) { throw new ArgumentNullException(nameof(sources)); }
        if (fields == null) { throw new ArgumentNullException(nameof(fields)); }
        DashboardFrame frame = Ui.DashboardFrame(name).Fact(EventViewText.OneLine(displayName)).Fact(Count(fields.Count, "field"));
        if (unavailableReason != null) { frame.State(HealthState.Warning, 1, "not available"); }
        var about = new KeyValueList();
        // The description of an unavailable type repeats the reason.
        if (unavailableReason == null) { Add(about, "About", description); }
        Add(about, "Not available", unavailableReason);
        foreach ((string LogName, IReadOnlyList<int> EventIds, IReadOnlyList<string> ProviderNames) source in sources) {
            string ids = string.Join(", ", source.EventIds);
            string providers = string.Join(", ", source.ProviderNames);
            Add(about, source.LogName, (ids.Length == 0 ? "all events" : ids) + (providers.Length == 0 ? string.Empty : " from " + providers));
        }
        frame.Section("Source", content => content.Add(about), static part => part.FullWidth = true);
        Table table = NewTable();
        table.Column(new TableColumn("Field") { IsKey = true, Priority = 100, MinWidth = 20 });
        table.Column(new TableColumn("Type") { Priority = 80, MinWidth = 8 });
        table.Column(new TableColumn("Description") { Priority = 70, MinWidth = 20, Flexible = true, MaxLines = 1 });
        foreach (EventPredicateField field in fields) {
            Type type = Nullable.GetUnderlyingType(field.Definition.ValueType) ?? field.Definition.ValueType;
            table.Row(EventViewText.Cell(field.Name), new TableCell(EventViewText.Words(type.IsGenericType ? "List" : type.Name)), EventViewText.Cell(field.Definition.Description));
        }
        return frame.Section("Fields", content => {
            content.Add(table);
            content.Add(TextBlock.Plain(hint, ThemeToken.Muted));
        }, static part => part.FullWidth = true);
    }

    /// <summary>Builds one event type or custom definition for a PowerShell session.</summary>
    /// <param name="definition">An <see cref="EventTypeDefinition"/> or <see cref="EventDefinition"/>.</param>
    /// <returns>The view.</returns>
    public static IWidget Type(object definition) => definition switch {
        EventTypeDefinition type => Type(type.Name, type.DisplayName, type.Description, type.UnavailableReason,
            type.Sources.Select(static source => (source.LogName, source.EventIds, source.ProviderNames)), EventPredicateBuilder.ForType(type.Type).Fields,
            $"Use the fields in a filter: Get-EVXEvent -Type {type.Name} -Where {{ $_.Field -eq 'value' }}"),
        EventDefinition custom => Type(custom.Name, custom.DisplayName, custom.Description, null,
            custom.Sources.Select(static source => (source.LogName, source.EventIds, source.ProviderNames)), EventPredicateBuilder.ForDefinition(custom).Fields,
            "Use the fields in a filter: Get-EVXEvent -Definition <definition> -Where { $_.Field -eq 'value' }"),
        _ => throw new ArgumentException("Expected an event type or a custom definition.", nameof(definition))
    };

    private static DashboardFrame Rows(DashboardFrame frame, string title, Table table, int left, string? more) => frame.Section(title, content => {
        content.Add(table);
        if (left > 0) { content.Add(More(left, more)); }
    }, static part => part.FullWidth = true);

    private static TextBlock More(int count, string? more) => TextBlock.Plain(
        "+" + count.ToString("N0", CultureInfo.CurrentCulture) + " more" + (more == null ? string.Empty : ", " + more), ThemeToken.Muted);

    internal static DashboardFrame Notes(DashboardFrame frame, IEnumerable<string?> notes, string title = "Incomplete because") {
        string[] lines = notes.Select(static note => EventViewText.OneLine(note ?? string.Empty)).Where(static note => note.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        return lines.Length == 0 ? frame : frame.Section(title, content => {
            foreach (string line in lines.Take(10)) { content.Add(TextBlock.Plain(line)); }
            if (lines.Length > 10) { content.Add(More(lines.Length - 10, null)); }
        }, static part => part.FullWidth = true);
    }

    /// <summary>Says what a detection run did not read. Coverage that was never stated is no known gap.</summary>
    public static IEnumerable<string> Gaps(EventDetectionCoverage coverage) {
        foreach (string failure in coverage.Failures) {
            if (failure != EventDetectionCoverage.UndeclaredDiagnostic) { yield return failure; }
        }
        if (coverage.MissingTargets.Count > 0) { yield return "Not read: " + Some(coverage.MissingTargets); }
        if (coverage.MissingChannels.Count > 0) { yield return "The rules need logs that were not read: " + Some(coverage.MissingChannels); }
        if (coverage.MissingProviders.Count > 0) { yield return "The rules need providers that were not read: " + Some(coverage.MissingProviders); }
        if (coverage.MissingEventIds.Count > 0) { yield return "The rules need event IDs that were not read: " + Some(coverage.MissingEventIds); }
        if (coverage.MissingEventTypes.Count > 0) { yield return "The rules need event types that were not read: " + Some(coverage.MissingEventTypes); }
    }

    private static string Some<T>(IReadOnlyList<T> items) => string.Join(", ", items.Take(6)) +
        (items.Count > 6 ? " and " + (items.Count - 6).ToString("N0", CultureInfo.CurrentCulture) + " more" : string.Empty);

    private static string Count(long value, string noun) => value.ToString("N0", CultureInfo.CurrentCulture) + " " + noun + (value == 1 ? string.Empty : "s");

    private static TableCell Measure(object? value) => new(value switch {
        long number => number.ToString("N0", CultureInfo.CurrentCulture),
        int number => number.ToString("N0", CultureInfo.CurrentCulture),
        double number => number.ToString("N2", CultureInfo.CurrentCulture),
        _ => EventViewText.OneLine(EventViewText.Value(value))
    });
}

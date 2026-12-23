using System.Globalization;
using OfficeIMO;
using OfficeIMO.Data;
using OfficeIMO.Excel;
using OfficeIMO.Excel.Reports;

namespace EventViewerX.Reporting;

/// <summary>Renders a polished OfficeIMO.Excel workbook from an event report snapshot.</summary>
public static class EventReportExcelRenderer {
    private static readonly IReadOnlyDictionary<string, double> WrappedColumnWidths =
        new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) {
            ["Action"] = 42,
            ["Object Affected"] = 34,
            ["Account Name"] = 36,
            ["Service Name"] = 28,
            ["Privileges"] = 34,
            ["Privileges Translated"] = 40,
            ["Attribute Value"] = 42,
            ["Details"] = 46,
            ["Message"] = 56
        };

    /// <summary>Writes Summary, Events, and Coverage worksheets without re-querying event sources.</summary>
    public static string Save(EventReport report, string path) {
        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("Output path cannot be empty.", nameof(path));
        }
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory!);
        }
        using var document = EventReportExcelStyle.CreateDocument(fullPath);
        document.Properties.Title = report.Title;
        document.Properties.Author = "EventViewerX";
        document.Properties.Keywords = "windows,event log,security,report";
        document.ApplicationProperties.Company = "Evotec";
        document.ApplicationProperties.ApplicationName = "EventViewerX.Reporting";

        DateTime? firstEvent = report.Rows.Count == 0 ? null : report.Rows.Min(static row => row.TimeCreated);
        DateTime? lastEvent = report.Rows.Count == 0 ? null : report.Rows.Max(static row => row.TimeCreated);

        var summary = document.AddSheet("Summary").Report(EventReportExcelStyle.CreateReportOptions());
        summary.Title(report.Title, $"Generated {report.GeneratedAt:u}")
            .KpiRow(new (string, object?)[] {
                ("Events", report.Rows.Count),
                ("Sources", report.Coverage.Count),
                ("Failures", report.Coverage.Count(static item => !item.Succeeded)),
                ("Query Seconds", Math.Round(report.QueryDuration.TotalSeconds, 3)),
                ("Candidates", report.EventsScanned),
                ("Limit Reached", report.ScanLimitReached ? "Yes" : "No")
            }, perRow: 3)
            .Section("Report scope")
            .PropertiesGrid(new (string, object?)[] {
                ("First event", firstEvent?.ToString("u") ?? "No matching events"),
                ("Last event", lastEvent?.ToString("u") ?? "No matching events"),
                ("Healthy sources", report.Coverage.Count(static item => item.Succeeded)),
                ("Failed sources", report.Coverage.Count(static item => !item.Succeeded)),
                ("Completeness detail", report.CompletenessDiagnostic ?? "No truncation detected")
            }, columns: 2);
        List<Dictionary<string, object?>> typeRows = report.Sections
                .OrderByDescending(static section => section.Rows.Count)
                .ThenBy(static section => section.DisplayName, StringComparer.OrdinalIgnoreCase)
                .Take(10)
                .Select(static section => new Dictionary<string, object?> {
                    ["Type"] = section.DisplayName,
                    ["Events"] = section.Rows.Count
                })
                .ToList();
        ExcelTable types = summary.AddTable(typeRows, "Top event types",
            configure: options => {
                options.HeaderCase = HeaderCase.Title;
                options.Columns = new[] { "Type", "Events" };
            },
            style: ExcelTableStyle.TableStyleLight9,
            visuals: visuals => {
                visuals.NumericColumnFormats["Events"] = "#,##0";
                visuals.DataBars["Events"] = OfficeColor.Parse("#2563EB");
            });
        summary.ApplyColumnSizing(types.Range, options => {
            options.WidthByHeader["Type"] = ExcelColumnWidth.Characters(32);
            options.WidthByHeader["Events"] = ExcelColumnWidth.Characters(24);
        });
        summary.Sheet.ColumnWidth(3, ExcelColumnWidth.Characters(20));
        summary.Sheet.ColumnWidth(4, ExcelColumnWidth.Characters(24));
        if (typeRows.Count > 0) {
            summary.Sheet.AddDashboardChart(new ExcelDashboardChartOptions {
                Preset = ExcelDashboardChartPreset.TopItems,
                Range = types.Range,
                Row = 10,
                Column = 6,
                Title = "Most frequent event types",
                Width = OfficeLength.Pixels(600),
                Height = OfficeLength.Pixels(330)
            })
                .HideLegend()
                .TitleTextStyle(fontSize: OfficeLength.Points(12), bold: true, color: OfficeColor.Parse("#1F2937"))
                .CategoryAxisLabelTextStyle(fontSize: OfficeLength.Points(8), color: OfficeColor.Parse("#374151"))
                .ValueAxisGridlines(showMajor: true, showMinor: false, lineColor: OfficeColor.Parse("#E5E7EB"), lineWidth: OfficeLength.Points(0.5))
                .ValueAxisNumberFormat("#,##0", sourceLinked: false);
        }
        summary.PrintDefaults(showGridlines: false).Finish(autoFitColumns: false);

        AddEventSheets(document, report);

        var coverage = document.AddSheet("Coverage").Report(EventReportExcelStyle.CreateReportOptions());
        coverage.Title("Coverage", "Queried source matrix and isolated failures");
        ExcelTable coverageTable = coverage.AddTable(report.Coverage, "Coverage",
            configure: options => {
                options.HeaderCase = HeaderCase.Title;
                options.Columns = new[] { "Succeeded", "Status", "MachineName", "LogName", "Detail" };
            },
            style: ExcelTableStyle.TableStyleLight9,
            visuals: visuals => {
                visuals.TextBackgrounds["Status"] = new Dictionary<string, OfficeColor>(StringComparer.OrdinalIgnoreCase) {
                    ["Succeeded"] = OfficeColor.Parse("#DCFCE7"),
                    ["Supplied"] = OfficeColor.Parse("#DBEAFE"),
                    ["AccessDenied"] = OfficeColor.Parse("#FEE2E2"),
                    ["Timeout"] = OfficeColor.Parse("#FEF3C7"),
                    ["HostUnavailable"] = OfficeColor.Parse("#FEE2E2"),
                    ["EventLogError"] = OfficeColor.Parse("#FEE2E2")
                };
                visuals.BoldByText["Status"] = new HashSet<string>(new[] {
                    "AccessDenied", "Timeout", "HostUnavailable", "EventLogError"
                }, StringComparer.OrdinalIgnoreCase);
            });
        coverage.ApplyColumnSizing(coverageTable.Range, options => {
            options.WidthByHeader["Succeeded"] = ExcelColumnWidth.Characters(12);
            options.WidthByHeader["Status"] = ExcelColumnWidth.Characters(18);
            options.WidthByHeader["Machine Name"] = ExcelColumnWidth.Characters(24);
            options.WidthByHeader["Log Name"] = ExcelColumnWidth.Characters(42);
            options.WidthByHeader["Detail"] = ExcelColumnWidth.Characters(60);
            options.WrapHeaders.UnionWith(new[] { "Log Name", "Detail" });
        }).PrintDefaults(showGridlines: false, fitToWidth: 1).Finish(autoFitColumns: false);
        document.Save();
        return fullPath;
    }

    private static void AddEventSheets(ExcelDocument document, EventReport report) {
        var sheetNames = new HashSet<string>(new[] { "Summary", "Coverage", "Event Provenance" },
            StringComparer.OrdinalIgnoreCase);
        for (int index = 0; index < report.Sections.Count; index++) {
            EventReportSection section = report.Sections[index];
            string preferredName = section.Kind == EventReportSectionKind.Generic && report.Sections.Count == 1
                ? "Events"
                : section.DisplayName;
            string sheetName = CreateWorksheetName(preferredName, sheetNames);
            var events = document.AddSheet(sheetName).Report(EventReportExcelStyle.CreateReportOptions());
            string subtitle = string.IsNullOrWhiteSpace(section.Description)
                ? $"{section.Rows.Count:N0} matching events"
                : section.Description;
            events.Title(section.DisplayName, subtitle);
            EventReportPresentationSection presentation = EventReportPresentationProjection.Create(section);
            List<Dictionary<string, object?>> eventRows = presentation.Rows
                .Select(row => presentation.Columns.ToDictionary(
                    static column => column.DisplayName,
                    column => row.TryGetValue(column.Name, out object? value) ? value : null,
                    StringComparer.OrdinalIgnoreCase))
                .ToList();
            string[] eventColumns = presentation.Columns.Select(static column => column.DisplayName).ToArray();
            string tableTitle = section.Kind == EventReportSectionKind.Generic
                ? "Events"
                : $"{section.DisplayName} events";
            ExcelTable eventsTable = events.AddTable(eventRows, tableTitle,
                configure: options => {
                    options.HeaderCase = HeaderCase.Raw;
                    options.NullPolicy = NullPolicy.EmptyString;
                    options.Columns = eventColumns;
                    options.MaxCells = GetCellCount(eventRows, eventColumns);
                },
                style: ExcelTableStyle.TableStyleLight9,
                visuals: visuals => {
                    foreach (EventReportColumn column in section.Columns.Where(static column =>
                                 column.ValueType == typeof(DateTime) || column.ValueType == typeof(DateTime?) ||
                                 column.ValueType == typeof(DateTimeOffset) || column.ValueType == typeof(DateTimeOffset?))) {
                        EventReportPresentationColumn? presentationColumn = presentation.Columns.FirstOrDefault(candidate =>
                            string.Equals(candidate.Name, column.Name, StringComparison.OrdinalIgnoreCase));
                        if (presentationColumn != null) {
                            visuals.NumericColumnFormats[presentationColumn.DisplayName] = "yyyy-mm-dd hh:mm:ss";
                        }
                    }
                    visuals.NumericColumnFormats["Event ID"] = "0";
                    visuals.NumericColumnFormats["Record ID"] = "0";
                    visuals.AutoFormatDynamicCollections = false;
                    visuals.TextBackgrounds["Level"] = new Dictionary<string, OfficeColor>(StringComparer.OrdinalIgnoreCase) {
                        ["Critical"] = OfficeColor.Parse("#FECACA"),
                        ["Error"] = OfficeColor.Parse("#FEE2E2"),
                        ["Warning"] = OfficeColor.Parse("#FEF3C7"),
                        ["Information"] = OfficeColor.Parse("#DBEAFE"),
                        ["Verbose"] = OfficeColor.Parse("#EDE9FE")
                    };
                    visuals.BoldByText["Level"] = new HashSet<string>(new[] { "Critical", "Error" }, StringComparer.OrdinalIgnoreCase);
                });
            events.ApplyColumnSizing(eventsTable.Range, options => ConfigureEventColumnSizing(options, eventColumns));
            (int headerRow, int lastRow) = GetRowBounds(eventsTable.Range);
            ApplyWrappedColumns(events.Sheet, eventColumns, headerRow, lastRow);
            for (int row = headerRow + 1; row <= lastRow; row++) {
                events.Sheet.RowHeight(row, OfficeLength.Points(
                    EstimateRowHeight(eventRows[row - headerRow - 1], eventColumns)));
            }
            events.PrintDefaults(showGridlines: false, fitToWidth: 1).Finish(autoFitColumns: false);
        }

        if (report.Sections.Any(static section => section.Kind != EventReportSectionKind.Generic)) {
            AddProvenanceSheet(document, report);
        }
    }

    private static void AddProvenanceSheet(ExcelDocument document, EventReport report) {
        var provenance = document.AddSheet("Event Provenance").Report(EventReportExcelStyle.CreateReportOptions());
        provenance.Title("Event provenance", "Technical Windows Event Log context for every typed report row");
        List<Dictionary<string, object?>> rows = EventReportTableProjection.ProjectProvenance(report.Rows);
        string[] columns = {
            "Time Created", "Type", "Event ID", "Level", "Source Computer", "Source Log",
            "Provider", "Record ID", "Message", "Raw Values", "Container Log", "Collector Computer"
        };
        ExcelTable table = provenance.AddTable(rows, "Event provenance",
            configure: options => {
                options.HeaderCase = HeaderCase.Raw;
                options.NullPolicy = NullPolicy.EmptyString;
                options.Columns = columns;
                options.MaxCells = GetCellCount(rows, columns);
            },
            style: ExcelTableStyle.TableStyleLight9,
            visuals: visuals => {
                visuals.NumericColumnFormats["Time Created"] = "yyyy-mm-dd hh:mm:ss";
                visuals.NumericColumnFormats["Event ID"] = "0";
                visuals.NumericColumnFormats["Record ID"] = "0";
                visuals.AutoFormatDynamicCollections = false;
            });
        provenance.ApplyColumnSizing(table.Range, options => ConfigureEventColumnSizing(options, columns));
        (int headerRow, int lastRow) = GetRowBounds(table.Range);
        ApplyWrappedColumns(provenance.Sheet, columns, headerRow, lastRow);
        for (int row = headerRow + 1; row <= lastRow; row++) {
            provenance.Sheet.RowHeight(row, OfficeLength.Points(
                EstimateRowHeight(rows[row - headerRow - 1], columns)));
        }
        provenance.PrintDefaults(showGridlines: false, fitToWidth: 1).Finish(autoFitColumns: false);
    }

    private static void ConfigureEventColumnSizing(ExcelColumnSizingOptions options, IEnumerable<string> columns) {
        options.MediumWidth = ExcelColumnWidth.Characters(20);
        options.WidthByHeader["Time Created"] = ExcelColumnWidth.Characters(20);
        options.WidthByHeader["When"] = ExcelColumnWidth.Characters(20);
        options.WidthByHeader["Event ID"] = ExcelColumnWidth.Characters(10);
        options.WidthByHeader["Level"] = ExcelColumnWidth.Characters(13);
        options.WidthByHeader["Computer"] = ExcelColumnWidth.Characters(24);
        options.WidthByHeader["Source Computer"] = ExcelColumnWidth.Characters(24);
        options.WidthByHeader["Source Log"] = ExcelColumnWidth.Characters(24);
        options.WidthByHeader["Provider"] = ExcelColumnWidth.Characters(28);
        options.WidthByHeader["Record ID"] = ExcelColumnWidth.Characters(13);
        options.WidthByHeader["Who"] = ExcelColumnWidth.Characters(24);
        options.WidthByHeader["Action"] = ExcelColumnWidth.Characters(42);
        options.WidthByHeader["Object Affected"] = ExcelColumnWidth.Characters(34);
        options.WidthByHeader["IP Address"] = ExcelColumnWidth.Characters(22);
        options.WidthByHeader["IP Port"] = ExcelColumnWidth.Characters(12);
        options.WidthByHeader["Account Name"] = ExcelColumnWidth.Characters(36);
        options.WidthByHeader["Service Name"] = ExcelColumnWidth.Characters(28);
        options.WidthByHeader["Privileges"] = ExcelColumnWidth.Characters(34);
        options.WidthByHeader["Privileges Translated"] = ExcelColumnWidth.Characters(40);
        options.WidthByHeader["Encryption Type"] = ExcelColumnWidth.Characters(28);
        options.WidthByHeader["Attribute Value"] = ExcelColumnWidth.Characters(42);
        options.WidthByHeader["Details"] = ExcelColumnWidth.Characters(46);
        options.WidthByHeader["Message"] = ExcelColumnWidth.Characters(56);
        options.WidthByHeader["Container Log"] = ExcelColumnWidth.Characters(38);
        options.WidthByHeader["Collector Computer"] = ExcelColumnWidth.Characters(28);
        foreach (string column in columns.Where(static column => column.Length > 18)) {
            options.WrapHeaders.Add(column);
        }
    }

    private static void ApplyWrappedColumns(
        ExcelSheet sheet,
        IReadOnlyList<string> columns,
        int headerRow,
        int lastRow) {

        for (int index = 0; index < columns.Count; index++) {
            if (!WrappedColumnWidths.TryGetValue(columns[index], out double width)) {
                continue;
            }
            sheet.Range(headerRow + 1, index + 1, lastRow, index + 1).WrapText();
            sheet.ColumnWidth(index + 1, ExcelColumnWidth.Characters(width));
        }
    }

    private static double EstimateRowHeight(
        IReadOnlyDictionary<string, object?> row,
        IReadOnlyList<string> columns) {

        int maximumLines = 1;
        foreach (string column in columns) {
            if (!WrappedColumnWidths.TryGetValue(column, out double width) ||
                !row.TryGetValue(column, out object? value) || value == null) {
                continue;
            }
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            int charactersPerLine = Math.Max(12, (int)Math.Floor(width * 1.25));
            int lines = text.Split(new[] { "\r\n", "\r", "\n" }, StringSplitOptions.None)
                .Sum(part => Math.Max(1, (int)Math.Ceiling((double)part.Length / charactersPerLine)));
            maximumLines = Math.Max(maximumLines, lines);
        }
        return Math.Min(180, Math.Max(24, maximumLines * 15 + 6));
    }

    private static string CreateWorksheetName(string value, ISet<string> used) {
        char[] invalid = { '[', ']', ':', '*', '?', '/', '\\' };
        string cleaned = new(value.Select(character => invalid.Contains(character) ? ' ' : character).ToArray());
        cleaned = string.Join(" ", cleaned.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
        if (string.IsNullOrWhiteSpace(cleaned)) {
            cleaned = "Events";
        }
        string baseName = cleaned.Length <= 31 ? cleaned : cleaned.Substring(0, 31).TrimEnd();
        string candidate = baseName;
        int suffix = 2;
        while (!used.Add(candidate)) {
            string marker = $" {suffix++}";
            int maximumBase = 31 - marker.Length;
            candidate = (baseName.Length <= maximumBase ? baseName : baseName.Substring(0, maximumBase).TrimEnd()) + marker;
        }
        return candidate;
    }

    // The report already holds every row, so OfficeIMO's one-million-cell default would only reject large reports.
    internal static long GetCellCount(
        IReadOnlyCollection<Dictionary<string, object?>> rows,
        IReadOnlyCollection<string> columns) => (rows.Count + 1L) * Math.Max(1, columns.Count);

    private static (int HeaderRow, int LastRow) GetRowBounds(string? range) {
        string[] cells = (range ?? string.Empty).Split(':');
        if (cells.Length != 2 || !TryGetRow(cells[0], out int first) || !TryGetRow(cells[1], out int last)) {
            throw new InvalidDataException($"OfficeIMO returned an invalid table range '{range}'.");
        }
        return (first, last);
    }

    private static bool TryGetRow(string cell, out int row) {
        row = 0;
        int index = 0;
        while (index < cell.Length && !char.IsDigit(cell[index])) {
            index++;
        }
        return index < cell.Length && int.TryParse(cell.Substring(index), out row);
    }
}

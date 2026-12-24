using System.Globalization;
using OfficeIMO;
using OfficeIMO.Data;
using OfficeIMO.Excel;
using OfficeIMO.Excel.Reports;

namespace EventViewerX.Reporting;

/// <summary>Renders aggregation rows and an embedded trend chart through OfficeIMO.Excel.</summary>
public static class EventAggregationExcelRenderer {
    /// <summary>Saves an aggregation workbook with completeness metadata, rows, and a chart for numeric measures.</summary>
    public static string Save(EventAggregationResult result, string path, string? title = null) {
        if (result == null) {
            throw new ArgumentNullException(nameof(result));
        }
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("Output path cannot be empty.", nameof(path));
        }
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory!);
        }
        string reportTitle = string.IsNullOrWhiteSpace(title) ? "EventViewerX aggregation" : title!;
        using var document = EventReportWorkbook.Create(fullPath);
        document.Properties.Title = reportTitle;
        document.Properties.Author = "EventViewerX";
        document.Properties.Keywords = "windows,event log,aggregation,trend";
        document.ApplicationProperties.Company = "Evotec";
        document.ApplicationProperties.ApplicationName = "EventViewerX.Reporting";
        var sheet = EventReportWorkbook.AddReportSheet(document, "Aggregation");
        sheet.Title(reportTitle, result.Diagnostic ?? $"{result.ExecutionMode} over {result.InputRows:N0} source rows")
            .KpiRow(new (string, object?)[] {
                ("Groups", result.Rows.Count),
                ("Source rows", result.InputRows),
                ("Input", result.InputCompleteness.ToString()),
                ("Aggregation", result.AggregationComplete ? "Complete" : "Incomplete"),
                ("Execution", result.ExecutionMode.ToString())
            }, perRow: 3);

        var usedColumnNames = new HashSet<string>(
            new[] { "Bucket", "Bucket Start UTC", "Bucket End UTC" },
            StringComparer.OrdinalIgnoreCase);
        KeyValuePair<string, string>[] groupColumns = result.Definition.GroupBy
            .Select(field => new KeyValuePair<string, string>(
                field,
                CreateUniqueColumnName(field, "Group", usedColumnNames)))
            .ToArray();
        (EventAggregationMeasure Measure, string Name)[] measureColumns = result.Definition.Measures
            .Select(measure => (
                measure,
                CreateUniqueColumnName(measure.OutputName!, "Measure", usedColumnNames)))
            .ToArray();

        List<Dictionary<string, object?>> rows = result.Rows.Select(row => {
            var item = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) {
                ["Bucket"] = row.BucketLabel ?? "All events",
                ["Bucket Start UTC"] = row.BucketStartUtc,
                ["Bucket End UTC"] = row.BucketEndUtc
            };
            foreach (KeyValuePair<string, string> binding in groupColumns) {
                item[binding.Value] = row.Group[binding.Key];
            }
            foreach ((EventAggregationMeasure measure, string name) in measureColumns) {
                item[name] = row.Measures[measure.OutputName!];
            }
            return item;
        }).ToList();
        string[] columns = new[] { "Bucket", "Bucket Start UTC", "Bucket End UTC" }
            .Concat(groupColumns.Select(static binding => binding.Value))
            .Concat(measureColumns.Select(static binding => binding.Name))
            .ToArray();
        ExcelTable table = sheet.AddTable(rows, "Aggregation rows", configure: options => {
            options.HeaderCase = HeaderCase.Raw;
            options.NullPolicy = NullPolicy.EmptyString;
            options.Columns = columns;
            options.MaxCells = EventReportExcelRenderer.GetCellCount(rows, columns);
        }, style: ExcelTableStyle.TableStyleLight9, visuals: visuals => {
            visuals.NumericColumnFormats["Bucket Start UTC"] = "yyyy-mm-dd hh:mm:ss";
            visuals.NumericColumnFormats["Bucket End UTC"] = "yyyy-mm-dd hh:mm:ss";
            foreach ((EventAggregationMeasure measure, string name) in measureColumns) {
                visuals.NumericColumnFormats[name] = measure.Operation == EventAggregationOperation.Rate
                    ? "0.0000"
                    : measure.Operation is EventAggregationOperation.Count or EventAggregationOperation.DistinctCount
                        ? "#,##0"
                        : "yyyy-mm-dd hh:mm:ss";
            }
        });
        sheet.ApplyColumnSizing(table.Range, options => {
            options.WidthByHeader["Bucket"] = ExcelColumnWidth.Characters(25);
            options.WidthByHeader["Bucket Start UTC"] = ExcelColumnWidth.Characters(21);
            options.WidthByHeader["Bucket End UTC"] = ExcelColumnWidth.Characters(21);
        });

        EventAggregationChartData? chart = EventAggregationChartProjection.Create(result);
        if (chart != null) {
            var usedChartColumns = new HashSet<string>(new[] { "Bucket" }, StringComparer.OrdinalIgnoreCase);
            KeyValuePair<EventAggregationChartSeries, string>[] chartColumns = chart.Series
                .Select(series => new KeyValuePair<EventAggregationChartSeries, string>(
                    series,
                    CreateUniqueColumnName(series.Name, "Series", usedChartColumns)))
                .ToArray();
            var chartRows = chart.Categories.Select((category, index) => {
                var item = new Dictionary<string, object?> { ["Bucket"] = category };
                foreach (KeyValuePair<EventAggregationChartSeries, string> binding in chartColumns) {
                    item[binding.Value] = binding.Key.Points[index];
                }
                return item;
            }).ToList();
            string[] chartColumnNames = new[] { "Bucket" }.Concat(chartColumns.Select(static binding => binding.Value)).ToArray();
            ExcelTable chartTable = sheet.AddTable(chartRows, "Chart data", configure: options => {
                options.HeaderCase = HeaderCase.Raw;
                options.Columns = chartColumnNames;
                options.MaxCells = EventReportExcelRenderer.GetCellCount(chartRows, chartColumnNames);
            }, style: ExcelTableStyle.TableStyleLight9);
            sheet.Sheet.AddDashboardChart(new ExcelDashboardChartOptions {
                Preset = ExcelDashboardChartPreset.Trend,
                Range = chartTable.Range,
                Row = 10,
                Column = Math.Max(6, columns.Length + 2),
                Title = chart.Measure + " trend" + (chart.HiddenSeries > 0 ? " (largest groups)" : string.Empty),
                Width = OfficeLength.Pixels(700),
                Height = OfficeLength.Pixels(360)
            })
                .CategoryAxisLabelRotation(-35)
                .ValueAxisGridlines(showMajor: true, showMinor: false, lineColor: OfficeColor.Parse("#E5E7EB"), lineWidth: OfficeLength.Points(0.5));
        }
        sheet.PrintDefaults(showGridlines: false, fitToWidth: 1).Finish(autoFitColumns: false);
        document.Save();
        return fullPath;
    }

    private static string CreateUniqueColumnName(
        string requested,
        string prefix,
        ISet<string> usedNames) {

        if (usedNames.Add(requested)) {
            return requested;
        }
        string root = prefix + "." + requested;
        string candidate = root;
        int suffix = 2;
        while (!usedNames.Add(candidate)) {
            candidate = root + "." + suffix.ToString(CultureInfo.InvariantCulture);
            suffix++;
        }
        return candidate;
    }
}

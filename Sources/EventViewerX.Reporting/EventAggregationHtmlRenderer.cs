using System.Globalization;
using ChartForgeX;
using ChartForgeX.Core;
using ChartForgeX.Primitives;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;
using ThemeMode = HtmlForgeX.ThemeMode;
using Tone = HtmlForgeX.Tone;

namespace EventViewerX.Reporting;

/// <summary>Renders event counts and other measures as one HTML file with a trend and a filterable table.</summary>
public static class EventAggregationHtmlRenderer {
    /// <summary>Renders a self-contained aggregation report.</summary>
    public static string Render(EventAggregationResult result, string? title = null) => Build(result, title).ToHtml();

    /// <summary>Saves a self-contained aggregation report.</summary>
    public static string Save(EventAggregationResult result, string path, string? title = null) {
        if (string.IsNullOrWhiteSpace(path)) {
            throw new ArgumentException("Output path cannot be empty.", nameof(path));
        }
        string fullPath = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath) ?? ".");
        Build(result, title).Save(fullPath);
        return fullPath;
    }

    internal static ReportPackage Build(EventAggregationResult result, string? title) {
        if (result == null) {
            throw new ArgumentNullException(nameof(result));
        }
        var package = new ReportPackage(string.IsNullOrWhiteSpace(title) ? "EventViewerX aggregation" : title!) {
            Navigation = NavigationLayout.None,
            Theme = new Theme { Mode = ThemeMode.Auto },
            Delivery = ReportDelivery.SingleFile,
            ShowProvenance = false
        };
        package.Brand.Name = "EventViewerX";
        package.Page("counts", "Counts", page => BuildPage(page, result));
        return package;
    }

    private static void BuildPage(AppPage page, EventAggregationResult result) {
        page.Summary = Plural(result.Rows.Count, "row") + " from " + Plural(result.InputRows, "event")
            + (result.Definition.GroupBy.Count == 0 ? "." : ", grouped by " + string.Join(", ", result.Definition.GroupBy) + ".");
        if (result.AggregationComplete && result.InputCompleteness == EventAggregationInputCompleteness.Unknown) {
            page.Text("Every event passed to this report was counted. Whether the logs held more isn't known.", static text => text.Tone = Tone.Muted);
        } else if (!result.AggregationComplete || result.InputCompleteness != EventAggregationInputCompleteness.Complete) {
            page.Alert(result.Diagnostic ?? "Not every event could be counted, so the numbers may be too low.", alert => {
                alert.Tone = Tone.Warning;
                alert.Title = result.AggregationComplete ? "Some events may be missing" : "There were too many groups to count";
            });
        }
        EventAggregationChartData? trend = EventAggregationChartProjection.Create(result);
        if (trend is { Buckets.Count: > 1 }) {
            page.Section("Trend", section => {
                section.Text(trend.Measure + " over time in UTC."
                    + (trend.HiddenSeries == 0 ? null : $" The {Number(trend.Series.Count)} groups with the highest totals are drawn; {Number(trend.HiddenSeries)} more are only in the table.")
                    + (trend.Series.Any(static series => series.Points.Any(static point => !point.HasValue)) ? " Where a line breaks, there was no row for that time; it doesn't mean zero." : null),
                    static text => text.Tone = Tone.Muted);
                section.Chart(CreateChart(trend));
            });
        }
        ReportDataset<EventAggregationRow> dataset = CreateDataset(result);
        page.Section("All rows", section => section.Grid(dataset, static view => {
            view.Id = "evx-counts";
            view.Label = "All rows";
            view.TimeZone = GridTimeZone.Utc;
            view.Exports = GridExports.Office;
        }));
    }

    private static Chart CreateChart(EventAggregationChartData trend) {
        Chart chart = Chart.Create().Size(960, 320).XAxis(static axis => axis.TimeScale()).YAxis(static axis => axis.Min = 0).DataLabels(false);
        foreach (EventAggregationChartSeries series in trend.Series) {
            var points = new List<ChartPoint>();
            bool gap = false;
            for (int index = 0; index < trend.Buckets.Count; index++) {
                if (series.Points[index] is { } value) {
                    // A step without a row isn't a zero, so the line breaks there.
                    points.Add(new ChartPoint(trend.Buckets[index], value, gap));
                    gap = false;
                } else {
                    gap = points.Count > 0;
                }
            }
            chart.AddLine(series.Name, points);
        }
        if (trend.Series.Any(static series => series.Points.Any(static point => !point.HasValue))) {
            // A point between two gaps has no line of its own to show it.
            chart.Lines(static lines => lines.MarkerMode = ChartLineMarkerMode.All);
        }
        return chart;
    }

    // In UTC the heading says so, and the offset after every time adds nothing. Other time zones keep it: it changes with daylight saving.
    private static string? BucketLabel(string? label, bool utc) =>
        utc && label != null && label.EndsWith(" +00:00", StringComparison.Ordinal) ? label.Substring(0, label.Length - 7) : label;

    private static ReportDataset<EventAggregationRow> CreateDataset(EventAggregationResult result) {
        var keys = new Dictionary<EventAggregationRow, string>();
        foreach (EventAggregationRow row in result.Rows) {
            keys[row] = "r" + keys.Count.ToString("D8", CultureInfo.InvariantCulture);
        }
        bool utc = string.Equals(result.Definition.TimeZoneId, "UTC", StringComparison.OrdinalIgnoreCase);
        return ReportDataset.Create("counts", result.Rows, columns => {
            columns.KeySelector = row => keys[row];
            if (result.Definition.Bucket != EventAggregationBucket.None) {
                columns.Column("bucket", row => BucketLabel(row.BucketLabel, utc), column => {
                    column.Label = "Time (" + result.Definition.TimeZoneId + ")";
                    column.RowHeader = true;
                });
            }
            for (int index = 0; index < result.Definition.GroupBy.Count; index++) {
                string field = result.Definition.GroupBy[index];
                columns.Column("group-" + index.ToString(CultureInfo.InvariantCulture),
                    row => EventAggregationChartProjection.FormatDimensionValue(row.Group[field]), column => {
                        column.Label = field;
                        column.Wrap = true;
                    });
            }
            for (int index = 0; index < result.Definition.Measures.Count; index++) {
                string name = result.Definition.Measures[index].OutputName!;
                string id = "measure-" + index.ToString(CultureInfo.InvariantCulture);
                bool numeric = result.Rows.All(row => EventAggregationChartProjection.Number(row.Measures[name]).HasValue || row.Measures[name] == null);
                if (numeric) {
                    columns.Column(id, row => EventAggregationChartProjection.Number(row.Measures[name]), column => column.Label = name);
                } else {
                    columns.Column(id, row => EventReportPresentationProjection.FormatValue(row.Measures[name]), column => column.Label = name);
                }
            }
        });
    }
}

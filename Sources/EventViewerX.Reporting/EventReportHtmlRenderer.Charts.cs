using System.Globalization;
using ChartForgeX;
using ChartForgeX.Core;
using ChartForgeX.Primitives;
using HtmlForgeX;
using static EventViewerX.Reporting.EventReportWording;
using Tone = HtmlForgeX.Tone;

namespace EventViewerX.Reporting;

public static partial class EventReportHtmlRenderer {
    // Mid tones that keep their contrast on both the light and the dark page.
    private static readonly ChartColor SevereColor = ChartColor.FromHex("#D9534F");
    private static readonly ChartColor ProblemColor = ChartColor.FromHex("#D9942B");
    private static readonly ChartColor ChangeColor = ChartColor.FromHex("#3D84D6");
    private static readonly ChartColor OtherColor = ChartColor.FromHex("#93A1B0");

    /// <summary>One colour of a chart over the report's period.</summary>
    private sealed class TimeSeries {
        internal TimeSeries(string name, ChartColor color, IEnumerable<DateTime> times) {
            Name = name;
            Color = color;
            Times = times;
        }

        internal string Name { get; }
        internal ChartColor Color { get; }
        internal IEnumerable<DateTime> Times { get; }
    }

    /// <summary>Counts over the whole period, quiet steps included, with the busiest step in words. Nothing without two steps to compare.</summary>
    private static void RenderTimeChart(Content content, EventReportAnalysis analysis, string title, string what, params TimeSeries[] series) =>
        RenderTimeChart(content, analysis, title, what, note: null, series);

    private static void RenderTimeChart(Content content, EventReportAnalysis analysis, string title, string what, string? note, params TimeSeries[] series) {
        int steps = analysis.Timeline.Count;
        if (steps < 2) {
            return;
        }
        DateTime first = analysis.Timeline[0].StartUtc, last = analysis.Timeline[steps - 1].StartUtc;
        var counts = new List<(TimeSeries Series, int[] Counts)>();
        foreach (TimeSeries item in series) {
            var bins = new int[steps];
            bool any = false;
            foreach (DateTime time in item.Times) {
                long index = (time.Ticks - first.Ticks) / analysis.TimelineStep.Ticks;
                if (time >= first && index < steps) {
                    bins[index]++;
                    any = true;
                }
            }
            if (any) {
                counts.Add((item, bins));
            }
        }
        if (counts.Count == 0) {
            return;
        }
        int[] totals = Enumerable.Range(0, steps).Select(index => counts.Sum(item => item.Counts[index])).ToArray();
        int busiest = Array.IndexOf(totals, totals.Max());
        content.Section(title, section => {
            section.Text(char.ToUpperInvariant(what[0]) + what.Substring(1) + " per " + Step(analysis.TimelineStep) + ". The busiest " + Step(analysis.TimelineStep)
                + " started " + Time(analysis.Timeline[busiest].StartUtc) + " UTC, with " + Number(totals[busiest]) + "." + (note == null ? string.Empty : " " + note), Quiet);
            Chart chart = Chart.Create().Size(1200, 220).XAxis(static axis => axis.TimeScale()).YAxis(static axis => axis.Min = 0)
                .Bars(static bars => bars.Stacked()).DataLabels(false);
            foreach ((TimeSeries item, int[] bins) in counts) {
                chart.AddBar(item.Name, bins.Select((count, index) => new ChartPoint(analysis.Timeline[index].StartUtc, count)), item.Color);
            }
            // Over several days the axis names each day once; hours alone wouldn't say which day they belong to.
            double days = (last - first).TotalDays;
            if (analysis.TimelineStep < TimeSpan.FromDays(1) && days is >= 2 and <= 14) {
                chart.XLabels(Enumerable.Range(0, (int)days + 2).Select(day => first.Date.AddDays(day))
                    .Where(day => day >= first && day <= last)
                    .Select(static day => new ChartAxisLabel(day, day.ToString("ddd d MMM", CultureInfo.InvariantCulture))));
            }
            section.Chart(chart);
        });
    }

    private static DateTime RowTime(EventReportRow row) => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated);

    private static string Step(TimeSpan step) => step switch {
        { TotalDays: 7 } => "week",
        { TotalDays: > 7 } => Number((long)step.TotalDays / 7) + " weeks",
        { TotalDays: 1 } => "day",
        { TotalHours: 1 } => "hour",
        { TotalHours: > 1 } => Number((long)step.TotalHours) + " hours",
        { TotalMinutes: 1 } => "minute",
        _ => Number((long)step.TotalMinutes) + " minutes"
    };

    // A matrix breaks its headings at spaces, which would put a date on three lines on a phone.
    private static string OneLine(string label) => label.Replace(' ', '\u00A0');

    /// <summary>At most a dozen equal parts of the period, for matrices whose columns are time.</summary>
    private static (DateTime Start, TimeSpan Step, string Label)[] PeriodParts(EventReportAnalysis analysis) {
        if (!analysis.PeriodStartUtc.HasValue || !analysis.PeriodEndUtc.HasValue) {
            return Array.Empty<(DateTime, TimeSpan, string)>();
        }
        DateTime start = analysis.PeriodStartUtc.Value, end = analysis.PeriodEndUtc.Value;
        TimeSpan step = new[] { 1, 5, 15, 30, 60, 120, 180, 360, 720, 1440, 2880, 10080 }.Select(static minutes => TimeSpan.FromMinutes(minutes))
            .FirstOrDefault(candidate => (end - start).Ticks / candidate.Ticks < 11);
        if (step == TimeSpan.Zero) {
            step = TimeSpan.FromDays(7 * Math.Ceiling((end - start).TotalDays / 70));
        }
        DateTime origin = new(start.Ticks - start.Ticks % step.Ticks, DateTimeKind.Utc);
        bool oneDay = start.Date == end.Date;
        return Enumerable.Range(0, (int)((end - origin).Ticks / step.Ticks) + 1).Select(index => origin.AddTicks(index * step.Ticks))
            .Select(part => (part, step, OneLine(part.ToString(step >= TimeSpan.FromDays(1) ? "d MMM" : oneDay ? "HH:mm" : "ddd HH:mm", CultureInfo.InvariantCulture)))).ToArray();
    }

    /// <summary>Whether days and hours can show a habit: a few events on one day are just a few events.</summary>
    private static bool HasPattern(DateTime[] times) => times.Length >= 5 && times.Select(static time => time.Date).Distinct().Count() > 1;

    /// <summary>Day by hour: work outside the usual hours shows as its own cells. Longer periods add up by weekday.</summary>
    private static void RenderHours(Content content, IEnumerable<DateTime> times, string what) {
        const int MaximumDays = 14;
        DateTime[] all = times.ToArray();
        DateTime[] days = Days(all, int.MaxValue).ToArray();
        bool weekdays = days.Length > MaximumDays;
        (string Label, Func<DateTime, bool> Has)[] rows = weekdays
            ? new[] { DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday }
                .Select(static day => (day.ToString(), (Func<DateTime, bool>)(time => time.DayOfWeek == day))).ToArray()
            : days.AsEnumerable().Reverse().Select(static day => (OneLine(day.ToString("ddd d MMM", CultureInfo.InvariantCulture)), (Func<DateTime, bool>)(time => time.Date == day))).ToArray();
        content.CountMatrix(matrix => {
            matrix.Title = "When the " + what + " happened";
            matrix.Shading = CountShading.Count;
            matrix.Density = Density.Compact;
            for (int hour = 0; hour < 24; hour += 2) {
                matrix.Columns.Add(hour.ToString("00", CultureInfo.InvariantCulture) + "–" + (hour + 2).ToString("00", CultureInfo.InvariantCulture));
            }
            for (int row = 0; row < rows.Length; row++) {
                matrix.Rows.Add(rows[row].Label);
                foreach (IGrouping<int, DateTime> hour in all.Where(rows[row].Has).GroupBy(static time => time.Hour / 2)) {
                    matrix.Cell(row, hour.Key, hour.Count());
                }
            }
        });
        content.Text(weekdays ? "Hours are in UTC. Each row adds up that weekday over the " + Number(days.Length) + " days of the report." : "Hours are in UTC.", Quiet);
    }

    /// <summary>The largest groups as bars.</summary>
    private static void RenderCounted<T>(Content content, IEnumerable<T> items, Func<T, string> key, Tone tone, Func<string, string?>? target = null, Func<IGrouping<string, T>, string?>? detail = null) =>
        content.Distribution(distribution => {
            foreach (IGrouping<string, T> group in items.GroupBy(key, StringComparer.OrdinalIgnoreCase)
                         .OrderByDescending(static group => group.Count()).ThenBy(static group => group.Key, StringComparer.OrdinalIgnoreCase).Take(8)) {
                distribution.Item(group.Key, group.Count(), item => {
                    item.Tone = tone;
                    item.Detail = detail?.Invoke(group);
                    item.Target = target?.Invoke(group.Key);
                });
            }
        });

    /// <summary>Sections side by side that share the width evenly.</summary>
    private static void RenderSideBySide(Content content, IReadOnlyList<(string Title, Action<Content> Render)> sections) {
        if (sections.Count == 0) {
            return;
        }
        content.Columns(columns => {
            foreach ((string title, Action<Content> render) in sections) {
                columns.Column(column => {
                    column.Span = sections.Count == 1 ? 12 : sections.Count is 2 or 4 ? 6 : 4;
                    column.Section(title, section => render(section));
                });
            }
        });
    }
}

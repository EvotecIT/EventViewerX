using System.Globalization;

namespace EventViewerX.Reporting;

internal static class EventAggregationChartProjection {
    internal static EventAggregationChartData? Create(EventAggregationResult result, int maximumSeries = 8) {
        EventAggregationMeasure? measure = result.Definition.Measures.FirstOrDefault(static item =>
            item.Operation is EventAggregationOperation.Count or EventAggregationOperation.DistinctCount or EventAggregationOperation.Rate);
        if (measure == null || result.Definition.Bucket == EventAggregationBucket.None) {
            return null;
        }
        EventAggregationRow[] rows = result.Rows.Where(static row => row.BucketStartUtc.HasValue).ToArray();
        DateTime[] buckets = rows.Select(static row => row.BucketStartUtc!.Value).Distinct().OrderBy(static start => start).ToArray();
        if (buckets.Length == 0) {
            return null;
        }
        var grouped = rows
            .GroupBy(row => CreateSeriesIdentity(row, result.Definition.GroupBy), StringComparer.Ordinal)
            .Select(group => (group.Key, First: group.First(), Values: group.ToDictionary(
                static row => row.BucketStartUtc!.Value,
                row => Number(row.Measures[measure.OutputName!]) ?? 0)))
            .OrderByDescending(static group => group.Values.Values.Sum())
            .ThenBy(static group => group.Key, StringComparer.Ordinal)
            .ToArray();
        var labels = new Dictionary<string, int>(StringComparer.Ordinal);
        EventAggregationChartSeries[] series = grouped.Take(maximumSeries).Select(group => {
            string label = CreateSeriesLabel(group.First, result.Definition.GroupBy);
            labels.TryGetValue(label, out int used);
            labels[label] = used + 1;
            return new EventAggregationChartSeries(
                used == 0 ? label : label + " (" + (used + 1).ToString(CultureInfo.InvariantCulture) + ")",
                buckets.Select(bucket => group.Values.TryGetValue(bucket, out double value) ? (double?)value : null).ToArray());
        }).ToArray();
        Dictionary<DateTime, string> names = rows.GroupBy(static row => row.BucketStartUtc!.Value).ToDictionary(static group => group.Key,
            static group => group.First().BucketLabel ?? group.Key.ToString("O", CultureInfo.InvariantCulture));
        return new EventAggregationChartData(measure.OutputName!, buckets, buckets.Select(bucket => names[bucket]).ToArray(), series, grouped.Length - series.Length);
    }

    internal static double? Number(object? value) => value switch {
        byte or sbyte or short or ushort or int or uint or long or ulong or float or double or decimal => Convert.ToDouble(value, CultureInfo.InvariantCulture),
        _ => null
    };

    internal static string FormatDimensionValue(object? value) {
        string formatted = EventReportPresentationProjection.FormatValue(value);
        return formatted.Length == 0 ? "(empty)" : formatted;
    }

    private static string CreateSeriesLabel(EventAggregationRow row, IReadOnlyList<string> dimensions) => dimensions.Count == 0
        ? "All events"
        : string.Join(", ", dimensions.Select(dimension => FormatDimensionValue(row.Group[dimension])));

    private static string CreateSeriesIdentity(EventAggregationRow row, IReadOnlyList<string> dimensions) =>
        dimensions.Count == 0
            ? "all"
            : string.Join("|", dimensions.Select(dimension =>
                EventAggregationEngine.Canonicalize(row.Group[dimension])));
}

internal sealed class EventAggregationChartData {
    internal EventAggregationChartData(string measure, IReadOnlyList<DateTime> buckets, IReadOnlyList<string> categories,
        IReadOnlyList<EventAggregationChartSeries> series, int hiddenSeries) {
        Measure = measure;
        Buckets = buckets;
        Categories = categories;
        Series = series;
        HiddenSeries = hiddenSeries;
    }

    internal string Measure { get; }
    internal IReadOnlyList<DateTime> Buckets { get; }
    /// <summary>The label of each bucket, for outputs without a time axis.</summary>
    internal IReadOnlyList<string> Categories { get; }
    internal IReadOnlyList<EventAggregationChartSeries> Series { get; }
    internal int HiddenSeries { get; }
}

internal sealed class EventAggregationChartSeries {
    internal EventAggregationChartSeries(string name, IReadOnlyList<double?> points) {
        Name = name;
        Points = points;
    }

    internal string Name { get; }
    internal IReadOnlyList<double?> Points { get; }
}

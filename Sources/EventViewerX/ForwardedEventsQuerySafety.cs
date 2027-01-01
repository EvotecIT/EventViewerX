using System.Xml.Linq;

namespace EventViewerX;

/// <summary>
/// Keeps filtered XPath out of ForwardedEvents native queries. Affected Windows
/// Server 2025 builds can terminate the Event Log service while evaluating any
/// filtered selector on this channel, so EventViewerX opens the native channel
/// with "*" and applies the complete typed filter to every event it reads.
/// </summary>
internal static class ForwardedEventsQuerySafety {
    internal const string ChannelName = "ForwardedEvents";

    internal static bool IsForwardedLog(string? logName) =>
        string.Equals(logName?.Trim(), ChannelName, StringComparison.OrdinalIgnoreCase);

    internal static void Apply(
        EventLogChannelQuery query,
        DateTime? startTime,
        DateTime? endTime) {

        query.ManagedStartTimeUtc = ToUtc(startTime);
        query.ManagedEndTimeUtc = ToUtc(endTime);
    }

    /// <summary>Lets a subscription to ForwardedEvents apply the filter itself. Other logs stay filtered by Windows.</summary>
    /// <param name="query">Subscription whose XPath was built from the filter.</param>
    /// <param name="filter">Same filter in its typed form.</param>
    /// <param name="originalLogName">Log on the source computer that the events must come from.</param>
    internal static void Apply(EventLogSubscriptionQuery query, EventFilter? filter, string? originalLogName = null) {
        if (!string.Equals(query.LogName, ChannelName, StringComparison.OrdinalIgnoreCase)) { return; }
        Func<EventObject, bool>? matches = ManagedEventFilter.CreatePredicate(filter);
        DateTime? start = ToUtc(filter?.StartTime);
        DateTime? end = ToUtc(filter?.EndTime);
        string? log = string.IsNullOrWhiteSpace(originalLogName) ? null : originalLogName!.Trim();
        query.ManagedPredicate = item =>
            (log == null || string.Equals(item.OriginalLogName, log, StringComparison.OrdinalIgnoreCase)) &&
            (start == null && end == null || ShouldInclude(item, start, end)) &&
            (matches == null || matches(item));
        if (ManagedEventFilter.RequiresStructuredData(filter)) { query.ReadMode = EventLogQueryFactory.UpgradeForStructuredData(query.ReadMode); }
    }

    internal static void EnsureNativeChannelQueryIsSafe(
        string logName,
        string xpath) {

        if (string.Equals(
                logName?.Trim(),
                ChannelName,
                StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(
                xpath.Trim(),
                "*",
                StringComparison.Ordinal)) {
            throw new ArgumentException(
                "Filtered native XPath is unsafe for ForwardedEvents on Windows Server 2025. Use EventLogQueryFactory, EventQueryPlanner, Get-EVXEvent, or a typed definition so EventViewerX can apply the filter in its ordered streaming compatibility path.",
                nameof(xpath));
        }
    }

    internal static void EnsureNativeStructuredQueryIsSafe(
        IEnumerable<XElement> queryElements) {

        foreach (XElement query in queryElements) {
            foreach (XElement selector in query
                         .Descendants()
                         .Where(static element =>
                             string.Equals(element.Name.LocalName, "Select", StringComparison.OrdinalIgnoreCase) ||
                             string.Equals(element.Name.LocalName, "Suppress", StringComparison.OrdinalIgnoreCase))) {
                // An empty path is replaced by the path of the query, just like a missing one.
                string path = selector.Attribute("Path")?.Value.Trim() ?? string.Empty;
                if (path.Length == 0) { path = query.Attribute("Path")?.Value ?? string.Empty; }
                if (string.Equals(
                        path.Trim(),
                        ChannelName,
                        StringComparison.OrdinalIgnoreCase)) {
                    throw new ArgumentException(
                        "Structured QueryList execution is unsafe for ForwardedEvents on Windows Server 2025. Use EventLogQueryFactory, EventQueryPlanner, Get-EVXEvent, or an EventLogChannelQuery so EventViewerX keeps this channel on the native single-channel path.",
                        nameof(queryElements));
                }
                EnsureNativeChannelQueryIsSafe(path, selector.Value);
            }
        }
    }

    internal static bool ShouldInclude(
        EventObject eventObject,
        DateTime? startTimeUtc,
        DateTime? endTimeUtc) {

        if (eventObject.TimeCreated == DateTime.MinValue) {
            return false;
        }
        DateTime timeUtc = eventObject.TimeCreated.ToUniversalTime();
        return (!startTimeUtc.HasValue || WindowsQueryValue.CompareTime(timeUtc, startTimeUtc.Value) >= 0) &&
               (!endTimeUtc.HasValue || WindowsQueryValue.CompareTime(timeUtc, endTimeUtc.Value) <= 0);
    }

    private static DateTime? ToUtc(DateTime? value) {
        return value?.ToUniversalTime();
    }

    internal static void ValidateTimeWindow(
        DateTime? startTime,
        DateTime? endTime) {

        if (startTime.HasValue &&
            endTime.HasValue &&
            startTime.Value.ToUniversalTime() > endTime.Value.ToUniversalTime()) {
            throw new ArgumentException(
                "StartTime must be less than or equal to EndTime.",
                nameof(startTime));
        }
    }
}

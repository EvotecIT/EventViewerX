using System.Xml.Linq;

namespace EventViewerX;

/// <summary>An entry that Windows wrote about forwarding on a computer that sends events.</summary>
internal sealed class EventForwardingHistoryEntry {
    internal int Id { get; set; }
    internal DateTime Time { get; set; }
    /// <summary>Name of the subscription, for entries about one.</summary>
    internal string? Subscription { get; set; }
    /// <summary>Query of the subscription.</summary>
    internal string? Query { get; set; }
    /// <summary>Address of the collector, for entries about the connection.</summary>
    internal string? Address { get; set; }
    internal string? Message { get; set; }
    internal bool IsError => Id is 102 or 105 or 107;
}

/// <summary>
/// Reads what Windows noted about forwarding. Windows has no other place that says which subscriptions a computer
/// received, or why it can't reach a collector.
/// </summary>
internal static class EventForwardingHistory {
    internal const string LogName = "Microsoft-Windows-Forwarding/Operational";
    internal const int Subscribed = 100, SubscribedPartly = 101, NotSubscribed = 102, Unsubscribed = 103, Connected = 104, ConnectionFailed = 105, InvalidPolicy = 107;

    /// <summary>Returns the entries, newest first.</summary>
    internal static IReadOnlyList<EventForwardingHistoryEntry> Read(string computer, CancellationToken cancellationToken) {
        EventLogBatchQuery query = EventLogQueryFactory.ForChannels(new[] { LogName }, new string?[] { computer },
            new EventFilter { EventIds = new[] { Subscribed, SubscribedPartly, NotSubscribed, Unsubscribed, Connected, ConnectionFailed, InvalidPolicy } },
            new EventLogQueryOptions { MaxEvents = 200, ReadMode = EventReadMode.Full });
        return EventLogBatchEngine.Read(query, cancellationToken).Select(static item => new EventForwardingHistoryEntry {
            Id = item.Id,
            Time = item.TimeCreated,
            Subscription = Value(item, "Id"),
            Query = Value(item, "Query"),
            Address = Value(item, "SubscriptionManagerAddress"),
            Message = item.Id == ConnectionFailed
                ? $"It can't reach the collector at {Value(item, "SubscriptionManagerAddress")}. {PlainError(Value(item, "ErrorMessage")) ?? "Windows error " + Value(item, "ErrorCode") + "."}"
                : item.Message?.Trim()
        }).ToArray();
    }

    /// <summary>Says when an error happened, because Windows notes it only once and keeps trying.</summary>
    internal static string Describe(EventForwardingHistoryEntry entry) {
        DateTime time = entry.Time.ToLocalTime();
        return $"Since {time.ToString(time.Date == DateTime.Now.Date ? "HH:mm:ss" : "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture)}: {entry.Message}";
    }

    /// <summary>Takes the text out of an error of Windows Remote Management, which is XML.</summary>
    internal static string? PlainError(string? message) {
        if (string.IsNullOrWhiteSpace(message)) { return null; }
        string text = message!.Trim();
        if (text.StartsWith("<", StringComparison.Ordinal)) {
            try {
                text = XElement.Parse(text).Value;
            } catch (System.Xml.XmlException) {
                // Windows cuts long messages, so the XML may be incomplete.
                text = System.Text.RegularExpressions.Regex.Replace(text, "<[^>]*>?", " ");
            }
        }
        text = System.Text.RegularExpressions.Regex.Replace(text, @"\s+", " ").Trim();
        return text.Length == 0 ? null : text;
    }

    private static string? Value(EventObject item, string name) => item.Data.TryGetValue(name, out string? value) && !string.IsNullOrWhiteSpace(value) ? value : null;
}

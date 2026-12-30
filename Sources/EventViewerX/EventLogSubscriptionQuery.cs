using System.Globalization;
using System.Net;

namespace EventViewerX;

/// <summary>Defines a dependency-free native Windows Event Log subscription.</summary>
public sealed class EventLogSubscriptionQuery {
    /// <summary>Creates a channel subscription.</summary>
    public EventLogSubscriptionQuery(string logName) {
        if (string.IsNullOrWhiteSpace(logName)) {
            throw new ArgumentException(
                "Event log name cannot be null or empty.",
                nameof(logName));
        }
        LogName = logName.Trim();
    }

    /// <summary>Windows event channel name.</summary>
    public string LogName { get; }

    /// <summary>Remote computer name. Null targets the local computer.</summary>
    public string? MachineName { get; set; }

    /// <summary>Optional remote credentials.</summary>
    public NetworkCredential? Credential { get; set; }

    /// <summary>Authentication package for the remote session.</summary>
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>
    /// Native XPath or QueryList XML applied by the subscription.
    /// QueryList XML carries its own channel paths.
    /// For ForwardedEvents subscriptions made by <see cref="EventSubscriptionPlanner"/> it only describes the filter that
    /// EventViewerX applies itself, and can't be changed.
    /// </summary>
    /// <exception cref="InvalidOperationException">The filter of a planned ForwardedEvents subscription is changed.</exception>
    public string XPath {
        get => _xpath;
        set {
            if (ManagedPredicate != null && !string.Equals(_xpath, value, StringComparison.Ordinal)) {
                throw new InvalidOperationException("EventViewerX applies the filter of this ForwardedEvents subscription itself. Change the filter in EventSubscriptionDefinition and plan it again.");
            }
            _xpath = value;
        }
    }
    private string _xpath = "*";

    /// <summary>Starting position.</summary>
    public EventLogSubscriptionStart Start { get; set; }

    /// <summary>Applies the filter of a log that Windows must not filter. XPath then only describes the filter.</summary>
    internal Func<EventObject, bool>? ManagedPredicate { get; set; }

    /// <summary>Bookmark XML required by AfterBookmark.</summary>
    public string? BookmarkXml { get; set; }

    /// <summary>Fails when the bookmark is stale or outside the result set.</summary>
    public bool StrictBookmark { get; set; } = true;

    /// <summary>Continues when the native query contains an unavailable path.</summary>
    public bool TolerateQueryErrors { get; set; }

    /// <summary>Amount of data detached for every delivered event.</summary>
    public EventReadMode ReadMode { get; set; } = EventReadMode.Message;

    /// <summary>Culture used for provider messages and labels.</summary>
    public CultureInfo? MessageCulture { get; set; }

    /// <summary>Fallback culture used when provider resources do not contain MessageCulture.</summary>
    public CultureInfo? FallbackMessageCulture { get; set; }

    /// <summary>Saved message texts of providers, see <see cref="EventMessageFile"/>. They are used for messages that Windows does not have here, or not in the requested language. The portable reader has no other messages.</summary>
    public EventMessageFile? MessageFile { get; set; }

    /// <summary>
    /// Always asks the remote computer to write the messages. By default this computer writes the messages of an event kind
    /// once a comparison has shown that both computers write the same text.
    /// </summary>
    public bool RemoteMessageText { get; set; }

    /// <summary>
    /// Maximum number of threads that format messages when many events arrive together. Events keep their order. A value of
    /// one formats everything on the thread that receives the events.
    /// </summary>
    public int MaxConcurrency { get; set; } = 8;

    /// <summary>Maximum queued native handles awaiting projection.</summary>
    public int BufferCapacity { get; set; } = 256;

    /// <summary>Remote session-open timeout.</summary>
    public int RemoteConnectionTimeoutMilliseconds { get; set; } = 5000;
}

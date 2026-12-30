using System;
using System.Globalization;
using System.Net;

namespace EventViewerX;

/// <summary>Defines a low-level streaming query against a local or remote Windows event channel.</summary>
public sealed class EventLogChannelQuery {
    /// <summary>Creates a channel query.</summary>
    /// <param name="logName">Windows event channel name, for example System or Security.</param>
    public EventLogChannelQuery(string logName) {
        if (string.IsNullOrWhiteSpace(logName)) {
            throw new ArgumentException("Event log name cannot be null or empty.", nameof(logName));
        }
        LogName = logName;
    }

    /// <summary>Creates a query against a collector's ForwardedEvents channel constrained to the source channel.</summary>
    /// <param name="originalLogName">Original source channel stored in each forwarded event, for example Security.</param>
    /// <param name="machineName">Collector computer. A null or empty value targets the local collector.</param>
    /// <param name="xpath">
    /// Only <c>*</c> is supported, because filtering this channel can stop the Event Log service of Windows Server 2025.
    /// The original channel is compared while the events are read. For other filters, read ForwardedEvents with
    /// <see cref="EventLogQueryFactory.ForChannels"/> and an <see cref="EventFilter"/>, and compare <see cref="EventObject.OriginalLogName"/>.
    /// </param>
    /// <exception cref="ArgumentException">The channel name is empty, or the XPath is a filter.</exception>
    public static EventLogChannelQuery ForCollector(
        string originalLogName,
        string? machineName = null,
        string xpath = "*") {

        if (string.IsNullOrWhiteSpace(originalLogName)) {
            throw new ArgumentException("Original channel cannot be empty.", nameof(originalLogName));
        }
        if (xpath?.Trim() != "*") {
            throw new ArgumentException(
                "ForwardedEvents can't be read with an XPath filter, because it can stop the Event Log service of Windows Server 2025. Leave out the XPath and filter the returned events, or use EventLogQueryFactory.ForChannels with ForwardedEvents and an EventFilter, and keep the events whose OriginalLogName is the wanted log.",
                nameof(xpath));
        }
        string channel = originalLogName.Trim();
        return new EventLogChannelQuery(ForwardedEventsQuerySafety.ChannelName) {
            MachineName = machineName,
            ManagedPredicate = item => string.Equals(item.OriginalLogName, channel, StringComparison.OrdinalIgnoreCase)
        };
    }

    /// <summary>Windows event channel name.</summary>
    public string LogName { get; }

    /// <summary>Remote computer name. A null or empty value targets the local computer.</summary>
    public string? MachineName { get; set; }

    /// <summary>
    /// Optional credentials used for a remote Windows Event Log session.
    /// Credentials are rejected for local queries so an accidental local target cannot silently ignore them.
    /// </summary>
    public NetworkCredential? Credential { get; set; }

    /// <summary>Authentication package used for a remote Windows Event Log session.</summary>
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>XPath expression applied by the Windows event query engine.</summary>
    public string XPath { get; set; } = "*";

    /// <summary>Whether records are returned from oldest to newest.</summary>
    public bool Oldest { get; set; }

    /// <summary>Amount of event data materialized for each record.</summary>
    public EventReadMode ReadMode { get; set; } = EventReadMode.Message;

    /// <summary>
    /// Culture requested for provider messages and display names.
    /// A null value uses <see cref="CultureInfo.CurrentUICulture"/>.
    /// </summary>
    public CultureInfo? MessageCulture { get; set; }

    /// <summary>
    /// Returns the messages of remote events exactly as the remote computer writes them. By default this computer writes
    /// them when both computers write the same text, which saves a network round trip per event. The first events of every
    /// kind and one in 256 after that are compared, and kinds that differ keep the remote text. Codes such as %%1936 that
    /// the remote computer can't name are named. Local sources ignore this option.
    /// </summary>
    public bool RemoteMessageText { get; set; }

    /// <summary>Fallback culture used when provider resources do not contain MessageCulture.</summary>
    public CultureInfo? FallbackMessageCulture { get; set; }

    /// <summary>Saved message texts of providers, see <see cref="EventMessageFile"/>. They are used for messages that Windows does not have here, or not in the requested language. The portable reader has no other messages.</summary>
    public EventMessageFile? MessageFile { get; set; }

    /// <summary>Maximum number of records returned. Zero streams every match.</summary>
    public long MaxEvents { get; set; }

    internal string? BatchSourceIdentity { get; set; }

    internal DateTime? ManagedStartTimeUtc { get; set; }

    internal DateTime? ManagedEndTimeUtc { get; set; }

    internal Func<EventObject, bool>? ManagedPredicate { get; set; }

    internal long ManagedMaxEventsScanned { get; set; }

    internal Action? ManagedScanLimitReached { get; set; }

    /// <summary>Whether part of the query runs here instead of in Windows.</summary>
    internal bool HasManagedSelection =>
        ManagedStartTimeUtc.HasValue || ManagedEndTimeUtc.HasValue || ManagedPredicate != null || ManagedMaxEventsScanned > 0;

    /// <summary>Materializes a native bookmark for every returned event.</summary>
    public bool IncludeBookmark { get; set; }

    /// <summary>Maximum time for the RPC probe, worker slot, and remote session establishment.</summary>
    public int RemoteConnectionTimeoutMilliseconds { get; set; } = 5000;

    /// <summary>
    /// Maximum time without remote read progress. Zero keeps the read unbounded.
    /// </summary>
    public int RemoteReadTimeoutMilliseconds { get; set; }

    /// <summary>Maximum detached event snapshots buffered between the remote native worker and caller.</summary>
    public int BufferCapacity { get; set; } = 64;

    /// <summary>
    /// Maximum number of threads that format the events of this query. Events keep their order. The first events are
    /// always formatted on the thread that reads them, and a value of one keeps the whole query there. Without a filter, a
    /// remote log is also read in up to this many parts at the same time, but never more than four.
    /// </summary>
    public int MaxConcurrency { get; set; } = 8;

    /// <summary>RPC endpoint mapper port probed before starting a remote native query.</summary>
    public int RpcEndpointPort { get; set; } = 135;

    /// <summary>
    /// Optional native bookmark XML used as the seek origin before enumeration starts.
    /// </summary>
    public string? BookmarkXml { get; set; }

    /// <summary>
    /// Record offset relative to <see cref="BookmarkXml"/>. The default of one resumes after the bookmarked event.
    /// </summary>
    public long BookmarkOffset { get; set; } = 1;

    /// <summary>
    /// Requires the bookmark to identify an event present in the result set.
    /// </summary>
    public bool StrictBookmark { get; set; } = true;
}

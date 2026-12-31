using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Principal;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>
/// Snapshot of a Windows event. It holds no Windows handles.
/// </summary>
#if NET8_0_OR_GREATER
[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
    System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties |
    System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields)]
#endif
public partial class EventObject {
    private Dictionary<string, string>? _data;
    private IReadOnlyDictionary<string, string>? _savedData;
    private string? _savedXml;
    private string _xml = string.Empty;
    private byte[]? _xmlUtf8;
    private readonly string _message;
    private Dictionary<string, string>? _messageData;
    private string[]? _messageLines;
    private string? _messageSubject;
    private List<string>? _nicIdentifiers;
    private IReadOnlyList<byte[]>? _attachments;
    private object? _payloadSync = new();
    private bool _payloadParsingEnabled;
    private bool _includeAttachments;
    private volatile bool _payloadParsed;
    private bool _canParseAgain;

    /// <summary>Time and date when the event was created.</summary>
    public DateTime TimeCreated { get; }

    /// <summary>Event identifier.</summary>
    public int Id { get; }

    /// <summary>Record identifier.</summary>
    public long? RecordId { get; }

    /// <summary>Log name reported by the event.</summary>
    public string LogName { get; }

    /// <summary>
    /// Original channel recorded in the event payload. For forwarded events this remains the source channel,
    /// such as Security, while <see cref="ContainerLogName"/> identifies ForwardedEvents.
    /// </summary>
    public string OriginalLogName => LogName;

    /// <summary>Log name that contained the event.</summary>
    public string ContainerLog { get; set; } = string.Empty;

    /// <summary>Channel or file container from which the event was read.</summary>
    public string ContainerLogName => ContainerLog;

    /// <summary>Computer that created the event.</summary>
    public string ComputerName => MachineName;

    /// <summary>Computer that originally created the event.</summary>
    public string SourceComputer => MachineName;

    /// <summary>Display-friendly event level.</summary>
    public string LevelDisplayName { get; }

    /// <summary>Provider that generated the event.</summary>
    public string ProviderName { get; }

    /// <summary>Additional event qualifiers, when present.</summary>
    public string? Qualifiers { get; }

    /// <summary>Event opcode.</summary>
    public short? Opcode { get; }

    /// <summary>Provider identifier.</summary>
    public Guid? ProviderId { get; }

    /// <summary>Related activity identifier.</summary>
    public Guid? RelatedActivityId { get; }

    /// <summary>Activity identifier.</summary>
    public Guid? ActivityId { get; }

    /// <summary>Security identifier associated with the event.</summary>
    public SecurityIdentifier? UserId { get; }

    /// <summary>Security identifier text, available on every supported platform.</summary>
    public string? UserIdText { get; }

    /// <summary>
    /// Bookmark that can be used to resume a query. Metadata-only snapshots omit bookmarks to preserve
    /// the low-allocation path; set IncludeBookmark on the query when a native bookmark is required.
    /// </summary>
    public EventBookmark? Bookmark { get; }

    /// <summary>
    /// Portable XML representation of <see cref="Bookmark"/> that can be passed to a subsequent query.
    /// </summary>
    public string? BookmarkXml => Bookmark?.BookmarkXml;

    /// <summary>Provider-formatted event message, when requested by <see cref="ReadMode"/>.</summary>
    public string Message => _message;

    /// <summary>Culture used to format <see cref="Message"/> and provider display names.</summary>
    public string MessageCulture { get; } = string.Empty;

    /// <summary>Outcome of provider message rendering for this snapshot.</summary>
    public EventMessageRenderStatus MessageRenderStatus { get; }

    /// <summary>Windows or runtime error code when message rendering did not succeed; otherwise zero.</summary>
    public int MessageRenderErrorCode { get; }

    /// <summary>Message split into CRLF/LF-delimited lines.</summary>
    /// <remarks>The split is created only when a caller requests the lines or parsed message fields.</remarks>
    public IReadOnlyList<string> MessageLines {
        get => _messageLines ??= SplitMessageLines(_message);
        private set => _messageLines = value as string[] ?? value?.ToArray() ?? Array.Empty<string>();
    }

    /// <summary>Display name of the task.</summary>
    public string TaskDisplayName { get; }

    /// <summary>Display name of the opcode.</summary>
    public string OpcodeDisplayName { get; }

    /// <summary>Keyword display names associated with the event.</summary>
    public IEnumerable<string> KeywordsDisplayNames { get; }

    /// <summary>Keyword flags associated with the event.</summary>
    public long? Keywords { get; }

    /// <summary>Numeric event level.</summary>
    public byte? Level { get; }

    /// <summary>Event version.</summary>
    public byte? Version { get; }

    /// <summary>Task identifier.</summary>
    public int? Task { get; }

    /// <summary>Process identifier.</summary>
    public int? ProcessId { get; }

    /// <summary>Thread identifier.</summary>
    public int? ThreadId { get; }

    /// <summary>Computer that created the event.</summary>
    public string MachineName { get; }

    /// <summary>Event property values copied from the native record.</summary>
    public IReadOnlyList<EventPropertyValue> Properties { get; }

    /// <summary>
    /// Query identifiers whose Select expressions matched this event in a
    /// structured QueryList.
    /// </summary>
    /// <remarks>
    /// Always empty. Windows documents <c>EvtEventQueryIDs</c>, which would supply them, as unsupported.
    /// </remarks>
    public IReadOnlyList<int> MatchedQueryIds { get; }

    /// <summary>Structured event data parsed from XML.</summary>
    public Dictionary<string, string> Data {
        get {
            EnsurePayloadParsed();
            return _data!;
        }
        private set => _data = value;
    }

    /// <summary>NIC-related identifiers extracted from structured event data.</summary>
    public List<string> NicIdentifiers {
        get {
            EnsurePayloadParsed();
            return _nicIdentifiers!;
        }
        private set => _nicIdentifiers = value;
    }

    /// <summary>Key/value pairs parsed from the formatted message.</summary>
    public Dictionary<string, string> MessageData {
        get => _messageData ??= ParseMessage(_message);
        private set => _messageData = value;
    }

    /// <summary>First non-empty line of the formatted message.</summary>
    /// <remarks>The subject is derived lazily so message-only scans do not split every formatted message.</remarks>
    public string MessageSubject {
        get => _messageSubject ??= GetMessageSubject(_message);
        set => _messageSubject = value ?? string.Empty;
    }

    /// <summary>Binary attachments extracted from structured event data.</summary>
    /// <remarks>
    /// XML parsing and binary decoding occur only when structured properties are
    /// first requested. Enumerating rich snapshots without touching payload
    /// helpers therefore remains bounded and avoids unnecessary parsing work.
    /// </remarks>
    public IReadOnlyList<byte[]> Attachments {
        get {
            EnsurePayloadParsed();
            return _attachments!;
        }
        private set => _attachments = value;
    }

    /// <summary>Raw event XML, when requested by <see cref="ReadMode"/>.</summary>
    public string XMLData {
        get => _xmlUtf8 == null ? _xml : StrictUtf8.GetString(_xmlUtf8);
        set {
            _xml = value;
            _xmlUtf8 = null;
        }
    }

    /// <summary>Machine name or file path from which the event was queried.</summary>
    public string QueriedMachine { get; set; } = string.Empty;

    /// <summary>
    /// Collector or direct query target from which the event was retrieved. This is distinct from
    /// <see cref="SourceComputer"/> for Windows Event Collector subscriptions.
    /// </summary>
    public string CollectorComputer => QueriedMachine;

    /// <summary>Computer name or file path from which the event was gathered.</summary>
    public string GatheredFrom { get; set; } = string.Empty;

    /// <summary>Log name from which the event was gathered.</summary>
    public string GatheredLogName { get; set; } = string.Empty;

    /// <summary>Amount of provider data materialized for this snapshot.</summary>
    public EventReadMode ReadMode { get; }

    /// <summary>Whether the query read this event from a live channel or an offline event-log file.</summary>
    public EventLogQuerySourceKind QuerySourceKind { get; internal set; }

    /// <summary>
    /// Gets or sets what <see cref="EventLogFileQuery.RuleFilter"/> decided, or null when it was not asked or not certain.
    /// An event with the value false has no XML and no data.
    /// </summary>
    internal bool? IsUsedByRule { get; set; }

    private static string LevelToDisplayName(byte? level) {
        return level switch {
            0 => "Log Always",
            1 => "Critical",
            2 => "Error",
            3 => "Warning",
            4 => "Information",
            5 => "Verbose",
            _ => level?.ToString() ?? string.Empty
        };
    }
}

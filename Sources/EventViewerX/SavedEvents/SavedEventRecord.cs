using EventViewerX.Native;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace EventViewerX;

/// <summary>
/// Parser-neutral saved event preserving identity, three core source fields, raw payload, and message fidelity.
/// Provider-formatted messages may be unavailable when provider resources or Windows rendering APIs are absent.
/// </summary>
public sealed class SavedEventRecord {
    /// <summary>Provider that emitted the event.</summary>
    public string ProviderName { get; set; } = string.Empty;
    /// <summary>Native event identifier.</summary>
    public int EventId { get; set; }
    /// <summary>Optional qualifiers for the event identifier.</summary>
    public ushort? Qualifiers { get; set; }
    /// <summary>Optional security identifier text from System/Security.</summary>
    public string? UserId { get; set; }
    /// <summary>Record identifier within the original channel.</summary>
    public long? RecordId { get; set; }
    /// <summary>Original source channel.</summary>
    public string Channel { get; set; } = string.Empty;
    /// <summary>Computer that emitted the event.</summary>
    public string Computer { get; set; } = string.Empty;
    /// <summary>UTC source-event timestamp.</summary>
    public DateTime TimeCreatedUtc { get; set; }
    /// <summary>Optional provider GUID.</summary>
    public Guid? ProviderId { get; set; }
    /// <summary>Optional event version.</summary>
    public byte? Version { get; set; }
    /// <summary>Optional event level.</summary>
    public byte? Level { get; set; }
    /// <summary>Optional event task.</summary>
    public int? Task { get; set; }
    /// <summary>Optional event opcode.</summary>
    public short? Opcode { get; set; }
    /// <summary>Optional event keywords.</summary>
    public long? Keywords { get; set; }
    /// <summary>Optional process identifier.</summary>
    public int? ProcessId { get; set; }
    /// <summary>Optional thread identifier.</summary>
    public int? ThreadId { get; set; }
    /// <summary>Optional activity identifier.</summary>
    public Guid? ActivityId { get; set; }
    /// <summary>Optional related activity identifier.</summary>
    public Guid? RelatedActivityId { get; set; }
    /// <summary>Raw event XML when the parser can preserve it.</summary>
    public string RawXml { get; set; } = string.Empty;
    /// <summary>Named event payload values.</summary>
    public IReadOnlyDictionary<string, string> Data { get; set; } =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    /// <summary>Provider-formatted message when available.</summary>
    public string Message { get; set; } = string.Empty;
    /// <summary>Culture used to render Message, when known.</summary>
    public string MessageCulture { get; set; } = string.Empty;
    /// <summary>Explicit message-rendering fidelity.</summary>
    public EventMessageRenderStatus MessageRenderStatus { get; set; } =
        EventMessageRenderStatus.MessageResourceUnavailable;
    /// <summary>Platform or provider error code for failed rendering.</summary>
    public int MessageRenderErrorCode { get; set; }
    /// <summary>Whether the parser recovered this record from a damaged region.</summary>
    public bool Recovered { get; set; }
    /// <summary>Optional byte offset of this record in the source container.</summary>
    public long? FileOffset { get; set; }

    /// <summary>
    /// Set by our own reader when the engine called it. Nothing changes the record any more, and its data has
    /// no empty names. The data is empty when <see cref="EventObject"/> reads the same values from the XML.
    /// </summary>
    internal bool IsFinal { get; set; }

    /// <summary>Set by our own reader when a rule filter already needed the event and rejected it.</summary>
    internal EventObject? RejectedEvent { get; set; }

    /// <summary>Set by our own reader when a rule filter accepted this event.</summary>
    internal bool IsAcceptedByRule { get; set; }

    /// <summary>Creates an event with the values of this record, as if it had been read from a saved file.</summary>
    /// <param name="sourcePath">File or computer to show as the place the event was read from.</param>
    /// <param name="readMode">Parts of the event to take over. The data comes from <see cref="Data"/> and <see cref="RawXml"/>.</param>
    public EventObject ToEventObject(string sourcePath, EventReadMode readMode = EventReadMode.Full) =>
        ToEventObject(sourcePath, readMode, messageFile: null);

    internal EventObject ToEventObject(string sourcePath, EventReadMode readMode, EventMessageFile? messageFile, System.Globalization.CultureInfo? language = null, System.Globalization.CultureInfo? fallbackLanguage = null) {
        if (RejectedEvent != null) {
            return RejectedEvent;
        }
        Validate();
        var metadata = new NativeEventMetadata(
            ProviderName,
            ProviderId,
            EventId,
            Qualifiers,
            Level,
            Task,
            Opcode,
            Keywords,
            // Events from Windows have local times too.
            TimeCreatedUtc.ToLocalTime(),
            RecordId,
            ActivityId,
            RelatedActivityId,
            ProcessId,
            ThreadId,
            Channel,
            Computer,
            userId: !string.IsNullOrEmpty(UserId) && RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? GetSecurityIdentifier(UserId!)
                : null,
            Version,
            userIdText: UserId);
        EventProviderMessages? texts = Message.Length == 0 && readMode is EventReadMode.Message or EventReadMode.StructuredDataAndMessage or EventReadMode.Full
            ? messageFile?.Find(ProviderName, ProviderId, Computer, (language ?? System.Globalization.CultureInfo.CurrentUICulture).Name, fallbackLanguage?.Name, EventId, Version, Qualifiers) : null;
        // A reader can return this record again for a query with another file or language, so it stays as it is.
        (string messageText, string? messageCulture, EventMessageRenderStatus status, int errorCode) = (Message, MessageCulture, MessageRenderStatus, MessageRenderErrorCode);
        if (texts?.Format(EventId, Version, Qualifiers, texts.Has(EventId, Version, Qualifiers) ? EventMessageFile.ReadValues(RawXml) : Array.Empty<string>()) is { } text) {
            messageText = text;
            messageCulture = texts.Culture;
            // Without the XML, the places in the text have no values, and the event is not shown completely.
            if (!string.IsNullOrEmpty(RawXml) || !texts.NeedsValues(EventId, Version, Qualifiers)) {
                (status, errorCode) = (EventMessageRenderStatus.Rendered, 0);
            }
        }
        var message = new NativeEventMessage(
            metadata,
            messageText,
            levelDisplayName: Name(texts?.Levels, Level),
            taskDisplayName: Name(texts?.Tasks, Task),
            opcodeDisplayName: Name(texts?.Opcodes, Opcode),
            keywordDisplayNames: texts == null || Keywords is not { } keywords ? Array.Empty<string>()
                : texts.Keywords.Where(pair => pair.Key != 0 && (keywords & pair.Key) == pair.Key).Select(static pair => pair.Value).ToArray(),
            bookmark: null,
            messageCulture,
            status,
            errorCode);
        var structured = new NativeEventStructured(
            metadata,
            RawXml,
            Array.Empty<EventPropertyValue>(),
            bookmark: null);
        EventObject result = readMode switch {
            EventReadMode.Metadata => new EventObject(metadata, sourcePath, sourcePath),
            EventReadMode.Message => new EventObject(message, sourcePath, sourcePath),
            EventReadMode.StructuredData => new EventObject(structured, sourcePath, sourcePath),
            EventReadMode.RawXml => new EventObject(metadata, RawXml, null, sourcePath, sourcePath),
            EventReadMode.StructuredDataAndMessage => new EventObject(
                new NativeEventFull(message, structured), sourcePath, sourcePath, readMode),
            EventReadMode.Full => new EventObject(new NativeEventFull(message, structured), sourcePath, sourcePath),
            _ => throw new ArgumentOutOfRangeException(nameof(readMode))
        };
        bool readsStructuredData = readMode is EventReadMode.StructuredData or EventReadMode.StructuredDataAndMessage or EventReadMode.Full or EventReadMode.RawXml;
        if (readsStructuredData && (readMode == EventReadMode.Full || !string.IsNullOrEmpty(RawXml))) {
            // XML projection retains derived fields and attachments before parser values overlay it.
            if (IsFinal) {
                result.OverlaySavedPayload(Data);
            } else {
                result.AddSavedPayload(Data);
            }
        } else if (readsStructuredData) {
            result.InitializeSavedPayload(Data);
        }
        result.QuerySourceKind = EventLogQuerySourceKind.File;
        result.IsUsedByRule = IsAcceptedByRule ? true : null;
        return result;
    }

    private static string Name(Dictionary<long, string>? names, long? value) =>
        names != null && value is { } number && names.TryGetValue(number, out string? name) ? name : string.Empty;

    // Neighboring events mostly have the same user, and Windows has to parse the text.
    private static SecurityIdentifier? _lastUserId;

#if NET8_0_OR_GREATER
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
#endif
    private static SecurityIdentifier? GetSecurityIdentifier(string text) {
        SecurityIdentifier? last = _lastUserId;
        if (last == null || last.Value != text) {
            try {
                _lastUserId = last = new SecurityIdentifier(text);
            } catch (ArgumentException) {
                // A damaged record can hold an impossible SID. The event keeps its text, and the file is read on.
                return null;
            }
        }
        return last;
    }

    private void Validate() {
        ProviderName = ProviderName?.Trim() ?? string.Empty;
        Channel = Channel?.Trim() ?? string.Empty;
        Computer = Computer?.Trim() ?? string.Empty;
        RawXml ??= string.Empty;
        Message ??= string.Empty;
        MessageCulture ??= string.Empty;
        if (EventId < 0) {
            throw new InvalidDataException("Saved event ID cannot be negative.");
        }
        if (TimeCreatedUtc == default) {
            throw new InvalidDataException("Saved event timestamp is required.");
        }
        if (!Enum.IsDefined(typeof(EventMessageRenderStatus), MessageRenderStatus)) {
            throw new InvalidDataException("Saved event message-render status is not supported.");
        }
        if (Data == null || !IsFinal && Data.Any(static item => string.IsNullOrWhiteSpace(item.Key))) {
            throw new InvalidDataException("Saved event data keys cannot be null or empty.");
        }
    }
}

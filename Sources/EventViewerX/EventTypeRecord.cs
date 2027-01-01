using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;

namespace EventViewerX;

/// <summary>
/// Typed event projection with common event metadata and the original event snapshot.
/// </summary>
#if NET8_0_OR_GREATER
[System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembers(
    System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicProperties |
    System.Diagnostics.CodeAnalysis.DynamicallyAccessedMemberTypes.PublicFields)]
#endif
public class EventTypeRecord {
    /// <summary>
    /// Gets the detailed event snapshot used to build this rule result.
    /// </summary>
    public EventObject SourceEvent { get; protected set; } = null!;

    /// <summary>
    /// Whether another record of the same event can differ, because a property comes from Windows or the directory.
    /// Nobody knows it of a type that another program registered, so there it counts as true.
    /// </summary>
    internal virtual bool UsesLookups => GetType().Assembly != typeof(EventTypeRecord).Assembly;

    /// <summary>
    /// Identifier of the event.
    /// </summary>
    public int EventId { get; }

    /// <summary>
    /// Record identifier of the event.
    /// </summary>
    public long? RecordId { get; }

    /// <summary>
    /// Source machine from which the event was gathered.
    /// </summary>
    public string MachineName { get; }

    /// <summary>
    /// Log name where the event originated.
    /// </summary>
    public string SourceLogName { get; }

    /// <summary>Channel or file container from which the event was read.</summary>
    public string ContainerLogName { get; }

    /// <summary>Computer that originally emitted the event.</summary>
    public string SourceComputer { get; }

    /// <summary>Collector or direct query target from which the event was retrieved.</summary>
    public string CollectorComputer { get; }

    /// <summary>
    /// Name of the rule type handling the event.
    /// </summary>
    public string TypeName { get; protected set; } = string.Empty;

    /// <summary>Time at which the source event was created.</summary>
    public DateTime TimeCreated => SourceEvent.TimeCreated;

    /// <summary>Provider that emitted the source event.</summary>
    public string ProviderName => SourceEvent.ProviderName;

    /// <summary>Native Windows event severity level.</summary>
    public Level? Level => SourceEvent.Level.HasValue
        ? (EventViewerX.Level?)SourceEvent.Level.Value
        : null;

    /// <summary>Rendered source-event message.</summary>
    public string Message => SourceEvent.Message;

    private static readonly Dictionary<string, string> OperationTypeLookup = new() {
        { "%%14674", "Value Added" },
        { "%%14675", "Value Deleted" },
        { "%%14676", "Unknown" }
    };

    /// <summary>
    /// Creates a typed projection of an <see cref="EventObject"/> for rule processing and serialization.
    /// </summary>
    /// <param name="eventObject">Full event wrapper to down-sample.</param>
    public EventTypeRecord(EventObject eventObject) {
        SourceEvent = eventObject ?? throw new ArgumentNullException(nameof(eventObject));
        EventId = SourceEvent.Id;
        RecordId = SourceEvent.RecordId;
        MachineName = SourceEvent.MachineName;
        SourceLogName = SourceEvent.OriginalLogName;
        ContainerLogName = SourceEvent.ContainerLogName;
        SourceComputer = SourceEvent.SourceComputer;
        CollectorComputer = SourceEvent.CollectorComputer;
    }

    internal static string ConvertToObjectAffected(EventObject eventObject) {
        if (eventObject.Data.TryGetValue("TargetUserName", out var targetUserName)) {
            if (eventObject.Data.TryGetValue("TargetDomainName", out var targetDomainName)) {
                return targetDomainName + "\\" + targetUserName;
            }

            return targetUserName;
        }

        return string.Empty;
    }

    internal static string ConvertToSamAccountName(EventObject eventObject) {
        return eventObject.Data.TryGetValue("SamAccountName", out var samAccountName)
            ? samAccountName
            : string.Empty;
    }

    internal string ConvertFromOperationType(string s) {
        if (OperationTypeLookup.ContainsKey(s)) {
            return OperationTypeLookup[s];
        }

        // Only a changed attribute has an operation of its own. The other events are the operation.
        return SourceEvent.Id switch {
            DirectoryObjectCreatedEventId => "Object Created",
            DirectoryObjectMovedEventId => "Object Moved",
            DirectoryObjectDeletedEventId => "Object Deleted",
            _ => "Unknown Operation"
        };
    }

    // Windows writes the message text in the language of the machine that reads it, so rules go by event ID.
    internal const int DirectoryObjectCreatedEventId = 5137;
    internal const int DirectoryObjectMovedEventId = 5139;
    internal const int DirectoryObjectDeletedEventId = 5141;

    /// <summary>A move records its old and new location in fields of its own. Other changes keep the current value.</summary>
    internal string ValueWhenMoved(string currentValue, string movedField) =>
        SourceEvent.Id == DirectoryObjectMovedEventId ? SourceEvent.GetValueFromDataDictionary(movedField) : currentValue;

    /// <summary>Names the account options in a value such as "0x15". Text that isn't such a value stays as it is.</summary>
    internal static string TranslateUacValue(string value) {
        string text = WithoutPlaceholder(value);
        return UserAccountControlValueNormalizer.TryParse(text, out long mask)
            ? string.Join(", ", UserAccountControlValueNormalizer.AccountDatabaseFlags.Where(flag => (mask & flag.Key) != 0).Select(static flag => flag.Value))
            : text;
    }

    // The texts msobjs.dll gives these codes in account events.
    private static readonly Dictionary<string, string> AccountValueLookup = new(StringComparer.Ordinal) {
        { "%%1792", "<value changed, but not displayed>" },
        { "%%1793", "<value not set>" },
        { "%%1794", "<never>" },
        { "%%1797", "All" }
    };

    /// <summary>Replaces the %%1793-style codes of account events with the text Windows shows for them.</summary>
    internal static string TranslateAccountValue(string value) =>
        value != null && AccountValueLookup.TryGetValue(value.Trim(), out string? text) ? text : value!;

    /// <summary>Windows writes a dash for a value it didn't record.</summary>
    internal static string WithoutPlaceholder(string? value) => value?.Trim() is { } text && text != "-" ? text : string.Empty;
}

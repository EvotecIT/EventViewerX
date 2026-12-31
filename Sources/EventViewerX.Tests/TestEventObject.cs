using System.Collections.Generic;
using System.Security.Principal;
using EventViewerX.Native;

namespace EventViewerX.Tests;

/// <summary>The values of an event that no log contains. A test overrides the ones it is about.</summary>
internal abstract class TestEventRecord {
    public virtual string ProviderName => "TestProvider";
    public virtual string LogName => "Security";
    public virtual string MachineName => Environment.MachineName;
    public virtual int Id => 0;
    public virtual byte? Level => 4;
    public virtual int? Task => null;
    public virtual long? Keywords => null;
    public virtual IReadOnlyList<string> KeywordsDisplayNames => Array.Empty<string>();
    public virtual short? Opcode => 0;
    public virtual string OpcodeDisplayName => string.Empty;
    public virtual string TaskDisplayName => string.Empty;
    public virtual Guid? ActivityId => null;
    public virtual Guid? RelatedActivityId => null;
    public virtual int? ProcessId => 1;
    public virtual int? ThreadId => 1;
    public virtual string LevelDisplayName => "Information";
    public virtual DateTime? TimeCreated => DateTime.UtcNow;
    public virtual long? RecordId => 1;
    public virtual byte? Version => 0;
    public virtual SecurityIdentifier? UserId => null;
    public virtual EventBookmark? Bookmark => null;
    public virtual string FormatDescription() => string.Empty;
    public virtual string ToXml() => "<Event></Event>";

    internal NativeEventMetadata Metadata => new(
        ProviderName, providerId: null, Id, qualifiers: null, Level, Task, Opcode, Keywords, TimeCreated ?? DateTime.MinValue,
        RecordId, ActivityId, RelatedActivityId, ProcessId, ThreadId, LogName, MachineName, UserId, Version);
}

/// <summary>An event with the values of a <see cref="TestEventRecord"/> that its read mode includes.</summary>
internal sealed class TestEventObject : EventObject {
    internal TestEventObject(
        TestEventRecord record,
        string queriedMachine,
        EventReadMode readMode = EventReadMode.Full,
        bool includeBookmark = false)
        : base(
            record.Metadata,
            readMode,
            queriedMachine,
            record.LogName,
            HasMessage(readMode) ? record.FormatDescription() : string.Empty,
            string.Empty,
            HasMessage(readMode) ? EventMessageRenderStatus.Rendered : EventMessageRenderStatus.NotRequested,
            0,
            includeBookmark ? record.Bookmark : null,
            Array.Empty<EventPropertyValue>(),
            HasMessage(readMode) ? record.LevelDisplayName : string.Empty,
            HasMessage(readMode) ? record.TaskDisplayName : string.Empty,
            HasMessage(readMode) ? record.OpcodeDisplayName : string.Empty,
            HasMessage(readMode) ? record.KeywordsDisplayNames : Array.Empty<string>(),
            HasXml(readMode) ? record.ToXml() : string.Empty,
            HasXml(readMode),
            readMode == EventReadMode.Full) {
    }

    private static bool HasMessage(EventReadMode mode) =>
        mode is EventReadMode.Message or EventReadMode.Full or EventReadMode.StructuredDataAndMessage;

    private static bool HasXml(EventReadMode mode) =>
        mode is EventReadMode.StructuredData or EventReadMode.RawXml or EventReadMode.Full or EventReadMode.StructuredDataAndMessage;
}

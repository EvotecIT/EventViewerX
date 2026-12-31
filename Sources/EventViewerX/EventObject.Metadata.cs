using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Principal;
using EventViewerX.Native;

namespace EventViewerX;

public partial class EventObject {
    internal EventObject(
        NativeEventMetadata metadata,
        string queriedMachine,
        string containerLog)
        : this(
            metadata,
            bookmark: null,
            queriedMachine,
            containerLog) {
    }

    internal EventObject(
        NativeEventMetadata metadata,
        EventBookmark? bookmark,
        string queriedMachine,
        string containerLog)
        : this(
            metadata,
            EventReadMode.Metadata,
            queriedMachine,
            containerLog,
            string.Empty,
            string.Empty,
            EventMessageRenderStatus.NotRequested,
            0,
            bookmark,
            Array.Empty<EventPropertyValue>(),
            LevelToDisplayName(metadata.Level),
            string.Empty,
            string.Empty,
            Array.Empty<string>(),
            string.Empty,
            parsePayload: false,
            includeAttachments: false) {
    }

    internal EventObject(
        NativeEventMessage message,
        string queriedMachine,
        string containerLog)
        : this(
            message.Metadata,
            EventReadMode.Message,
            queriedMachine,
            containerLog,
            message.Message,
            message.CultureName,
            message.RenderStatus,
            message.RenderErrorCode,
            message.Bookmark,
            Array.Empty<EventPropertyValue>(),
            message.LevelDisplayName,
            message.TaskDisplayName,
            message.OpcodeDisplayName,
            message.KeywordDisplayNames,
            string.Empty,
            parsePayload: false,
            includeAttachments: false) {
    }

    internal EventObject(
        NativeEventStructured structured,
        string queriedMachine,
        string containerLog)
        : this(
            structured.Metadata,
            EventReadMode.StructuredData,
            queriedMachine,
            containerLog,
            string.Empty,
            string.Empty,
            EventMessageRenderStatus.NotRequested,
            0,
            structured.Bookmark,
            structured.Properties,
            LevelToDisplayName(structured.Metadata.Level),
            string.Empty,
            string.Empty,
            Array.Empty<string>(),
            structured.Xml,
            parsePayload: true,
            includeAttachments: false) {
    }

    internal EventObject(
        NativeEventMetadata metadata,
        string xml,
        EventBookmark? bookmark,
        string queriedMachine,
        string containerLog)
        : this(
            metadata,
            EventReadMode.RawXml,
            queriedMachine,
            containerLog,
            string.Empty,
            string.Empty,
            EventMessageRenderStatus.NotRequested,
            0,
            bookmark,
            Array.Empty<EventPropertyValue>(),
            LevelToDisplayName(metadata.Level),
            string.Empty,
            string.Empty,
            Array.Empty<string>(),
            xml,
            parsePayload: true,
            includeAttachments: false) {
    }

    internal EventObject(
        NativeEventFull full,
        string queriedMachine,
        string containerLog)
        : this(
            full,
            queriedMachine,
            containerLog,
            EventReadMode.Full) {
    }

    internal EventObject(
        NativeEventFull full,
        string queriedMachine,
        string containerLog,
        EventReadMode readMode)
        : this(
            full.Message.Metadata,
            readMode,
            queriedMachine,
            containerLog,
            full.Message.Message,
            full.Message.CultureName,
            full.Message.RenderStatus,
            full.Message.RenderErrorCode,
            full.Structured.Bookmark,
            full.Structured.Properties,
            full.Message.LevelDisplayName,
            full.Message.TaskDisplayName,
            full.Message.OpcodeDisplayName,
            full.Message.KeywordDisplayNames,
            full.Structured.Xml,
            parsePayload: true,
            includeAttachments: readMode == EventReadMode.Full) {

        if (readMode != EventReadMode.Full &&
            readMode != EventReadMode.StructuredDataAndMessage) {
            throw new ArgumentOutOfRangeException(
                nameof(readMode),
                readMode,
                "A full native projection requires Full or StructuredDataAndMessage mode.");
        }
    }

    internal EventObject(
        NativeEventMetadata metadata,
        EventReadMode readMode,
        string queriedMachine,
        string containerLog,
        string message,
        string messageCulture,
        EventMessageRenderStatus messageRenderStatus,
        int messageRenderErrorCode,
        EventBookmark? bookmark,
        IReadOnlyList<EventPropertyValue> properties,
        string levelDisplayName,
        string taskDisplayName,
        string opcodeDisplayName,
        IReadOnlyList<string> keywordDisplayNames,
        string xml,
        bool parsePayload,
        bool includeAttachments) {

        ReadMode = readMode;
        QueriedMachine = queriedMachine ?? string.Empty;
        _payloadParsingEnabled = parsePayload;
        _includeAttachments = includeAttachments;
        _message = message;
        MessageCulture = messageCulture;
        MessageRenderStatus = messageRenderStatus;
        MessageRenderErrorCode = messageRenderErrorCode;
        Id = metadata.Id;
        Qualifiers = metadata.Qualifiers?.ToString(CultureInfo.InvariantCulture);
        RecordId = metadata.RecordId;
        TimeCreated = metadata.TimeCreated;
        ProviderName = metadata.ProviderName;
        ProviderId = metadata.ProviderId;
        MachineName = metadata.MachineName;
        LogName = metadata.LogName;
        Level = metadata.Level;
        Keywords = metadata.Keywords;
        Task = metadata.Task;
        Opcode = metadata.Opcode;
        ProcessId = metadata.ProcessId;
        ThreadId = metadata.ThreadId;
        ActivityId = metadata.ActivityId;
        RelatedActivityId = metadata.RelatedActivityId;
        UserId = metadata.UserId;
        UserIdText = metadata.UserIdText;
        Version = metadata.Version;
        Bookmark = bookmark;
        Properties = properties;
        MatchedQueryIds = Array.Empty<int>();
        TaskDisplayName = taskDisplayName;
        OpcodeDisplayName = opcodeDisplayName;
        KeywordsDisplayNames = keywordDisplayNames;
        LevelDisplayName = string.IsNullOrEmpty(levelDisplayName) ? LevelToDisplayName(Level) : levelDisplayName;
        ContainerLog = string.IsNullOrEmpty(containerLog)
            ? LogName
            : containerLog;
        GatheredFrom = string.IsNullOrEmpty(QueriedMachine) ? Environment.MachineName : QueriedMachine;
        GatheredLogName = ContainerLog;
        XMLData = xml;

    }
}

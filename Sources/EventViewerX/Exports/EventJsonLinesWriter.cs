using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace EventViewerX.Exports;

internal sealed class EventJsonLinesWriter : IEventExportWriter {
    private readonly Stream _stream;
    // The JSON writer flushes its stream after every event, so it must not get the file: that would write each event to disk.
    private readonly MemoryStream _line = new(4096);
    private readonly List<string> _dataKeys = new();
    private readonly Utf8JsonWriter _writer;

    internal EventJsonLinesWriter(Stream stream) {
        _stream = stream;
        _writer = new Utf8JsonWriter(_line, new JsonWriterOptions {
            Indented = false,
            SkipValidation = false
        });
    }

    public void Write(EventObject eventObject) {
        _writer.WriteStartObject();
        if (eventObject.TimeCreated != DateTime.MinValue) {
            _writer.WriteString("timeCreated", eventObject.TimeCreated.ToUniversalTime());
        }
        if (eventObject.RecordId.HasValue) _writer.WriteNumber("recordId", eventObject.RecordId.Value);
        _writer.WriteNumber("id", eventObject.Id);
        _writer.WriteString("providerName", eventObject.ProviderName);
        _writer.WriteString("machineName", eventObject.MachineName);
        _writer.WriteString("logName", eventObject.LogName);
        if (eventObject.Level.HasValue) _writer.WriteNumber("level", eventObject.Level.Value);
        _writer.WriteString("levelDisplayName", eventObject.LevelDisplayName);
        if (eventObject.Task.HasValue) _writer.WriteNumber("task", eventObject.Task.Value);
        _writer.WriteString("taskDisplayName", eventObject.TaskDisplayName);
        if (eventObject.Opcode.HasValue) _writer.WriteNumber("opcode", eventObject.Opcode.Value);
        _writer.WriteString("opcodeDisplayName", eventObject.OpcodeDisplayName);
        if (eventObject.Keywords.HasValue) _writer.WriteNumber("keywords", eventObject.Keywords.Value);
        _writer.WritePropertyName("keywordDisplayNames");
        EventJsonFields.WriteStrings(_writer, eventObject.KeywordsDisplayNames);
        if (eventObject.ProcessId.HasValue) _writer.WriteNumber("processId", eventObject.ProcessId.Value);
        if (eventObject.ThreadId.HasValue) _writer.WriteNumber("threadId", eventObject.ThreadId.Value);
        if (eventObject.UserIdText != null) _writer.WriteString("userId", eventObject.UserIdText);
        _writer.WriteString("messageCulture", eventObject.MessageCulture);
        _writer.WriteString("messageRenderStatus", eventObject.MessageRenderStatus.ToString());
        _writer.WriteNumber("messageRenderErrorCode", eventObject.MessageRenderErrorCode);
        _writer.WriteString("message", eventObject.Message);
        _writer.WritePropertyName("properties");
        EventJsonFields.WriteProperties(_writer, eventObject.Properties);
        _writer.WritePropertyName("data");
        EventJsonFields.WriteData(_writer, eventObject.Data, _dataKeys);
        _writer.WritePropertyName("attachments");
        EventJsonFields.WriteAttachments(_writer, eventObject.Attachments);
        _writer.WriteString("xml", eventObject.XMLData);
        _writer.WriteEndObject();
        _writer.Flush();
        _line.WriteByte((byte)'\n');
        _stream.Write(_line.GetBuffer(), 0, checked((int)_line.Length));
        _line.SetLength(0);
        _writer.Reset(_line);
    }

    public void Complete() {
        _stream.Flush();
    }

    public void Dispose() {
        _writer.Dispose();
        _line.Dispose();
    }
}

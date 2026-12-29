using System;

namespace EventViewerX.Native;

/// <summary>What a thread can prepare of an event with its message.</summary>
internal readonly struct MessagePart {
    internal MessagePart(
        NativeEventMetadata metadata,
        WindowsEventMessageRenderer.PreparedMessage message) {

        Metadata = metadata;
        Message = message;
    }

    internal NativeEventMetadata Metadata { get; }
    internal WindowsEventMessageRenderer.PreparedMessage Message { get; }
}

/// <summary>What a thread can prepare of an event with its message and data.</summary>
internal readonly struct FullPart {
    internal FullPart(MessagePart message, NativeEventStructured structured) {
        Message = message;
        Structured = structured;
    }

    internal MessagePart Message { get; }
    internal NativeEventStructured Structured { get; }
}

/// <summary>Prepares messages for queries and subscriptions.</summary>
internal sealed class MessagePartRenderer : IWindowsEventPartRenderer<MessagePart> {
    private readonly WindowsEventSystemRenderer _system;
    private readonly WindowsEventMessageRenderer _message;
    private readonly bool _includeBookmark;

    /// <summary>Owns the message renderer from here on, also when this constructor fails.</summary>
    internal MessagePartRenderer(WindowsEventMessageRenderer message, bool includeBookmark) {
        _message = message;
        _includeBookmark = includeBookmark;
        try {
            _system = new WindowsEventSystemRenderer();
        } catch {
            message.Dispose();
            throw;
        }
    }

    public MessagePart Render(IntPtr eventHandle) {
        NativeEventMetadata metadata = _system.Render(eventHandle);
        return new MessagePart(metadata, _message.Prepare(eventHandle, metadata, _includeBookmark));
    }

    public void Dispose() {
        _message.Dispose();
        _system.Dispose();
    }
}

/// <summary>Prepares messages and event data for queries and subscriptions.</summary>
internal sealed class FullPartRenderer : IWindowsEventPartRenderer<FullPart> {
    private readonly MessagePartRenderer _message;
    private readonly WindowsEventPayloadRenderer _payload;
    private readonly bool _includeBookmark;

    internal FullPartRenderer(WindowsEventMessageRenderer message, bool includeBookmark) {
        _message = new MessagePartRenderer(message, includeBookmark: false);
        _includeBookmark = includeBookmark;
        try {
            _payload = new WindowsEventPayloadRenderer();
        } catch {
            _message.Dispose();
            throw;
        }
    }

    public FullPart Render(IntPtr eventHandle) {
        MessagePart message = _message.Render(eventHandle);
        return new FullPart(message, _payload.Render(eventHandle, message.Metadata, _includeBookmark));
    }

    public void Dispose() {
        _payload.Dispose();
        _message.Dispose();
    }
}

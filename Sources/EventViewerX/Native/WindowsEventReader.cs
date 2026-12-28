using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace EventViewerX.Native;

internal static class WindowsEventReader {
    internal static IEnumerable<EventObject> Read(
        NativeEventQuery query,
        EventReadMode readMode,
        string queriedMachine,
        string containerLog,
        CancellationToken cancellationToken,
        Action? queryOpened = null) {

        bool includeMessageResources = readMode is
            EventReadMode.Message or
            EventReadMode.Full or
            EventReadMode.StructuredDataAndMessage;
        using WindowsEventFileQueryLease fileQuery =
            includeMessageResources
                ? WindowsEventFileQueryLease
                    .AcquireWithMessageResources(query, cancellationToken)
                : WindowsEventFileQueryLease.Acquire(query, cancellationToken);
        query = fileQuery.Query;
        switch (readMode) {
            case EventReadMode.Metadata:
                foreach (EventObject eventObject in ReadMetadataEvents(
                             query,
                             queriedMachine,
                             containerLog,
                             cancellationToken,
                             queryOpened)) {
                    yield return eventObject;
                }
                break;
            case EventReadMode.Message:
                foreach (NativeEventMessage message in ReadMessagesIterator(
                             query,
                             cancellationToken,
                             queryOpened)) {
                    yield return new EventObject(message, queriedMachine, containerLog);
                }
                break;
            case EventReadMode.StructuredData:
                foreach (NativeEventStructured structured in ReadStructuredIterator(
                             query,
                             cancellationToken,
                             queryOpened)) {
                    yield return new EventObject(structured, queriedMachine, containerLog);
                }
                break;
            case EventReadMode.RawXml:
                foreach (EventObject eventObject in ReadRawXml(
                             query,
                             queriedMachine,
                             containerLog,
                             cancellationToken,
                             queryOpened)) {
                    yield return eventObject;
                }
                break;
            case EventReadMode.Full:
            case EventReadMode.StructuredDataAndMessage:
                foreach (NativeEventFull full in ReadFullIterator(
                             query,
                             cancellationToken,
                             queryOpened)) {
                    yield return new EventObject(full, queriedMachine, containerLog, readMode);
                }
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(readMode), readMode, "Unsupported event read mode.");
        }
    }

    internal static IEnumerable<NativeEventMetadata> ReadMetadata(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        return ReadMetadataIterator(query, cancellationToken);
    }

    private static IEnumerable<NativeEventMetadata> ReadMetadataIterator(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        using var renderer = new WindowsEventSystemRenderer();
        foreach (NativeEventMetadata metadata in ReadEvents(
                     query,
                     cancellationToken,
                     renderer.Render)) {
            yield return metadata;
        }
    }

    private static IEnumerable<EventObject> ReadMetadataEvents(
        NativeEventQuery query,
        string queriedMachine,
        string containerLog,
        CancellationToken cancellationToken,
        Action? queryOpened = null) {

        using var systemRenderer = new WindowsEventSystemRenderer();
        using var bookmarkRenderer = query.IncludeBookmark
            ? new WindowsEventBookmarkRenderer()
            : null;
        foreach (EventObject eventObject in ReadEvents(
                     query,
                     cancellationToken,
                     eventHandle => new EventObject(
                         systemRenderer.Render(eventHandle),
                         bookmarkRenderer?.Render(eventHandle),
                         queriedMachine,
                         containerLog),
                     queryOpened)) {
            yield return eventObject;
        }
    }

    internal static IEnumerable<NativeEventMessage> ReadMessages(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        return ReadMessagesIterator(query, cancellationToken);
    }

    internal static IEnumerable<NativeEventStructured> ReadStructured(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        return ReadStructuredIterator(query, cancellationToken);
    }

    internal static IEnumerable<NativeEventFull> ReadFull(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        return ReadFullIterator(query, cancellationToken);
    }

    internal static IEnumerable<string> ReadXml(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        return ReadXmlIterator(query, cancellationToken);
    }

    private static IEnumerable<EventObject> ReadRawXml(
        NativeEventQuery query,
        string queriedMachine,
        string containerLog,
        CancellationToken cancellationToken,
        Action? queryOpened = null) {

        using var systemRenderer = new WindowsEventSystemRenderer();
        using var xmlRenderer = new WindowsEventXmlRenderer();
        using var bookmarkRenderer = query.IncludeBookmark
            ? new WindowsEventBookmarkRenderer()
            : null;
        foreach (EventObject eventObject in ReadEvents(
                     query,
                     cancellationToken,
                     eventHandle => new EventObject(
                         systemRenderer.Render(eventHandle),
                         xmlRenderer.Render(eventHandle),
                         bookmarkRenderer?.Render(eventHandle),
                         queriedMachine,
                         containerLog),
                     queryOpened)) {
            yield return eventObject;
        }
    }

    internal static long CopyXml(
        NativeEventQuery query,
        Stream destination,
        long maxEvents,
        CancellationToken cancellationToken) {

        if (destination == null) {
            throw new ArgumentNullException(nameof(destination));
        }

        using WindowsEventFileQueryLease fileQuery =
            WindowsEventFileQueryLease.Acquire(query, cancellationToken);
        query = fileQuery.Query;
        long count = 0;
        using var renderer = new WindowsEventXmlRenderer();
        using var events = new WindowsEventHandleEnumerator(query, cancellationToken);
        while ((maxEvents == 0 || count < maxEvents) && events.MoveNext()) {
            renderer.Write(events.Current, destination);
            count++;
        }
        return count;
    }

    private static IEnumerable<string> ReadXmlIterator(
        NativeEventQuery query,
        CancellationToken cancellationToken) {

        using WindowsEventFileQueryLease fileQuery =
            WindowsEventFileQueryLease.Acquire(query, cancellationToken);
        query = fileQuery.Query;
        using var renderer = new WindowsEventXmlRenderer();
        foreach (string xml in ReadEvents(
                     query,
                     cancellationToken,
                     renderer.Render)) {
            yield return xml;
        }
    }

    private static IEnumerable<NativeEventMessage> ReadMessagesIterator(
        NativeEventQuery query,
        CancellationToken cancellationToken,
        Action? queryOpened = null) {

        using var systemRenderer = new WindowsEventSystemRenderer();
        using var messageRenderer = new WindowsEventMessageRenderer(
            query.Session,
            query.PublisherMetadataPath,
            query.MessageLocale,
            query.FallbackMessageLocale,
            !query.RemoteMessageText);
        foreach (NativeEventMessage message in ReadEvents(
                     query,
                     cancellationToken,
                     eventHandle => {
                         NativeEventMetadata metadata =
                             systemRenderer.Render(eventHandle);
                         return messageRenderer.Render(
                             eventHandle,
                             metadata,
                             query.IncludeBookmark);
                     },
                     () => new MessagePartRenderer(messageRenderer.CreateForPreparation(), query.IncludeBookmark),
                     (eventHandle, part) => messageRenderer.Render(
                         eventHandle,
                         part.Metadata,
                         query.IncludeBookmark,
                         part.Message),
                     queryOpened)) {
            yield return message;
        }
    }

    private static IEnumerable<NativeEventStructured> ReadStructuredIterator(
        NativeEventQuery query,
        CancellationToken cancellationToken,
        Action? queryOpened = null) {

        using var systemRenderer = new WindowsEventSystemRenderer();
        using var payloadRenderer = new WindowsEventPayloadRenderer();
        foreach (NativeEventStructured structured in ReadEvents(
                     query,
                     cancellationToken,
                     eventHandle => {
                         NativeEventMetadata metadata =
                             systemRenderer.Render(eventHandle);
                         return payloadRenderer.Render(
                             eventHandle,
                             metadata,
                             query.IncludeBookmark);
                     },
                     queryOpened)) {
            yield return structured;
        }
    }

    private static IEnumerable<NativeEventFull> ReadFullIterator(
        NativeEventQuery query,
        CancellationToken cancellationToken,
        Action? queryOpened = null) {

        using var systemRenderer = new WindowsEventSystemRenderer();
        using var messageRenderer = new WindowsEventMessageRenderer(
            query.Session,
            query.PublisherMetadataPath,
            query.MessageLocale,
            query.FallbackMessageLocale,
            !query.RemoteMessageText);
        using var payloadRenderer = new WindowsEventPayloadRenderer();
        foreach (NativeEventFull full in ReadEvents(
                     query,
                     cancellationToken,
                     eventHandle => {
                         NativeEventMetadata metadata =
                             systemRenderer.Render(eventHandle);
                         NativeEventMessage message = messageRenderer.Render(eventHandle, metadata, includeBookmark: false);
                         NativeEventStructured structured =
                             payloadRenderer.Render(
                                 eventHandle,
                                 metadata,
                                 query.IncludeBookmark);
                         return new NativeEventFull(message, structured);
                     },
                     () => new FullPartRenderer(messageRenderer.CreateForPreparation(), query.IncludeBookmark),
                     (eventHandle, part) => new NativeEventFull(
                         messageRenderer.Render(
                             eventHandle,
                             part.Message.Metadata,
                             includeBookmark: false,
                             part.Message.Message),
                         part.Structured),
                     queryOpened)) {
            yield return full;
        }
    }

    private static IEnumerable<T> ReadEvents<T>(
        NativeEventQuery eventQuery,
        CancellationToken cancellationToken,
        Func<IntPtr, T> projector,
        Action? queryOpened = null) {

        using var events = new WindowsEventHandleEnumerator(
            eventQuery,
            cancellationToken);
        queryOpened?.Invoke();
        while (events.MoveNext()) {
            T result = projector(events.Current);
            events.ReleaseCurrent();
            yield return result;
        }
    }

    /// <summary>
    /// Reads the first batch like the overload above, so a small query costs the same, and renders the following
    /// batches on several threads. Only formatted messages take long enough to gain from that. Every event of a batch
    /// is returned before Windows is asked for the next one.
    /// </summary>
    /// <remarks>
    /// Each thread that takes part creates its own renderer. <c>complete</c> turns the rendered part into the result on
    /// the reading thread and in event order.
    /// </remarks>
    private static IEnumerable<T> ReadEvents<TPart, T>(
        NativeEventQuery eventQuery,
        CancellationToken cancellationToken,
        Func<IntPtr, T> projector,
        Func<IWindowsEventPartRenderer<TPart>> createPartRenderer,
        Func<IntPtr, TPart, T> complete,
        Action? queryOpened) {

        int concurrency = WindowsEventRenderingThreads.GetConcurrency(eventQuery);
        using var events = new WindowsEventHandleEnumerator(
            eventQuery,
            cancellationToken);
        queryOpened?.Invoke();
        long returned = 0;
        while ((concurrency <= 1 || returned < WindowsEventHandleEnumerator.BatchSize) && events.MoveNext()) {
            T result = projector(events.Current);
            events.ReleaseCurrent();
            returned++;
            yield return result;
        }
        if (concurrency <= 1 || returned < WindowsEventHandleEnumerator.BatchSize) {
            yield break;
        }

        // Declared after the enumerator, so its threads have stopped before the event handles are closed.
        using var renderer = new WindowsEventBatchRenderer<TPart>(
            concurrency,
            createPartRenderer,
            cancellationToken);
        var handles = new IntPtr[WindowsEventHandleEnumerator.BatchSize];
        while (true) {
            int count = events.PendingCount;
            if (count == 0) {
                if (!events.TryReadPending(handles)) {
                    yield break;
                }
                count = events.PendingCount;
            } else {
                events.CopyPending(handles);
            }
            if (eventQuery.MaximumEvents > 0) {
                // The caller stops at its limit. If it reads on, the remaining handles make up the next batch.
                count = (int)Math.Max(1, Math.Min(count, eventQuery.MaximumEvents - returned));
            }
            renderer.Start(handles, count);
            for (int index = 0; index < count; index++) {
                events.MoveNext();
                T result = complete(events.Current, renderer.Take(index));
                events.ReleaseCurrent();
                returned++;
                yield return result;
            }
        }
    }

    private readonly struct MessagePart {
        internal MessagePart(
            NativeEventMetadata metadata,
            WindowsEventMessageRenderer.PreparedMessage message) {

            Metadata = metadata;
            Message = message;
        }

        internal NativeEventMetadata Metadata { get; }
        internal WindowsEventMessageRenderer.PreparedMessage Message { get; }
    }

    private readonly struct FullPart {
        internal FullPart(MessagePart message, NativeEventStructured structured) {
            Message = message;
            Structured = structured;
        }

        internal MessagePart Message { get; }
        internal NativeEventStructured Structured { get; }
    }

    private sealed class MessagePartRenderer : IWindowsEventPartRenderer<MessagePart> {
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

    private sealed class FullPartRenderer : IWindowsEventPartRenderer<FullPart> {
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
}

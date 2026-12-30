namespace EventViewerX.Native;

internal sealed class WindowsEventSnapshotProjector : IDisposable {
    private readonly EventReadMode _readMode;
    private readonly bool _includeBookmark;
    private readonly string _queriedMachine;
    private readonly string _containerLog;
    private readonly WindowsEventSystemRenderer _systemRenderer;
    private readonly WindowsEventMessageRenderer? _messageRenderer;
    private readonly WindowsEventPayloadRenderer? _payloadRenderer;
    private readonly WindowsEventXmlRenderer? _xmlRenderer;
    private readonly WindowsEventBookmarkRenderer? _bookmarkRenderer;
    private readonly WindowsEventBatchRenderer<FullPart>? _fullBatch;
    private readonly WindowsEventBatchRenderer<MessagePart>? _messageBatch;
    private bool _batchStarted;

    internal WindowsEventSnapshotProjector(
        EventReadMode readMode,
        IntPtr session,
        string queriedMachine,
        string containerLog,
        int messageLocale,
        int fallbackMessageLocale = 0,
        bool includeBookmark = true,
        bool remoteMessageText = false,
        int maximumConcurrency = 1,
        EventMessageFile? messageFile = null) {

        _readMode = readMode;
        _includeBookmark = includeBookmark;
        _queriedMachine = queriedMachine;
        _containerLog = containerLog;
        WindowsEventSystemRenderer? systemRenderer = null;
        WindowsEventMessageRenderer? messageRenderer = null;
        WindowsEventPayloadRenderer? payloadRenderer = null;
        WindowsEventXmlRenderer? xmlRenderer = null;
        WindowsEventBookmarkRenderer? bookmarkRenderer = null;
        try {
            systemRenderer = new WindowsEventSystemRenderer();
            if (readMode == EventReadMode.Message ||
                readMode == EventReadMode.Full ||
                readMode == EventReadMode.StructuredDataAndMessage) {
                messageRenderer = new WindowsEventMessageRenderer(
                    session,
                    null,
                    messageLocale,
                    fallbackMessageLocale,
                    !remoteMessageText,
                    messageFile);
            }
            if (readMode == EventReadMode.StructuredData ||
                readMode == EventReadMode.Full ||
                readMode == EventReadMode.StructuredDataAndMessage) {
                payloadRenderer = new WindowsEventPayloadRenderer();
            }
            if (includeBookmark &&
                (readMode == EventReadMode.Metadata ||
                 readMode == EventReadMode.RawXml)) {
                bookmarkRenderer =
                    new WindowsEventBookmarkRenderer();
            }
            if (readMode == EventReadMode.RawXml) {
                xmlRenderer = new WindowsEventXmlRenderer();
            }

            _systemRenderer = systemRenderer;
            _messageRenderer = messageRenderer;
            _payloadRenderer = payloadRenderer;
            _xmlRenderer = xmlRenderer;
            _bookmarkRenderer = bookmarkRenderer;
            int concurrency = WindowsEventRenderingThreads.GetConcurrency(session, maximumConcurrency);
            if (messageRenderer != null && concurrency > 1) {
                // Only formatted messages take long enough to gain from several threads.
                WindowsEventMessageRenderer shared = messageRenderer;
                if (readMode == EventReadMode.Message) {
                    _messageBatch = new WindowsEventBatchRenderer<MessagePart>(
                        concurrency, () => new MessagePartRenderer(shared.CreateForPreparation(), includeBookmark));
                } else {
                    _fullBatch = new WindowsEventBatchRenderer<FullPart>(
                        concurrency, () => new FullPartRenderer(shared.CreateForPreparation(), includeBookmark));
                }
            }
        } catch {
            bookmarkRenderer?.Dispose();
            xmlRenderer?.Dispose();
            payloadRenderer?.Dispose();
            messageRenderer?.Dispose();
            systemRenderer?.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Starts to prepare events that arrived together. <see cref="Project(IntPtr, int)"/> then takes them one by one and
    /// in order. The handles stay open until every event is taken or <see cref="StopBatches"/> returned.
    /// </summary>
    internal void StartBatch(IntPtr[] eventHandles, int count) {
        // A few events, as in a quiet log, are done sooner than another thread could start.
        _batchStarted = count > WindowsEventBatchRenderer<FullPart>.ChunkSize && (_fullBatch != null || _messageBatch != null);
        if (_batchStarted) {
            _fullBatch?.Start(eventHandles, count);
            _messageBatch?.Start(eventHandles, count);
        }
    }

    internal EventObject Project(IntPtr eventHandle, int index) {
        if (!_batchStarted) { return Project(eventHandle); }
        if (_messageBatch != null) {
            MessagePart part = _messageBatch.Take(index);
            return new EventObject(
                _messageRenderer!.Render(eventHandle, part.Metadata, _includeBookmark, part.Message),
                _queriedMachine,
                _containerLog);
        }
        FullPart full = _fullBatch!.Take(index);
        NativeEventMessage message = _messageRenderer!.Render(
            eventHandle, full.Message.Metadata, includeBookmark: false, full.Message.Message);
        return new EventObject(new NativeEventFull(message, full.Structured), _queriedMachine, _containerLog, _readMode);
    }

    /// <summary>Waits until no other thread uses an event handle. No batch can be started afterwards.</summary>
    internal void StopBatches() {
        _fullBatch?.Dispose();
        _messageBatch?.Dispose();
    }

    private EventObject Project(IntPtr eventHandle) {
        NativeEventMetadata metadata = _systemRenderer.Render(eventHandle);
        switch (_readMode) {
            case EventReadMode.Metadata:
                return new EventObject(
                    metadata,
                    _bookmarkRenderer?.Render(eventHandle),
                    _queriedMachine,
                    _containerLog);
            case EventReadMode.Message:
                return new EventObject(
                    _messageRenderer!.Render(
                        eventHandle,
                        metadata,
                        _includeBookmark),
                    _queriedMachine,
                    _containerLog);
            case EventReadMode.StructuredData:
                return new EventObject(
                    _payloadRenderer!.Render(
                        eventHandle,
                        metadata,
                        _includeBookmark),
                    _queriedMachine,
                    _containerLog);
            case EventReadMode.RawXml:
                return new EventObject(
                    metadata,
                    _xmlRenderer!.Render(eventHandle),
                    _bookmarkRenderer?.Render(eventHandle),
                    _queriedMachine,
                    _containerLog);
            case EventReadMode.Full:
            case EventReadMode.StructuredDataAndMessage:
                NativeEventMessage message =
                    _messageRenderer!.Render(
                        eventHandle,
                        metadata,
                        includeBookmark:
                            _includeBookmark);
                NativeEventStructured structured =
                    _payloadRenderer!.Render(
                        eventHandle,
                        metadata,
                        _includeBookmark);
                return new EventObject(
                    new NativeEventFull(message, structured),
                    _queriedMachine,
                    _containerLog,
                    _readMode);
            default:
                throw new ArgumentOutOfRangeException(
                    nameof(_readMode),
                    _readMode,
                    "Unsupported event read mode.");
        }
    }

    public void Dispose() {
        StopBatches();
        _bookmarkRenderer?.Dispose();
        _xmlRenderer?.Dispose();
        _payloadRenderer?.Dispose();
        _messageRenderer?.Dispose();
        _systemRenderer.Dispose();
    }
}

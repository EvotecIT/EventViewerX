namespace EventViewerX.Evtx;

/// <summary>
/// Cross-platform managed EVTX reader. It needs neither the Windows Eventing API nor an external executable.
/// Provider-formatted messages are unavailable without Windows provider resources.
/// Raw XML is compact, retains the event's XML namespace and formats values as Windows does.
/// </summary>
public sealed class EvtxSavedEventReader : ISavedEventReader, ISavedEventXmlReader {
    // More threads used clearly more processor time and were hardly faster.
    private const int AutomaticParallelism = 4;
    private int _maximumParallelism;

    /// <summary>
    /// Gets or sets how many 64 KB chunks can be read at the same time. Records keep their order.
    /// Zero, the default, uses up to four processors. One reads the whole file on the calling thread.
    /// Files with one chunk are always read on the calling thread.
    /// </summary>
    public int MaximumParallelism {
        get => _maximumParallelism;
        set => _maximumParallelism = value >= 0
            ? value
            : throw new ArgumentOutOfRangeException(nameof(value), "Maximum parallelism must be zero or greater.");
    }

    /// <inheritdoc />
    public IEnumerable<SavedEventRecord> Read(
        EventLogFileQuery query,
        Action<SavedEventReadDiagnostic>? diagnosticHandler = null,
        CancellationToken cancellationToken = default) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        var matcher = new EvtxXPathMatcher(query.XPath);
        using FileStream stream = OpenFile(query);
        EvtxReadContext context = CreateContext(query, stream, writesXml: false, diagnosticHandler, cancellationToken);
        IEnumerable<SavedEventRecord> records = ReadForward(stream, context, matcher, diagnosticHandler, cancellationToken)
            .Select(static item => item.Record!);
        if (query.Oldest) {
            foreach (SavedEventRecord record in records) {
                yield return record;
            }
            yield break;
        }

        diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
            Code = "EVXEVTX101",
            Severity = SavedEventReadDiagnosticSeverity.Information,
            Message = query.MaxEvents > 0
                ? $"Newest-first EVTX enumeration retains at most the newest {query.MaxEvents} matching record(s) because the parser streams chunks forward."
                : "Newest-first EVTX enumeration buffers all matching records because the parser streams chunks forward. Use Oldest=true or set MaxEvents for bounded-memory streaming."
        });
        foreach (SavedEventRecord record in NewestFirstSavedEventBuffer.Read(records, query.MaxEvents, cancellationToken)) {
            yield return record;
        }
    }

    long ISavedEventXmlReader.CopyXml(
        EventLogFileQuery query,
        Stream destination,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        var matcher = new EvtxXPathMatcher(query.XPath);
        using FileStream stream = OpenFile(query);
        EvtxReadContext context = CreateContext(query, stream, writesXml: true, diagnosticHandler, cancellationToken);
        long count = 0;
        foreach (EvtxEvent item in ReadForward(stream, context, matcher, diagnosticHandler, cancellationToken)) {
            destination.Write(item.Xml.Array!, item.Xml.Offset, item.Xml.Count);
            count++;
            if (query.MaxEvents > 0 && count >= query.MaxEvents) {
                break;
            }
        }
        return count;
    }

    private static FileStream OpenFile(EventLogFileQuery query) => File.Open(
        Path.GetFullPath(query.Path),
        FileMode.Open,
        FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete);

    /// <summary>Reports the state of the file and returns the settings for its chunks.</summary>
    private EvtxReadContext CreateContext(
        EventLogFileQuery query,
        FileStream stream,
        bool writesXml,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        EvtxContainer container = EvtxContainer.Open(stream);
        ReportHeaderIntegrity(container, diagnosticHandler);
        ReportChunkHeaders(stream, container.DeclaredChunkCount, diagnosticHandler, cancellationToken);
        bool literalBinXml = IsLiteralBinXml(stream, cancellationToken);
        if (literalBinXml) {
            diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                Code = "EVXEVTX005",
                Severity = SavedEventReadDiagnosticSeverity.Information,
                Message = "The file stores literal BinXML records (commonly produced by rendered WEC subscriptions); the spec-aligned literal reader is active."
            });
        }

        // An invalid checksum only adds a diagnostic, so nobody needs it without a handler.
        // A custom reader can pass the engine's query on to this one. It then needs complete records.
        bool isEngineRead = query.IsEngineRead && ReferenceEquals(query.SavedEventReader, this);
        bool includePayload = !isEngineRead || query.ReadMode is not (EventReadMode.Metadata or EventReadMode.Message);
        return new EvtxReadContext(
            query.XPath,
            literalBinXml,
            verifyChecksums: diagnosticHandler != null,
            isEngineRead,
            includePayload,
            writesXml,
            isEngineRead && includePayload ? query.RuleFilter : null,
            query.Path,
            query.ReadMode);
    }

    /// <summary>Checks whether the first record stores its event directly instead of using a template.</summary>
    private static bool IsLiteralBinXml(Stream stream, CancellationToken cancellationToken) {
        const int payloadOffset = EvtxContainer.ChunkHeaderSize + EvtxContainer.RecordHeaderSize;
        var header = new byte[payloadOffset + 5];
        long chunks = EvtxContainer.CountChunks(stream);
        for (long chunkIndex = 0; chunkIndex < chunks; chunkIndex++) {
            cancellationToken.ThrowIfCancellationRequested();
            stream.Position = EvtxContainer.GetChunkOffset(chunkIndex);
            int read = EvtxContainer.ReadAvailable(stream, header, 0, header.Length);
            if (read < header.Length || BitConverter.ToInt64(header, 0) != EvtxContainer.ChunkSignature ||
                BitConverter.ToInt32(header, EvtxContainer.ChunkHeaderSize) != EvtxContainer.RecordSignature) {
                continue;
            }
            return header[payloadOffset] == 0x0F && header[payloadOffset + 4] is 0x01 or 0x41;
        }
        return false;
    }

    private IEnumerable<EvtxEvent> ReadForward(
        Stream stream,
        EvtxReadContext context,
        EvtxXPathMatcher matcher,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        int parallelism = MaximumParallelism > 0
            ? MaximumParallelism
            : Math.Min(Environment.ProcessorCount, AutomaticParallelism);
        var damages = new List<EvtxDamage>();
        try {
            foreach (EvtxEvent item in ReadForwardRecords(
                         stream, context, matcher, parallelism, damages, diagnosticHandler, cancellationToken)) {
                yield return item;
            }
        } finally {
            // The consumer can stop at MaxEvents or dispose early. Known parser failures
            // must survive both paths, and precede the emission of newest-first buffers.
            ReportDamage(damages, diagnosticHandler);
        }
    }

    private static IEnumerable<EvtxEvent> ReadForwardRecords(
        Stream stream,
        EvtxReadContext context,
        EvtxXPathMatcher matcher,
        int parallelism,
        List<EvtxDamage> damages,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        long chunks = EvtxContainer.CountChunks(stream);
        long nextChunk = 0;
        // The first chunk is read alone, then twice as many each time. A caller that stops after
        // a few records, or a small file, therefore starts little or no work on other threads.
        int readAhead = 0;
        EvtxChunkReader? current = null;
        var pending = new Queue<EvtxChunkReader>();
        var idle = new Stack<EvtxChunkReader>();
        idle.Push(new EvtxChunkReader(context, matcher));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try {
            while (true) {
                OpenChunks(1);
                if (pending.Count == 0) {
                    yield break;
                }
                current = pending.Dequeue();
                // This chunk counts towards the limit until it is read.
                OpenChunks(readAhead - 1);
                current.Wait();
                OpenChunks(readAhead);
                while (current.TryRead(damages, diagnosticHandler, cancellationToken, out EvtxEvent item)) {
                    yield return item;
                }
                idle.Push(current);
                if (parallelism > 1) {
                    readAhead = Math.Min(parallelism, Math.Max(2, readAhead * 2));
                }
            }
        } finally {
            // Nothing may use the reader's memory or the caller's token after the enumeration ends.
            stop.Cancel();
            current?.Wait();
            foreach (EvtxChunkReader reader in pending) {
                reader.Wait();
            }
        }

        void OpenChunks(int count) {
            while (pending.Count < count && nextChunk < chunks) {
                cancellationToken.ThrowIfCancellationRequested();
                EvtxChunkReader reader = idle.Count > 0 ? idle.Pop() : new EvtxChunkReader(context);
                int length;
                try {
                    length = EvtxContainer.ReadChunk(stream, nextChunk, reader.Buffer);
                } catch (Exception exception) {
                    reader.Fail(exception);
                    pending.Enqueue(reader);
                    nextChunk = chunks;
                    return;
                }
                if (length == 0) {
                    idle.Push(reader);
                    nextChunk++;
                    continue;
                }
                reader.Open(length, nextChunk++, stop.Token);
                if (readAhead > 0) {
                    reader.ReadAhead();
                }
                pending.Enqueue(reader);
            }
        }
    }

    private static void ReportHeaderIntegrity(
        EvtxContainer container,
        Action<SavedEventReadDiagnostic>? diagnosticHandler) {

        if (container.StoredChecksum == container.CalculatedChecksum) {
            return;
        }
        diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
            Code = "EVXEVTX001",
            Severity = SavedEventReadDiagnosticSeverity.Warning,
            Message = $"The EVTX file-header checksum is invalid (stored 0x{container.StoredChecksum:X8}, calculated 0x{container.CalculatedChecksum:X8}).",
            FileOffset = 0,
            Recovered = true
        });
    }

    private static void ReportChunkHeaders(
        Stream stream,
        int chunkCount,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        const long firstChunkOffset = EvtxContainer.FileHeaderSize;
        const long chunkSize = EvtxContainer.ChunkSize;
        long payloadLength = Math.Max(0, stream.Length - firstChunkOffset);
        if (payloadLength % chunkSize != 0) {
            diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                Code = "EVXEVTX002",
                Severity = SavedEventReadDiagnosticSeverity.Warning,
                Message = $"The EVTX container ends inside a chunk ({payloadLength % chunkSize} of {chunkSize} bytes in the final region). Parseable records were retained.",
                FileOffset = stream.Length,
                Recovered = true,
                AffectsCompleteness = true
            });
        }
        var signature = new byte[8];
        int emptyChunks = 0;
        long? firstEmptyOffset = null;
        // Records are read from every region of the file, so regions beyond the declared count are checked too.
        long regions = Math.Max(chunkCount, EvtxContainer.CountChunks(stream));
        for (long index = 0; index < regions; index++) {
            cancellationToken.ThrowIfCancellationRequested();
            bool declared = index < chunkCount;
            long offset = firstChunkOffset + index * chunkSize;
            if (offset + signature.Length > stream.Length) {
                if (!declared) {
                    break; // The incomplete final region is already reported.
                }
                diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                    Code = "EVXEVTX002",
                    Severity = SavedEventReadDiagnosticSeverity.Error,
                    Message = $"EVTX chunk {index} is truncated before its header signature.",
                    FileOffset = offset,
                    AffectsCompleteness = true
                });
                break;
            }
            stream.Position = offset;
            int read = stream.Read(signature, 0, signature.Length);
            if (read == signature.Length && signature.All(static value => value == 0)) {
                if (declared) {
                    emptyChunks++;
                    firstEmptyOffset ??= offset;
                }
                continue;
            }
            if (read != signature.Length || BitConverter.ToInt64(signature, 0) != EvtxContainer.ChunkSignature) {
                diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                    Code = "EVXEVTX003",
                    Severity = SavedEventReadDiagnosticSeverity.Warning,
                    Message = $"EVTX chunk {index} has an invalid header signature and cannot be parsed normally.",
                    FileOffset = offset,
                    Recovered = true,
                    AffectsCompleteness = true
                });
            }
        }
        if (emptyChunks > 0) {
            diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                Code = "EVXEVTX004",
                Severity = SavedEventReadDiagnosticSeverity.Warning,
                Message = $"The file declares {chunkCount} chunks but {emptyChunks} chunk regions have no header. Valid chunks were parsed and empty regions were skipped.",
                FileOffset = firstEmptyOffset,
                Recovered = true
            });
        }
    }

    private static void ReportDamage(
        List<EvtxDamage> damages,
        Action<SavedEventReadDiagnostic>? diagnosticHandler) {

        foreach (IGrouping<EvtxDamageKind, EvtxDamage> group in damages
                     .Where(static item => item.Kind != EvtxDamageKind.Record)
                     .GroupBy(static item => item.Kind)) {
            bool layout = group.Key == EvtxDamageKind.ChunkLayout;
            EvtxDamage first = group.First();
            diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                Code = layout ? "EVXEVTX003" : "EVXEVTX006",
                Severity = SavedEventReadDiagnosticSeverity.Warning,
                Message = $"{group.Count()} chunk(s) are damaged: {first.Message} Parseable records were retained.",
                FileOffset = first.FileOffset,
                Recovered = true,
                AffectsCompleteness = layout
            });
        }
        foreach (IGrouping<string, EvtxDamage> group in damages
                     .Where(static item => item.Kind == EvtxDamageKind.Record)
                     .OrderBy(static item => item.RecordNumber)
                     .GroupBy(static item => item.Message, StringComparer.Ordinal)) {
            EvtxDamage first = group.First();
            diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                Code = "EVXEVTX202",
                Severity = SavedEventReadDiagnosticSeverity.Warning,
                Message = $"The parser skipped {group.Count()} record(s); first record number {first.RecordNumber}: {first.Message}",
                FileOffset = first.FileOffset,
                Recovered = true,
                AffectsCompleteness = true
            });
        }
    }
}

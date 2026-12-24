using System.Runtime.ExceptionServices;

namespace EventViewerX.Evtx;

/// <summary>Settings that every chunk of one read shares.</summary>
internal sealed class EvtxReadContext {
    internal EvtxReadContext(string? xpath, bool isLiteral, bool verifyChecksums, bool isEngineRead, bool includePayload) {
        XPath = xpath;
        IsLiteral = isLiteral;
        VerifyChecksums = verifyChecksums;
        IsEngineRead = isEngineRead;
        IncludePayload = includePayload;
    }

    internal string? XPath { get; }
    /// <summary>Gets whether the file is a rendered subscription archive, which the first damaged record stops.</summary>
    internal bool IsLiteral { get; }
    internal bool VerifyChecksums { get; }
    /// <summary>Gets whether only the engine sees the records, so values it does not use can be left out.</summary>
    internal bool IsEngineRead { get; }
    /// <summary>Gets whether records need their raw XML and event data.</summary>
    internal bool IncludePayload { get; }
}

/// <summary>
/// Turns one chunk into records. Names and templates are local to a chunk, so chunks can be read on different
/// threads. One thread at a time uses an instance.
/// </summary>
internal sealed class EvtxChunkReader {
    // A crafted chunk can describe far more text than it holds. The rest is then read when the caller asks for it.
    private const int MaximumBufferedCharacters = 1024 * 1024;
    private readonly EvtxReadContext _context;
    private readonly EvtxXPathMatcher _matcher;
    private readonly EvtxBinXmlRenderer _renderer = new();
    private readonly List<EvtxDamage> _damages = new();
    private readonly List<BufferedRecord> _buffered = new();
    private IEnumerator<SavedEventRecord>? _records;
    private ExceptionDispatchInfo? _error;
    private SavedEventReadDiagnostic? _failure;
    private Task? _task;
    private int _nextBuffered;
    private int _reportedDamages;
    private int _bufferedCharacters;

    internal EvtxChunkReader(EvtxReadContext context, EvtxXPathMatcher? matcher = null) {
        _context = context;
        _matcher = matcher ?? new EvtxXPathMatcher(context.XPath);
    }

    internal byte[] Buffer { get; } = new byte[EvtxContainer.ChunkSize];

    /// <summary>Starts reading the chunk that <see cref="Buffer"/> holds. The previous chunk must be finished.</summary>
    internal void Open(int length, long chunkIndex, CancellationToken cancellationToken) {
        _damages.Clear();
        _buffered.Clear();
        _nextBuffered = _reportedDamages = _bufferedCharacters = 0;
        _error = null;
        _failure = null;
        _task = null;
        _records = Decode(length, chunkIndex, cancellationToken).GetEnumerator();
    }

    /// <summary>Keeps an error of a chunk that could not be loaded until the caller reaches the chunk.</summary>
    internal void Fail(Exception exception) {
        Open(0, 0, CancellationToken.None);
        _records = null;
        _error = ExceptionDispatchInfo.Capture(exception);
    }

    /// <summary>Reads ahead on another thread.</summary>
    internal void ReadAhead() => _task = Task.Run(FillBuffer);

    /// <summary>Waits until no other thread uses this chunk.</summary>
    internal void Wait() => _task?.Wait();

    /// <summary>
    /// Gets the next record. Damage found before it is added to <paramref name="damages"/>, and an error is
    /// raised after the records that precede it, as if the chunk was read here.
    /// </summary>
    internal bool TryRead(
        List<EvtxDamage> damages,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken,
        out SavedEventRecord? record) {

        Wait();
        cancellationToken.ThrowIfCancellationRequested();
        if (_nextBuffered == _buffered.Count && _error == null && _records != null) {
            _buffered.Clear();
            _nextBuffered = 0;
            ReadNext();
        }
        if (_nextBuffered < _buffered.Count) {
            BufferedRecord next = _buffered[_nextBuffered];
            // The caller can keep the record longer than this chunk.
            _buffered[_nextBuffered++] = default;
            ReportDamages(damages, next.DamageCount);
            record = next.Record;
            return true;
        }
        ReportDamages(damages, _damages.Count);
        record = null;
        if (_error != null) {
            if (_error.SourceException is OperationCanceledException) {
                // The worker sees a linked token. The caller expects its own.
                cancellationToken.ThrowIfCancellationRequested();
            }
            if (_failure != null) {
                diagnosticHandler?.Invoke(_failure);
            }
            _error.Throw();
        }
        return false;
    }

    private void ReportDamages(List<EvtxDamage> damages, int count) {
        for (; _reportedDamages < count; _reportedDamages++) {
            damages.Add(_damages[_reportedDamages]);
        }
    }

    private void FillBuffer() {
        while (_bufferedCharacters < MaximumBufferedCharacters && ReadNext()) {
            // Fields come from the rendered text, so its length also covers records without raw XML.
            _bufferedCharacters += _renderer.RenderedLength;
        }
    }

    private bool ReadNext() {
        try {
            if (_records!.MoveNext()) {
                _buffered.Add(new BufferedRecord(_records.Current, _damages.Count));
                return true;
            }
        } catch (Exception exception) {
            _error = ExceptionDispatchInfo.Capture(exception);
        }
        _records = null;
        return false;
    }

    private void AddDamage(EvtxDamage damage) {
        if (_context.IsLiteral && damage.Kind != EvtxDamageKind.ChunkChecksum) {
            throw new InvalidDataException(
                $"Literal BinXML record {damage.RecordNumber} at file offset 0x{damage.FileOffset:X} is damaged. {damage.Message}");
        }
        // The reader already reports a file that ends inside a chunk.
        if (damage.Kind != EvtxDamageKind.Truncation) {
            _damages.Add(damage);
        }
    }

    private IEnumerable<SavedEventRecord> Decode(int length, long chunkIndex, CancellationToken cancellationToken) {
        foreach (EvtxRecord source in EvtxContainer.ReadRecords(
                     Buffer, length, chunkIndex, AddDamage, cancellationToken, _context.VerifyChecksums)) {
            if (Decode(source) is { } record) {
                record.FileOffset = source.FileOffset;
                yield return record;
            }
        }
    }

    /// <summary>Returns null for a record that the filter rejects or that is damaged.</summary>
    private SavedEventRecord? Decode(in EvtxRecord source) {
        string xml = string.Empty;
        // Stays null when the renderer already located the fields and the filter needs no document.
        System.Xml.Linq.XDocument? document = null;
        var fields = new SavedEventXmlFields();
        try {
            _renderer.Load(source);
            if (_matcher.HasExactSystemSelector) {
                _renderer.ReadIdentity(out string? eventRecordId, out int eventId);
                if (_matcher.CanRejectBeforeRendering(eventRecordId, eventId)) {
                    return null;
                }
            }
            _renderer.Render();
            EvtxEventProjector projector = _renderer.Projector;
            bool? isMatch = projector.IsReadable ? _matcher.IsMatch(projector) : null;
            if (isMatch == false) {
                return null;
            }
            if (isMatch == null ||
                !projector.TryRead(fields, _context.IncludePayload && !(_context.IsEngineRead && projector.IsDataInXml()))) {
                xml = _renderer.GetXml();
                document = ParseDocument(xml);
            } else if (_context.IncludePayload) {
                xml = _renderer.GetXml();
            }
        } catch (EvtxDamagedDataException exception) {
            AddDamage(new EvtxDamage(
                EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
            return null;
        } catch (Exception exception) {
            _failure = new SavedEventReadDiagnostic {
                Code = "EVXEVTX201",
                Severity = SavedEventReadDiagnosticSeverity.Error,
                Message = $"Record {source.RecordNumber} could not be rendered as XML: {exception.Message}",
                FileOffset = source.FileOffset
            };
            throw new InvalidDataException(
                $"EVTX record {source.RecordNumber} could not be rendered without weakening fidelity.",
                exception);
        }
        if (document != null && !_matcher.IsMatch(document)) {
            return null;
        }
        try {
            SavedEventRecord record = document == null
                ? SavedEventXmlProjector.Create(xml, fields, source.RecordNumber, source.WrittenUtc)
                : SavedEventXmlProjector.Create(xml, document, source.RecordNumber, source.WrittenUtc);
            record.IsFinal = _context.IsEngineRead;
            return record;
        } catch (InvalidDataException exception) {
            AddDamage(new EvtxDamage(
                EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
            return null;
        }
    }

    /// <summary>
    /// Separates a damaged structure, such as a repeated attribute, from text that XML cannot represent.
    /// Only the first one can be skipped as damage.
    /// </summary>
    private static System.Xml.Linq.XDocument ParseDocument(string xml) {
        try {
            return SavedEventXmlProjector.ParseDocument(xml);
        } catch (InvalidDataException exception) when (exception.InnerException is System.Xml.XmlException error) {
            System.Xml.XmlConvert.VerifyXmlChars(xml);
            throw new EvtxDamagedDataException($"The record is not well-formed XML: {error.Message}");
        }
    }

    private readonly struct BufferedRecord {
        internal BufferedRecord(SavedEventRecord record, int damageCount) {
            Record = record;
            DamageCount = damageCount;
        }

        internal SavedEventRecord Record { get; }
        internal int DamageCount { get; }
    }
}

using System.Runtime.ExceptionServices;

namespace EventViewerX.Evtx;

/// <summary>Settings that every chunk of one read shares.</summary>
internal sealed class EvtxReadContext {
    internal EvtxReadContext(string? xpath, bool isLiteral, bool verifyChecksums, bool isEngineRead, bool includePayload,
        bool writesXml = false, SavedEventRuleFilter? ruleFilter = null, string path = "", EventReadMode readMode = default,
        bool newestFirst = false) {
        XPath = xpath;
        IsLiteral = isLiteral;
        VerifyChecksums = verifyChecksums;
        IsEngineRead = isEngineRead;
        IncludePayload = includePayload;
        WritesXml = writesXml;
        RuleFilter = ruleFilter;
        Path = path;
        ReadMode = readMode;
        NewestFirst = newestFirst;
    }

    internal string? XPath { get; }
    /// <summary>Gets whether the file is a rendered subscription archive, which the first damaged record stops.</summary>
    internal bool IsLiteral { get; }
    internal bool VerifyChecksums { get; }
    /// <summary>Gets whether only the engine sees the records, so values it does not use can be left out.</summary>
    internal bool IsEngineRead { get; }
    /// <summary>Gets whether records need their raw XML and event data.</summary>
    internal bool IncludePayload { get; }
    /// <summary>Gets whether the caller wants only the XML of each event, as UTF-8.</summary>
    internal bool WritesXml { get; }
    /// <summary>Gets the filter that finds events which no rule can use, for an engine read with payload.</summary>
    internal SavedEventRuleFilter? RuleFilter { get; }
    internal string Path { get; }
    internal EventReadMode ReadMode { get; }
    /// <summary>Gets whether chunks, and the events in each chunk, are returned newest first.</summary>
    internal bool NewestFirst { get; }
}

/// <summary>One event of a chunk: a record, or its XML when the read writes XML.</summary>
internal readonly struct EvtxEvent {
    internal EvtxEvent(SavedEventRecord? record, ArraySegment<byte> xml) {
        Record = record;
        Xml = xml;
    }

    internal SavedEventRecord? Record { get; }
    /// <summary>Gets the UTF-8 text. It is valid until the next event is read.</summary>
    internal ArraySegment<byte> Xml { get; }
}

/// <summary>
/// Turns one chunk into records. Names and templates are local to a chunk, so chunks can be read on different
/// threads. One thread at a time uses an instance.
/// </summary>
internal sealed class EvtxChunkReader {
    // A crafted chunk can describe far more text than it holds. The rest is then read when the caller asks for it.
    private const int MaximumBufferedCharacters = 1024 * 1024;
    // A crafted record can take much time before a limit rejects it, and a chunk holds thousands of records.
    private const int MaximumRejectedRecords = 8;
    private readonly EvtxReadContext _context;
    private readonly EvtxXPathMatcher _matcher;
    private readonly EvtxBinXmlRenderer _renderer = new();
    private readonly EvtxEventData _data;
    private readonly List<EvtxDamage> _damages = new();
    private readonly List<BufferedRecord> _buffered = new();
    private byte[] _xml = Array.Empty<byte>();
    private int _xmlLength;
    private IEnumerator<BufferedRecord>? _records;
    private ExceptionDispatchInfo? _error;
    private SavedEventReadDiagnostic? _failure;
    private Task? _task;
    private int _nextBuffered;
    private int _reportedDamages;
    private int _bufferedCharacters;
    private int _rejectedRecords;

    internal EvtxChunkReader(EvtxReadContext context, EvtxXPathMatcher? matcher = null) {
        _context = context;
        _matcher = matcher ?? new EvtxXPathMatcher(context.XPath);
        _data = new EvtxEventData(_renderer.Projector);
        // A filter can use every field.
        _renderer.Projector.ReadsOnlySystem = context.WritesXml && _matcher.MatchesEveryRecord;
    }

    internal byte[] Buffer { get; } = new byte[EvtxContainer.ChunkSize];

    /// <summary>Starts reading the chunk that <see cref="Buffer"/> holds. The previous chunk must be finished.</summary>
    internal void Open(int length, long chunkIndex, CancellationToken cancellationToken) {
        _damages.Clear();
        _buffered.Clear();
        _nextBuffered = _reportedDamages = _bufferedCharacters = _xmlLength = _rejectedRecords = 0;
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
    /// raised after the records that precede it, as if the chunk was read here. Newest first, the whole chunk is
    /// read before its last record is returned, so its damage is complete and an error leaves out all its records.
    /// </summary>
    internal bool TryRead(
        EvtxDamageSummary damages,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken,
        out EvtxEvent output) {

        Wait();
        cancellationToken.ThrowIfCancellationRequested();
        while (_context.NewestFirst && _records != null) {
            ReadNext();
        }
        if (_nextBuffered == _buffered.Count && _error == null && _records != null) {
            _buffered.Clear();
            _nextBuffered = _xmlLength = 0;
            ReadNext();
        }
        if (_nextBuffered < _buffered.Count) {
            BufferedRecord next = _buffered[_nextBuffered];
            // The caller can keep the record longer than this chunk.
            _buffered[_nextBuffered++] = default;
            ReportDamages(damages, _context.NewestFirst ? _damages.Count : next.DamageCount);
            output = new EvtxEvent(next.Record, new ArraySegment<byte>(_xml, next.XmlStart, next.XmlLength));
            return true;
        }
        ReportDamages(damages, _damages.Count);
        output = default;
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

    private void ReportDamages(EvtxDamageSummary damages, int count) {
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
                _buffered.Add(_records.Current);
                return true;
            }
        } catch (Exception exception) {
            _error = ExceptionDispatchInfo.Capture(exception);
        }
        _records = null;
        if (_context.NewestFirst) {
            if (_error == null) {
                _buffered.Reverse();
            } else {
                _buffered.Clear();
            }
        }
        return false;
    }

    private void AddDamage(EvtxDamage damage) {
        if (_context.IsLiteral && damage.Kind is not (EvtxDamageKind.ChunkChecksum or EvtxDamageKind.ReplacedText)) {
            throw new InvalidDataException(
                $"Literal BinXML record {damage.RecordNumber} at file offset 0x{damage.FileOffset:X} is damaged. {damage.Message}");
        }
        // The reader already reports a file that ends inside a chunk.
        if (damage.Kind != EvtxDamageKind.Truncation) {
            _damages.Add(damage);
        }
    }

    private IEnumerable<BufferedRecord> Decode(int length, long chunkIndex, CancellationToken cancellationToken) {
        foreach (EvtxRecord source in EvtxContainer.ReadRecords(
                     Buffer, length, chunkIndex, AddDamage, cancellationToken, _context.VerifyChecksums)) {
            if (_rejectedRecords >= MaximumRejectedRecords) {
                AddDamage(new EvtxDamage(EvtxDamageKind.Record, source.RecordNumber, source.FileOffset,
                    "The chunk has too many records that exceed a size bound."));
                continue;
            }
            if (_context.WritesXml) {
                int start = _xmlLength;
                if (TryWriteXml(source)) {
                    yield return new BufferedRecord(null, start, _xmlLength - start, _damages.Count);
                }
            } else if (Decode(source) is { } record) {
                record.FileOffset = source.FileOffset;
                yield return new BufferedRecord(record, 0, 0, _damages.Count);
            }
        }
    }

    /// <summary>Returns null for a record that the filter rejects or that is damaged.</summary>
    private SavedEventRecord? Decode(in EvtxRecord source) {
        string xml = string.Empty;
        // Stays null when the renderer already located the fields and the filter needs no document.
        System.Xml.Linq.XDocument? document = null;
        var fields = new SavedEventXmlFields();
        bool? isUsedByRule = null;
        try {
            if (!TryRender(source, out bool? isMatch)) {
                return null;
            }
            EvtxEventProjector projector = _renderer.Projector;
            if (isMatch == true && _context.RuleFilter != null) {
                isUsedByRule = AskRules(source, fields, out SavedEventRecord? rejected);
                if (rejected != null) {
                    ReportReplacedText(source);
                    return rejected;
                }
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
        } catch (InvalidDataException exception) {
            Reject(source, exception);
            return null;
        } catch (Exception exception) {
            throw CreateFailure(source, exception);
        }
        if (document != null && !_matcher.IsMatch(document)) {
            return null;
        }
        try {
            SavedEventRecord record = document == null
                ? SavedEventXmlProjector.Create(xml, fields, source.RecordNumber, source.WrittenUtc)
                : SavedEventXmlProjector.Create(xml, document, source.RecordNumber, source.WrittenUtc);
            record.IsFinal = _context.IsEngineRead;
            record.IsAcceptedByRule = isUsedByRule == true;
            ReportReplacedText(source);
            return record;
        } catch (InvalidDataException exception) {
            AddDamage(new EvtxDamage(
                EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
            return null;
        }
    }

    /// <summary>
    /// Returns whether a rule can use the rendered event, or null when that needs the complete event. An event that no
    /// rule can use is returned with its System values only.
    /// </summary>
    private bool? AskRules(in EvtxRecord source, SavedEventXmlFields fields, out SavedEventRecord? rejected) {
        rejected = null;
        if (!_data.Open() || !_renderer.Projector.TryRead(fields, includeData: false)) {
            return null;
        }
        SavedEventRecord record;
        EventObject candidate;
        try {
            record = SavedEventXmlProjector.Create(string.Empty, fields, source.RecordNumber, source.WrittenUtc);
            record.IsFinal = true;
            candidate = record.ToEventObject(_context.Path, _context.ReadMode);
        } catch (Exception exception) when (exception is InvalidDataException or ArgumentException) {
            // Reading the complete event reports the error at the usual place.
            return null;
        }
        bool isUsed = _context.RuleFilter!(candidate, _data);
        if (_data.IsUncertain) {
            return null;
        }
        if (!isUsed) {
            candidate.IsUsedByRule = false;
            record.RejectedEvent = candidate;
            rejected = record;
        }
        return isUsed;
    }

    /// <summary>Renders a record. Returns false when the filter rejects it, and no match result when it needs a document.</summary>
    private bool TryRender(in EvtxRecord source, out bool? isMatch) {
        isMatch = false;
        _renderer.Load(source);
        if (_matcher.CanRejectBeforeRendering(_renderer)) {
            return false;
        }
        _renderer.Render();
        isMatch = _renderer.Projector.IsReadable ? _matcher.IsMatch(_renderer.Projector) : null;
        return isMatch != false;
    }

    /// <summary>
    /// Adds the XML of a record to the buffer. It accepts, skips and reports the same records as
    /// <see cref="Decode(in EvtxRecord)"/>, which reads all fields of an event.
    /// </summary>
    private bool TryWriteXml(in EvtxRecord source) {
        try {
            if (!TryRender(source, out bool? isMatch)) {
                return false;
            }
            // An event needs a number and a time. The record holds a usable time in all but damaged files.
            if (isMatch == null || source.WrittenUtc == null || !int.TryParse(
                    _renderer.Projector.ReadEventId(),
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture,
                    out int eventId) || eventId < 0) {
                string xml = _renderer.GetXml();
                System.Xml.Linq.XDocument document = ParseDocument(xml);
                if (!_matcher.IsMatch(document)) {
                    return false;
                }
                try {
                    _ = SavedEventXmlProjector.Create(xml, document, source.RecordNumber, source.WrittenUtc);
                } catch (InvalidDataException exception) {
                    throw new EvtxDamagedDataException(exception.Message);
                }
            }
            ReportReplacedText(source);
            _xmlLength += _renderer.CopyUtf8To(ref _xml, _xmlLength);
            return true;
        } catch (EvtxDamagedDataException exception) {
            AddDamage(new EvtxDamage(
                EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
            return false;
        } catch (InvalidDataException exception) {
            Reject(source, exception);
            return false;
        } catch (Exception exception) {
            throw CreateFailure(source, exception);
        }
    }

    /// <summary>Skips a record that exceeds a bound, and says so. The other records do not depend on it.</summary>
    private void Reject(in EvtxRecord source, InvalidDataException exception) {
        _rejectedRecords++;
        AddDamage(new EvtxDamage(EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
    }

    private void ReportReplacedText(in EvtxRecord source) {
        if (!_renderer.Projector.IsReadable && _renderer.GetXml().IndexOf('\uFFFD') >= 0) {
            AddDamage(new EvtxDamage(EvtxDamageKind.ReplacedText, source.RecordNumber, source.FileOffset, string.Empty));
        }
    }

    private InvalidDataException CreateFailure(in EvtxRecord source, Exception exception) {
        _failure = new SavedEventReadDiagnostic {
            Code = "EVXEVTX201",
            Severity = SavedEventReadDiagnosticSeverity.Error,
            Message = $"Record {source.RecordNumber} could not be rendered as XML: {exception.Message}",
            FileOffset = source.FileOffset
        };
        return new InvalidDataException(
            $"EVTX record {source.RecordNumber} could not be rendered without weakening fidelity.",
            exception);
    }

    /// <summary>A record can be damaged in a way that only shows in its XML, such as a repeated attribute.</summary>
    private static System.Xml.Linq.XDocument ParseDocument(string xml) {
        try {
            return SavedEventXmlProjector.ParseDocument(xml);
        } catch (InvalidDataException exception) when (exception.InnerException is System.Xml.XmlException error) {
            throw new EvtxDamagedDataException($"The record is not well-formed XML: {error.Message}");
        }
    }

    private readonly struct BufferedRecord {
        internal BufferedRecord(SavedEventRecord? record, int xmlStart, int xmlLength, int damageCount) {
            Record = record;
            XmlStart = xmlStart;
            XmlLength = xmlLength;
            DamageCount = damageCount;
        }

        internal SavedEventRecord? Record { get; }
        internal int XmlStart { get; }
        internal int XmlLength { get; }
        internal int DamageCount { get; }
    }
}

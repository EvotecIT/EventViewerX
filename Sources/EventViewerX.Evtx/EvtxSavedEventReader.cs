namespace EventViewerX.Evtx;

/// <summary>
/// Cross-platform managed EVTX reader. It needs neither the Windows Eventing API nor an external executable.
/// Provider-formatted messages are unavailable without Windows provider resources.
/// Raw XML is compact, retains the event's XML namespace and formats values as Windows does.
/// </summary>
public sealed class EvtxSavedEventReader : ISavedEventReader {
    /// <inheritdoc />
    public IEnumerable<SavedEventRecord> Read(
        EventLogFileQuery query,
        Action<SavedEventReadDiagnostic>? diagnosticHandler = null,
        CancellationToken cancellationToken = default) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        var matcher = new EvtxXPathMatcher(query.XPath);
        using FileStream stream = File.Open(
            Path.GetFullPath(query.Path),
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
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

        if (query.Oldest) {
            foreach (SavedEventRecord record in ReadForward(
                         stream, literalBinXml, matcher, diagnosticHandler, cancellationToken)) {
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
        foreach (SavedEventRecord record in NewestFirstSavedEventBuffer.Read(
                     ReadForward(stream, literalBinXml, matcher, diagnosticHandler, cancellationToken),
                     query.MaxEvents,
                     cancellationToken)) {
            yield return record;
        }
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

    private static IEnumerable<SavedEventRecord> ReadForward(
        Stream stream,
        bool literalBinXml,
        EvtxXPathMatcher matcher,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        var damages = new List<EvtxDamage>();
        try {
            foreach (SavedEventRecord record in ReadForwardRecords(
                         stream, literalBinXml, matcher, damages, diagnosticHandler, cancellationToken)) {
                yield return record;
            }
        } finally {
            // The consumer can stop at MaxEvents or dispose early. Known parser failures
            // must survive both paths, and precede the emission of newest-first buffers.
            ReportDamage(damages, diagnosticHandler);
        }
    }

    private static IEnumerable<SavedEventRecord> ReadForwardRecords(
        Stream stream,
        bool literalBinXml,
        EvtxXPathMatcher matcher,
        List<EvtxDamage> damages,
        Action<SavedEventReadDiagnostic>? diagnosticHandler,
        CancellationToken cancellationToken) {

        // Rendered subscription archives are rejected on the first damaged record.
        Action<EvtxDamage> reportDamage = damage => {
            if (literalBinXml && damage.Kind != EvtxDamageKind.ChunkChecksum) {
                throw new InvalidDataException(
                    $"Literal BinXML record {damage.RecordNumber} at file offset 0x{damage.FileOffset:X} is damaged. {damage.Message}");
            }
            // ReportChunkHeaders already reports a file that ends inside a chunk.
            if (damage.Kind != EvtxDamageKind.Truncation) {
                damages.Add(damage);
            }
        };
        var renderer = new EvtxBinXmlRenderer();
        var projector = new EvtxEventProjector();
        // An invalid checksum only adds a diagnostic, so nobody needs it without a handler.
        foreach (EvtxRecord source in EvtxContainer.ReadRecords(
                     stream, reportDamage, cancellationToken, verifyChecksums: diagnosticHandler != null)) {
            string xml;
            // Null when the projector already read the fields and no filter needs a document.
            System.Xml.Linq.XDocument? document = null;
            var fields = new SavedEventXmlFields();
            try {
                renderer.Load(source);
                if (matcher.HasExactSystemSelector) {
                    renderer.ReadIdentity(out string? eventRecordId, out int eventId);
                    if (matcher.CanRejectBeforeRendering(eventRecordId, eventId)) {
                        continue;
                    }
                }
                xml = renderer.Render();
                if (!matcher.MatchesEveryRecord || !projector.TryRead(xml, fields)) {
                    document = ParseDocument(xml);
                }
            } catch (EvtxDamagedDataException exception) {
                reportDamage(new EvtxDamage(
                    EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
                continue;
            } catch (Exception exception) {
                diagnosticHandler?.Invoke(new SavedEventReadDiagnostic {
                    Code = "EVXEVTX201",
                    Severity = SavedEventReadDiagnosticSeverity.Error,
                    Message = $"Record {source.RecordNumber} could not be rendered as XML: {exception.Message}",
                    FileOffset = source.FileOffset
                });
                throw new InvalidDataException(
                    $"EVTX record {source.RecordNumber} could not be rendered without weakening fidelity.",
                    exception);
            }
            if (document != null && !matcher.IsMatch(document)) {
                continue;
            }
            SavedEventRecord record;
            try {
                record = document == null
                    ? SavedEventXmlProjector.Create(xml, fields, source.RecordNumber, source.WrittenUtc)
                    : SavedEventXmlProjector.Create(xml, document, source.RecordNumber, source.WrittenUtc);
            } catch (InvalidDataException exception) {
                reportDamage(new EvtxDamage(
                    EvtxDamageKind.Record, source.RecordNumber, source.FileOffset, exception.Message));
                continue;
            }
            record.FileOffset = source.FileOffset;
            yield return record;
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

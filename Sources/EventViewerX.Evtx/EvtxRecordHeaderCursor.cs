namespace EventViewerX.Evtx;

/// <summary>Correlates parser output with the original EVTX record header without indexing the whole file.</summary>
internal sealed class EvtxRecordHeaderCursor : IDisposable {
    private readonly IEnumerator<EvtxRecordHeader> _headers;
    private EvtxRecordHeader? _pendingHeader;
    private bool _completed;

    internal EvtxRecordHeaderCursor(string path, CancellationToken cancellationToken) {
        _headers = Read(path, cancellationToken).GetEnumerator();
    }

    internal bool TryApply(SavedEventRecord record, long containerRecordNumber) {
        if (_completed) {
            return false;
        }
        long targetRecordNumber = containerRecordNumber;
        while (TryMoveNext(out EvtxRecordHeader header)) {
            if (header.RecordNumber < targetRecordNumber) {
                continue;
            }
            if (header.RecordNumber > targetRecordNumber) {
                _pendingHeader = header;
                return false;
            }
            record.FileOffset = header.FileOffset;
            return true;
        }
        _completed = true;
        return false;
    }

    public void Dispose() => _headers.Dispose();

    private bool TryMoveNext(out EvtxRecordHeader header) {
        if (_pendingHeader != null) {
            header = _pendingHeader;
            _pendingHeader = null;
            return true;
        }
        if (_headers.MoveNext()) {
            header = _headers.Current;
            return true;
        }
        header = null!;
        return false;
    }

    private static IEnumerable<EvtxRecordHeader> Read(
        string path,
        CancellationToken cancellationToken) {

        using FileStream stream = File.Open(
            Path.GetFullPath(path),
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        foreach (EvtxRecord record in EvtxContainer.ReadRecords(stream, null, cancellationToken)) {
            yield return new EvtxRecordHeader(record.RecordNumber, record.FileOffset);
        }
    }

    private sealed class EvtxRecordHeader {
        internal EvtxRecordHeader(long recordNumber, long fileOffset) {
            RecordNumber = recordNumber;
            FileOffset = fileOffset;
        }

        internal long RecordNumber { get; }
        internal long FileOffset { get; }
    }
}

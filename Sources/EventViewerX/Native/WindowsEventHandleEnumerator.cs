using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

namespace EventViewerX.Native;

internal sealed class WindowsEventHandleEnumerator : IDisposable {
    internal const int BatchSize = 64;
    private readonly CancellationToken _cancellationToken;
    private readonly NativeEventQuery _eventQuery;
    private readonly IntPtr[] _handles = new IntPtr[BatchSize];
    private readonly WindowsEventNativeMethods.EventHandle _query;
    private readonly CancellationTokenRegistration _cancellationRegistration;
    private int _index;
    private int _returned;
    private WindowsEventSplitReader? _split;
    private bool _splitDecided;
    private bool _disposed;

    internal WindowsEventHandleEnumerator(
        NativeEventQuery eventQuery,
        CancellationToken cancellationToken) {

        _eventQuery = eventQuery;
        _cancellationToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        _query = WindowsEventNativeMethods.EvtQuery(
            eventQuery.Session,
            eventQuery.Path,
            eventQuery.XPath,
            eventQuery.Flags);
        if (_query.IsInvalid) {
            int error = Marshal.GetLastWin32Error();
            _query.Dispose();
            if (DescribeForeignFile(eventQuery) is { } problem) {
                throw new Win32Exception(error, problem);
            }
            throw new Win32Exception(
                error,
                $"Failed to query Windows event source '{WindowsEventQueryDiagnostics.DescribeFailedSources(eventQuery)}': {new Win32Exception(error).Message}{(error is 1500 or 38 ? PortableHint(eventQuery) : error == 5 ? " An elevated session or membership in the Event Log Readers group is needed." : string.Empty)}");
        }
        _cancellationRegistration = cancellationToken.Register(
            static state =>
                ((WindowsEventHandleEnumerator)state!)
                    .CancelPendingRead(),
            this);
        try {
            cancellationToken.ThrowIfCancellationRequested();
            WindowsEventQueryDiagnostics.ReportFailures(_query, eventQuery);
            cancellationToken.ThrowIfCancellationRequested();
            SeekToBookmark();
            cancellationToken.ThrowIfCancellationRequested();
        } catch {
            _cancellationRegistration.Dispose();
            _query.Dispose();
            throw;
        }
    }

    internal IntPtr Current { get; private set; }

    /// <summary>Handles Windows returned that <see cref="MoveNext"/> has not reached yet.</summary>
    internal int PendingCount => _returned - _index;

    /// <summary>
    /// Asks Windows for the next events once <see cref="MoveNext"/> has reached every earlier one. The copied handles
    /// stay open until the enumerator has moved past them.
    /// </summary>
    internal bool TryReadPending(IntPtr[] handles) {
        if (_disposed) {
            throw new ObjectDisposedException(nameof(WindowsEventHandleEnumerator));
        }
        _cancellationToken.ThrowIfCancellationRequested();
        CloseCurrent();
        if (!ReadBatch()) {
            return false;
        }
        CopyPending(handles);
        return true;
    }

    internal void CopyPending(IntPtr[] handles) => Array.Copy(_handles, _index, handles, 0, PendingCount);

    internal void ReleaseCurrent() {
        CloseCurrent();
    }

    internal bool MoveNext() {
        if (_disposed) {
            throw new ObjectDisposedException(nameof(WindowsEventHandleEnumerator));
        }
        _cancellationToken.ThrowIfCancellationRequested();
        CloseCurrent();

        if (_index >= _returned && !ReadBatch()) {
            return false;
        }

        if (!_splitDecided && _index == _returned - 1) {
            // The last event of the first batch marks where the parts begin, and its handle is still open here.
            _splitDecided = true;
            if (_returned == BatchSize && WindowsEventSplitReader.CanSplit(_eventQuery, _returned)) {
                _split = WindowsEventSplitReader.TryStart(_eventQuery, _handles[_index], _returned, _cancellationToken);
            }
        }

        Current = _handles[_index];
        _handles[_index] = IntPtr.Zero;
        _index++;
        return true;
    }

    private bool ReadBatch() {
        Array.Clear(_handles, 0, _handles.Length);
        _index = 0;
        _returned = 0;
        if (_split != null) {
            if (_split.TryTake(_handles, out _returned)) {
                return _returned > 0;
            }
            _split.Dispose();
            _split = null;
            _cancellationToken.ThrowIfCancellationRequested();
        }
        _returned = ReadNext(_query, _eventQuery, _handles, _handles.Length, _cancellationToken);
        return _returned > 0;
    }

    /// <summary>Asks Windows for the next events of a query and returns how many it got. None is the end.</summary>
    internal static int ReadNext(
        WindowsEventNativeMethods.EventHandle query,
        NativeEventQuery eventQuery,
        IntPtr[] handles,
        int count,
        CancellationToken cancellationToken) {

        if (WindowsEventNativeMethods.EvtNext(
                query,
                count,
                handles,
                eventQuery.NextTimeoutMilliseconds > 0
                    ? eventQuery.NextTimeoutMilliseconds
                    : -1,
                0,
                out int returned)) {
            return returned;
        }

        int error = Marshal.GetLastWin32Error();
        if (error == WindowsEventNativeMethods.ErrorCancelled &&
            cancellationToken.IsCancellationRequested) {
            throw new OperationCanceledException(cancellationToken);
        }
        if (error == WindowsEventNativeMethods.ErrorNoMoreItems) {
            return 0;
        }
        if (error == WindowsEventNativeMethods.ErrorTimeout) {
            throw new TimeoutException(
                $"Timed out while reading Windows event source '{eventQuery.DisplayName}'.");
        }
        throw ReadFailure(error, eventQuery);
    }

    /// <summary>Says why Windows stopped, and for a saved file what can still read it.</summary>
    internal static Win32Exception ReadFailure(int error, NativeEventQuery eventQuery) => new(
        error,
        $"Failed while reading Windows event source '{eventQuery.DisplayName}': {new Win32Exception(error).Message.TrimEnd('.', ' ')}." +
        PortableHint(eventQuery));

    // Windows names no reason for a file that was never an event log.
    private static string? DescribeForeignFile(NativeEventQuery eventQuery) {
        if ((eventQuery.Flags & WindowsEventNativeMethods.QueryFlags.FilePath) == 0 || eventQuery.Path is not { Length: > 0 } path ||
            !path.EndsWith(".evtx", StringComparison.OrdinalIgnoreCase)) {
            return null;
        }
        try {
            using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            byte[] start = new byte[8];
            int count = file.Read(start, 0, start.Length);
            return count == 0 ? $"The file '{path}' is empty."
                : count < start.Length || System.Text.Encoding.ASCII.GetString(start) != "ElfFile\0" ? $"The file '{path}' isn't an event log." : null;
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) {
            return null;
        }
    }

    private static string PortableHint(NativeEventQuery eventQuery) => (eventQuery.Flags & WindowsEventNativeMethods.QueryFlags.FilePath) != 0
        ? " The portable reader (-PortableEvtx, --portable-evtx) can read past damaged parts." : string.Empty;

    private void SeekToBookmark() {
        if (string.IsNullOrWhiteSpace(_eventQuery.BookmarkXml)) {
            return;
        }

        using WindowsEventNativeMethods.EventHandle bookmark =
            WindowsEventNativeMethods.EvtCreateBookmark(_eventQuery.BookmarkXml);
        if (bookmark.IsInvalid) {
            int error = Marshal.GetLastWin32Error();
            throw new Win32Exception(
                error,
                $"Failed to open the bookmark for Windows event source '{_eventQuery.DisplayName}'.");
        }

        WindowsEventNativeMethods.SeekFlags flags =
            WindowsEventNativeMethods.SeekFlags.RelativeToBookmark;
        if (_eventQuery.StrictBookmark) {
            flags |= WindowsEventNativeMethods.SeekFlags.Strict;
        }
        if (!WindowsEventNativeMethods.EvtSeek(
                _query,
                _eventQuery.BookmarkOffset,
                bookmark,
                0,
                flags)) {
            int error = Marshal.GetLastWin32Error();
            throw new Win32Exception(
                error,
                $"Failed to seek from the bookmark for Windows event source '{_eventQuery.DisplayName}'.");
        }
    }

    private void CancelPendingRead() {
        if (!_query.IsClosed && !_query.IsInvalid) {
            WindowsEventNativeMethods.EvtCancel(_query);
        }
    }

    private void CloseCurrent() {
        if (Current != IntPtr.Zero) {
            WindowsEventNativeMethods.EvtClose(Current);
            Current = IntPtr.Zero;
        }
    }

    public void Dispose() {
        if (_disposed) {
            return;
        }

        _disposed = true;
        _cancellationRegistration.Dispose();
        // Its threads read from the query below.
        _split?.Dispose();
        CloseCurrent();
        for (int index = _index; index < _returned; index++) {
            if (_handles[index] != IntPtr.Zero) {
                WindowsEventNativeMethods.EvtClose(_handles[index]);
                _handles[index] = IntPtr.Zero;
            }
        }
        _query.Dispose();
    }
}

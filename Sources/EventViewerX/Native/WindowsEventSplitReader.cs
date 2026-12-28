using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Xml.Linq;

namespace EventViewerX.Native;

/// <summary>
/// Reads a remote log in several parts at the same time and returns the events in the order of a single read.
/// </summary>
/// <remarks>
/// A remote computer needs far longer to send an event than this one needs to read it, and most of that is waiting. Every
/// part opens its own query, because Windows allows a query only on the thread that created it. All of them count from the same event, so events that are written meanwhile move no part. A part
/// reads one chunk, skips the chunks of the others and reads the next one. Skipping costs the remote computer nothing as
/// long as the query has no filter; with one it would have to look at the skipped events again.
/// </remarks>
internal sealed class WindowsEventSplitReader : IDisposable {
    internal const int ChunkSize = 2 * WindowsEventHandleEnumerator.BatchSize;

    /// <summary>More parts than this gain little and only keep the remote computer busy.</summary>
    internal const int MaximumParts = 4;

    /// <summary>Threads that all queries of this process use together. The reads after that stay in one part.</summary>
    private const int MaximumThreads = 64;
    private const int ErrorNotFound = 1168;
    private const int ThreadStackBytes = 256 * 1024;
    private static int _threads;

    private readonly object _sync = new();
    private readonly NativeEventQuery _eventQuery;
    private readonly CancellationToken _cancellationToken;
    private readonly CancellationTokenRegistration _cancellationRegistration;
    private readonly long _maximumEvents;
    private readonly WindowsEventNativeMethods.EventHandle?[] _queries;
    private readonly WindowsEventNativeMethods.EventHandle _bookmark;
    private readonly List<Thread> _started = new();
    private readonly Chunk?[] _ready;
    private int _parts;
    private int _partsToOpen;
    private bool _openFailed;
    private bool _unavailable;
    private volatile bool _stopped;
    private long _current;
    private int _taken;

    private WindowsEventSplitReader(
        NativeEventQuery eventQuery,
        WindowsEventNativeMethods.EventHandle bookmark,
        int parts,
        long maximumEvents,
        CancellationToken cancellationToken) {

        _eventQuery = eventQuery;
        _bookmark = bookmark;
        _parts = parts;
        _partsToOpen = parts;
        _maximumEvents = maximumEvents;
        _cancellationToken = cancellationToken;
        _queries = new WindowsEventNativeMethods.EventHandle?[parts];
        _ready = new Chunk?[2 * parts];
        _cancellationRegistration = cancellationToken.Register(static state => ((WindowsEventSplitReader)state!).CancelReads(), this);
    }

    /// <summary>Whether several parts can and should read this query after its first events.</summary>
    internal static bool CanSplit(NativeEventQuery query, int returned) =>
        query.Session != IntPtr.Zero &&
        query.MaximumConcurrency > 1 &&
        (query.Flags & WindowsEventNativeMethods.QueryFlags.ChannelPath) != 0 &&
        (query.MaximumEvents == 0 || query.MaximumEvents - returned >= ChunkSize) &&
        (query.Path != null ? query.XPath == "*" : SelectsOneWholeLog(query.XPath));

    /// <summary>Whether a query list is only another way to ask for one log without a filter, as batches do.</summary>
    internal static bool SelectsOneWholeLog(string queryList) {
        XElement[] queries = XElement.Parse(queryList).Elements().ToArray();
        XElement[] selectors = queries.Elements().ToArray();
        return queries.Length == 1 &&
               selectors.Length == 1 &&
               selectors[0].Name.LocalName == "Select" &&
               selectors[0].Value.Trim() == "*";
    }

    /// <summary>
    /// Starts to read behind <paramref name="lastEvent"/>, the last event that the caller's own query returned. The caller
    /// keeps that query where it is, in case <see cref="TryTake"/> can't be used. Returns null when there are no threads for it.
    /// </summary>
    internal static WindowsEventSplitReader? TryStart(
        NativeEventQuery eventQuery,
        IntPtr lastEvent,
        int returned,
        CancellationToken cancellationToken) {

        int parts = Math.Min(MaximumParts, eventQuery.MaximumConcurrency);
        long remaining = eventQuery.MaximumEvents == 0 ? 0 : eventQuery.MaximumEvents - returned;
        if (remaining > 0) {
            parts = (int)Math.Min(parts, (remaining + ChunkSize - 1) / ChunkSize);
        }
        if (parts < 2) {
            return null;
        }
        if (Interlocked.Add(ref _threads, parts) > MaximumThreads) {
            Interlocked.Add(ref _threads, -parts);
            return null;
        }
        WindowsEventNativeMethods.EventHandle? bookmark = null;
        WindowsEventSplitReader? reader = null;
        int unstarted = parts;
        try {
            bookmark = WindowsEventNativeMethods.EvtCreateBookmark(null);
            if (!bookmark.IsInvalid && WindowsEventNativeMethods.EvtUpdateBookmark(bookmark, lastEvent)) {
                reader = new WindowsEventSplitReader(eventQuery, bookmark, parts, remaining, cancellationToken);
                bookmark = null;
                for (int part = 0; part < parts; part++) {
                    reader.StartThread(part);
                    unstarted--;
                }
                return reader;
            }
        } catch (Exception exception) when (exception is OutOfMemoryException or ThreadStartException) {
        } finally {
            bookmark?.Dispose();
            Interlocked.Add(ref _threads, -unstarted);
            if (unstarted > 0) {
                reader?.Dispose();
            }
        }
        return null;
    }

    /// <summary>
    /// Copies the next events to the array and counts them. None is the end. Returns false, always before the first event,
    /// when the parts can't read the log and the caller has to go on with its own query.
    /// </summary>
    internal bool TryTake(IntPtr[] handles, out int count) {
        lock (_sync) {
            while (true) {
                _cancellationToken.ThrowIfCancellationRequested();
                count = 0;
                if (_unavailable) {
                    return false;
                }
                Chunk? chunk = _ready[_current % _ready.Length];
                if (chunk == null) {
                    Monitor.Wait(_sync);
                    continue;
                }
                count = Math.Min(chunk.Count - _taken, handles.Length);
                if (count > 0) {
                    Array.Copy(chunk.Handles, _taken, handles, 0, count);
                    Array.Clear(chunk.Handles, _taken, count);
                    _taken += count;
                    return true;
                }
                if (chunk.Failure != null) {
                    throw chunk.Failure;
                }
                if (chunk.IsLast) {
                    return true;
                }
                _ready[_current % _ready.Length] = null;
                _current++;
                _taken = 0;
                Monitor.PulseAll(_sync);
            }
        }
    }

    private void StartThread(int part) {
        var thread = new Thread(() => {
            try {
                Read(part);
            } finally {
                Interlocked.Decrement(ref _threads);
            }
        }, ThreadStackBytes) {
            IsBackground = true,
            Name = $"EventViewerX remote part {part + 1}: {_eventQuery.MachineName}"
        };
        thread.Start();
        _started.Add(thread);
    }

    private void Read(int part) {
        long number = part;
        try {
            if (IsStopped || !Open(part)) {
                return;
            }
            WindowsEventNativeMethods.EventHandle query = _queries[part]!;
            var batch = new IntPtr[WindowsEventHandleEnumerator.BatchSize];
            while (WaitForRoom(number)) {
                Chunk chunk = ReadChunk(query, batch, number);
                Publish(number, chunk);
                if (chunk.IsLast || chunk.Failure != null || !WaitForParts()) {
                    return;
                }
                number += _parts;
                if (_parts > 1 && !IsBehindLimit(number)) {
                    if (!SkipOtherParts(query)) {
                        if (WaitForRoom(number)) {
                            Publish(number, new Chunk(0) { IsLast = true });
                        }
                        return;
                    }
                }
            }
        } catch (Exception exception) {
            // Reported when the caller reaches the events that are missing. Its place may still hold events until then.
            if (WaitForRoom(number)) {
                Publish(number, new Chunk(0) { Failure = exception });
            }
        }
    }

    /// <summary>
    /// Opens the query of a part. When a later part can't, the first one reads everything. When the first one can't, the
    /// caller does.
    /// </summary>
    private bool Open(int part) {
        bool opened = false;
        try {
            WindowsEventNativeMethods.EventHandle query = WindowsEventNativeMethods.EvtQuery(
                _eventQuery.Session,
                _eventQuery.Path,
                _eventQuery.XPath,
                _eventQuery.Flags);
            bool stopped;
            lock (_sync) {
                _queries[part] = query;
                stopped = IsStopped;
            }
            // Strict, so a part never starts at another event than the one it stands for.
            opened = !stopped && !query.IsInvalid && WindowsEventNativeMethods.EvtSeek(
                query,
                1 + (long)part * ChunkSize,
                _bookmark,
                0,
                WindowsEventNativeMethods.SeekFlags.RelativeToBookmark | WindowsEventNativeMethods.SeekFlags.Strict);
        } catch (Exception) {
            // Whoever reads the log instead reports the problem if it has it too.
        } finally {
            lock (_sync) {
                _partsToOpen--;
                _openFailed |= !opened;
                _unavailable |= !opened && part == 0;
                if (_partsToOpen == 0 && _openFailed) {
                    _parts = 1;
                }
                Monitor.PulseAll(_sync);
            }
        }
        // The first part can start at once: its events come first however many parts there are.
        return part == 0 ? opened : WaitForParts() && _parts > 1;
    }

    /// <summary>Waits until it is known whether every part could be opened. Returns false when reading stops.</summary>
    private bool WaitForParts() {
        lock (_sync) {
            while (_partsToOpen > 0 && !IsStopped) {
                Monitor.Wait(_sync);
            }
            return !IsStopped && !_unavailable;
        }
    }

    /// <summary>Waits until the caller is close enough to a chunk. Returns false when nobody needs it.</summary>
    private bool WaitForRoom(long number) {
        if (IsBehindLimit(number)) {
            return false;
        }
        lock (_sync) {
            while (number >= _current + _ready.Length && !IsStopped) {
                Monitor.Wait(_sync);
            }
            return !IsStopped;
        }
    }

    private bool IsBehindLimit(long number) => _maximumEvents > 0 && number * ChunkSize >= _maximumEvents;

    private bool IsStopped => _stopped || _cancellationToken.IsCancellationRequested;

    private Chunk ReadChunk(WindowsEventNativeMethods.EventHandle query, IntPtr[] batch, long number) {
        int wanted = ChunkSize;
        bool reachesLimit = false;
        if (_maximumEvents > 0) {
            long left = _maximumEvents - number * ChunkSize;
            wanted = (int)Math.Min(wanted, left);
            reachesLimit = left <= ChunkSize;
        }
        var chunk = new Chunk(wanted) { IsLast = reachesLimit };
        try {
            while (chunk.Count < wanted && !IsStopped) {
                Array.Clear(batch, 0, batch.Length);
                int count = WindowsEventHandleEnumerator.ReadNext(
                    query,
                    _eventQuery,
                    batch,
                    Math.Min(batch.Length, wanted - chunk.Count),
                    _cancellationToken);
                if (count == 0) {
                    chunk.IsLast = true;
                    break;
                }
                Array.Copy(batch, 0, chunk.Handles, chunk.Count, count);
                chunk.Count += count;
            }
        } catch (Exception exception) {
            // The events before the failure are returned first, as a single read does.
            chunk.Failure = exception;
        }
        return chunk;
    }

    /// <summary>Skips the chunks of the other parts. Returns false when the log ends before the next own chunk.</summary>
    private bool SkipOtherParts(WindowsEventNativeMethods.EventHandle query) {
        // Without Strict, Windows may stay at the last event and return it again.
        if (WindowsEventNativeMethods.EvtSeek(
                query,
                (long)(_parts - 1) * ChunkSize,
                IntPtr.Zero,
                0,
                WindowsEventNativeMethods.SeekFlags.RelativeToCurrent | WindowsEventNativeMethods.SeekFlags.Strict)) {
            return true;
        }
        int error = Marshal.GetLastWin32Error();
        if (error == ErrorNotFound) {
            return false;
        }
        throw new Win32Exception(error, $"Failed while reading Windows event source '{_eventQuery.DisplayName}'.");
    }

    private void Publish(long number, Chunk chunk) {
        lock (_sync) {
            if (_stopped) {
                chunk.Close();
                return;
            }
            _ready[number % _ready.Length] = chunk;
            Monitor.PulseAll(_sync);
        }
    }

    private void CancelReads() {
        lock (_sync) {
            foreach (WindowsEventNativeMethods.EventHandle? query in _queries) {
                if (query is { IsClosed: false, IsInvalid: false }) {
                    WindowsEventNativeMethods.EvtCancel(query);
                }
            }
            Monitor.PulseAll(_sync);
        }
    }

    public void Dispose() {
        lock (_sync) {
            if (_stopped) {
                return;
            }
            _stopped = true;
        }
        _cancellationRegistration.Dispose();
        CancelReads();
        foreach (Thread thread in _started) {
            thread.Join();
        }
        foreach (Chunk? chunk in _ready) {
            chunk?.Close();
        }
        for (int part = 0; part < _queries.Length; part++) {
            _queries[part]?.Dispose();
        }
        _bookmark.Dispose();
    }

    private sealed class Chunk {
        internal Chunk(int capacity) => Handles = new IntPtr[capacity];

        internal IntPtr[] Handles { get; }
        internal int Count { get; set; }
        /// <summary>Whether no event comes after this chunk.</summary>
        internal bool IsLast { get; set; }
        internal Exception? Failure { get; set; }

        internal void Close() {
            for (int index = 0; index < Handles.Length; index++) {
                if (Handles[index] != IntPtr.Zero) {
                    WindowsEventNativeMethods.EvtClose(Handles[index]);
                    Handles[index] = IntPtr.Zero;
                }
            }
        }
    }
}

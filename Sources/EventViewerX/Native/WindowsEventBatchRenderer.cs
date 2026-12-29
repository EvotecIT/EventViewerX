using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace EventViewerX.Native;

/// <summary>Renders the part of an event that depends on nothing but the event. One instance is used by one thread at a time.</summary>
internal interface IWindowsEventPartRenderer<out TPart> : IDisposable {
    TPart Render(IntPtr eventHandle);
}

/// <summary>
/// Renders one batch of events on several threads and hands out the results in event order.
/// </summary>
/// <remarks>
/// The reading thread renders too, so a busy thread pool only makes a batch slower and never holds it up. The caller
/// keeps the event handles open until it has taken every result or disposed this instance.
/// </remarks>
internal sealed class WindowsEventBatchRenderer<TPart> : IDisposable {
    internal const int ChunkSize = 4;
    private readonly object _sync = new();
    private readonly int _concurrency;
    private readonly Func<IWindowsEventPartRenderer<TPart>> _createRenderer;
    private readonly CancellationToken _cancellationToken;
    private readonly Stack<IWindowsEventPartRenderer<TPart>> _idle = new();
    private readonly List<IWindowsEventPartRenderer<TPart>> _renderers = new();
    private IntPtr[] _handles = Array.Empty<IntPtr>();
    private TPart[] _parts = Array.Empty<TPart>();
    private ExceptionDispatchInfo?[] _failures = Array.Empty<ExceptionDispatchInfo?>();
    private bool[] _completedChunks = Array.Empty<bool>();
    private int _count;
    private int _chunks;
    private int _nextChunk;
    private int _queuedHelpers;
    private int _activeHelpers;
    private bool _stopped;

    internal WindowsEventBatchRenderer(
        int concurrency,
        Func<IWindowsEventPartRenderer<TPart>> createRenderer,
        CancellationToken cancellationToken = default) {

        _concurrency = concurrency;
        _createRenderer = createRenderer;
        _cancellationToken = cancellationToken;
    }

    /// <summary>Starts a batch. Every result of the previous one must have been taken.</summary>
    internal void Start(IntPtr[] handles, int count) {
        int chunks = (count + ChunkSize - 1) / ChunkSize;
        lock (_sync) {
            if (_parts.Length < count) {
                _parts = new TPart[count];
                _failures = new ExceptionDispatchInfo?[count];
                _completedChunks = new bool[chunks];
            }
            Array.Clear(_completedChunks, 0, _completedChunks.Length);
            _handles = handles;
            _count = count;
            _chunks = chunks;
            _nextChunk = 0;
        }
        int wanted = Math.Min(_concurrency, chunks) - 1;
        for (int helper = 0; helper < wanted && TryReserveHelper(); helper++) {
            bool queued = false;
            try {
                queued = WindowsEventRenderingThreads.TryQueue(Help);
            } finally {
                if (!queued) {
                    ReleaseHelper();
                }
            }
            if (!queued) {
                break;
            }
        }
    }

    /// <summary>Returns the result of one event, or throws what rendering it threw.</summary>
    internal TPart Take(int index) {
        int chunk = index / ChunkSize;
        while (!IsCompleted(chunk)) {
            if (TryClaim(out int claimed)) {
                RenderChunk(claimed);
                continue;
            }
            lock (_sync) {
                while (!_completedChunks[chunk]) {
                    Monitor.Wait(_sync);
                }
            }
        }
        ExceptionDispatchInfo? failure = _failures[index];
        if (failure != null) {
            _failures[index] = null;
            failure.Throw();
        }
        TPart part = _parts[index];
        _parts[index] = default!;
        return part;
    }

    /// <summary>
    /// Helpers of an earlier batch that have not finished, or not even started, count too. They would help with this
    /// batch as well, so more of them could exceed the limit.
    /// </summary>
    private bool TryReserveHelper() {
        lock (_sync) {
            int helpers = _queuedHelpers + _activeHelpers;
            if (helpers + 1 >= _concurrency || helpers + 1 >= _chunks) {
                return false;
            }
            _queuedHelpers++;
            return true;
        }
    }

    private void ReleaseHelper() {
        lock (_sync) {
            _queuedHelpers--;
        }
    }

    private bool IsCompleted(int chunk) {
        lock (_sync) {
            return _completedChunks[chunk];
        }
    }

    private bool TryClaim(out int chunk) {
        lock (_sync) {
            chunk = _nextChunk;
            if (_stopped || chunk >= _chunks) {
                return false;
            }
            _nextChunk++;
            return true;
        }
    }

    private void Help() {
        // A helper that starts late finds nothing to claim, or helps with the batch that is current by then.
        lock (_sync) {
            _queuedHelpers--;
            if (_stopped) {
                return;
            }
            _activeHelpers++;
        }
        try {
            while (TryClaim(out int chunk)) {
                RenderChunk(chunk);
            }
        } finally {
            lock (_sync) {
                _activeHelpers--;
                Monitor.PulseAll(_sync);
            }
        }
    }

    private void RenderChunk(int chunk) {
        int index = chunk * ChunkSize;
        int end = Math.Min(index + ChunkSize, _count);
        IWindowsEventPartRenderer<TPart>? renderer = null;
        try {
            renderer = RentRenderer();
            for (; index < end && !Volatile.Read(ref _stopped); index++) {
                _cancellationToken.ThrowIfCancellationRequested();
                _parts[index] = renderer.Render(_handles[index]);
            }
        } catch (Exception exception) {
            // Reading ends at the first failure or when it is cancelled, so the events after it are not needed.
            _failures[index] = ExceptionDispatchInfo.Capture(exception);
        } finally {
            lock (_sync) {
                if (renderer != null) {
                    _idle.Push(renderer);
                }
                _completedChunks[chunk] = true;
                Monitor.PulseAll(_sync);
            }
        }
    }

    private IWindowsEventPartRenderer<TPart> RentRenderer() {
        lock (_sync) {
            if (_idle.Count > 0) {
                return _idle.Pop();
            }
        }
        IWindowsEventPartRenderer<TPart> renderer = _createRenderer();
        lock (_sync) {
            _renderers.Add(renderer);
        }
        return renderer;
    }

    public void Dispose() {
        lock (_sync) {
            _stopped = true;
            while (_activeHelpers > 0) {
                Monitor.Wait(_sync);
            }
        }
        foreach (IWindowsEventPartRenderer<TPart> renderer in _renderers) {
            renderer.Dispose();
        }
        _renderers.Clear();
        _idle.Clear();
    }
}

/// <summary>Limits the threads that all queries of this process use together to render events.</summary>
internal static class WindowsEventRenderingThreads {
    /// <summary>More threads than this gain little for one query.</summary>
    internal const int MaximumPerQuery = 8;

    /// <summary>Messages of a remote provider are written by the remote computer, which has other work to do.</summary>
    internal const int MaximumPerRemoteQuery = 4;

    private static int _helpers;

    internal static int GetConcurrency(NativeEventQuery query) => GetConcurrency(query.Session, query.MaximumConcurrency);

    internal static int GetConcurrency(IntPtr session, int maximumConcurrency) => Math.Min(
        Math.Min(maximumConcurrency, Environment.ProcessorCount),
        session == IntPtr.Zero ? MaximumPerQuery : MaximumPerRemoteQuery);

    /// <summary>Runs the work on a pool thread, unless every processor already has a helper.</summary>
    internal static bool TryQueue(Action work) {
        if (Interlocked.Increment(ref _helpers) > Environment.ProcessorCount) {
            Interlocked.Decrement(ref _helpers);
            return false;
        }
        bool queued = false;
        try {
            // The execution context carries an impersonated identity to the pool thread.
            queued = ThreadPool.QueueUserWorkItem(static state => {
                try {
                    ((Action)state!)();
                } finally {
                    Interlocked.Decrement(ref _helpers);
                }
            }, work);
            return queued;
        } finally {
            if (!queued) {
                Interlocked.Decrement(ref _helpers);
            }
        }
    }
}

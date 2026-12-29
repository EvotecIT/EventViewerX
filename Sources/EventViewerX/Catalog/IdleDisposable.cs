using System.Diagnostics;

namespace EventViewerX;

/// <summary>
/// Shares something that is costly to open. It is closed when nobody has used it for a while, and opened again when
/// somebody needs it later, so nobody has to say when the last use is over.
/// </summary>
internal sealed class IdleDisposable<T> where T : class, IDisposable {
    private readonly object _lock = new();
    private readonly Func<T> _open;
    private readonly TimeSpan _idle;
    private readonly Timer _timer;
    private readonly Stopwatch _sinceLastUse = new();
    private T? _value;
    private Exception? _failure;
    private int _users;

    internal IdleDisposable(Func<T> open, TimeSpan idle) {
        _open = open;
        _idle = idle;
        _timer = new Timer(_ => Close());
    }

    /// <summary>Opens it when needed. It stays open at least until the lease is disposed.</summary>
    internal Lease Acquire() {
        lock (_lock) {
            // Those who wait here together would otherwise each wait for the same timeout, one after the other.
            if (_failure != null && _sinceLastUse.Elapsed < _idle) { throw new InvalidOperationException(_failure.Message, _failure); }
            _failure = null;
            try {
                _value ??= _open();
            } catch (Exception exception) {
                _failure = exception;
                _sinceLastUse.Restart();
                throw;
            }
            _users++;
            return new Lease(this, _value);
        }
    }

    private void Release() {
        lock (_lock) {
            if (--_users > 0) { return; }
            _sinceLastUse.Restart();
            _timer.Change(_idle, Timeout.InfiniteTimeSpan);
        }
    }

    private void Close() {
        T? value;
        lock (_lock) {
            if (_users > 0) { return; }
            // This call may be late, and meant for an earlier use.
            TimeSpan left = _idle - _sinceLastUse.Elapsed;
            if (left > TimeSpan.Zero) {
                _timer.Change(left + TimeSpan.FromMilliseconds(1), Timeout.InfiniteTimeSpan);
                return;
            }
            value = _value;
            _value = null;
        }
        value?.Dispose();
    }

    internal sealed class Lease : IDisposable {
        private IdleDisposable<T>? _owner;

        internal Lease(IdleDisposable<T> owner, T value) {
            _owner = owner;
            Value = value;
        }

        internal T Value { get; }

        public void Dispose() => Interlocked.Exchange(ref _owner, null)?.Release();
    }
}

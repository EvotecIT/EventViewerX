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
    private T? _value;
    private int _users;

    internal IdleDisposable(Func<T> open, TimeSpan idle) {
        _open = open;
        _idle = idle;
        _timer = new Timer(_ => Close());
    }

    internal TResult Use<TResult>(Func<T, TResult> read) {
        T value;
        lock (_lock) {
            value = _value ??= _open();
            _users++;
        }
        try {
            return read(value);
        } finally {
            lock (_lock) {
                if (--_users == 0) { _timer.Change(_idle, Timeout.InfiniteTimeSpan); }
            }
        }
    }

    private void Close() {
        T? value;
        lock (_lock) {
            if (_users > 0) { return; }
            value = _value;
            _value = null;
        }
        value?.Dispose();
    }
}

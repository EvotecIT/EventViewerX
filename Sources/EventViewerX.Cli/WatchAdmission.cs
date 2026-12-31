namespace EventViewerX.Cli;

/// <summary>
/// Passes events to a queue until it refuses one. A later event must not get in then, because saving its position would
/// skip the refused one.
/// </summary>
internal sealed class WatchAdmission<T> {
    private readonly EventDeliveryQueue<T> _queue;
    private readonly object _lock = new();
    private bool _isClosed;

    internal WatchAdmission(EventDeliveryQueue<T> queue) => _queue = queue;

    internal bool TryAccept(T item) {
        lock (_lock) {
            _isClosed = _isClosed || !_queue.TryWrite(item);
            return !_isClosed;
        }
    }
}

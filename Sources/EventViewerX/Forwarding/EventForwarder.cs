namespace EventViewerX.Forwarding;

/// <summary>
/// Sends events and detection findings to Splunk, Microsoft Sentinel or a syslog server in batches.
/// The next batch is prepared while the previous one is delivered, and batches arrive in order.
/// A batch whose answer was lost is sent again, so a target can receive a record twice but never silently misses one.
/// </summary>
/// <remarks>An instance is used by one caller at a time. After a failure, create a new one and continue from the last
/// position that <see cref="FlushAsync"/> confirmed.</remarks>
public sealed class EventForwarder : IDisposable {
    private static readonly TimeSpan LongestRequestedDelay = TimeSpan.FromHours(1);
    // Room for what a target adds around a record.
    private const int SeparatorBytes = 16;
    private readonly EventForwardTarget _target;
    private readonly EventForwarderOptions _options;
    private readonly IEventForwardTransport _transport;
    private readonly CancellationTokenSource _disposed = new();
    private readonly MemoryStream _record = new(4096);
    private readonly int _maximumBatchBytes;
    private readonly int _maximumRecordBytes;
    private readonly Random _jitter = new();
    private EventForwardBatch _filling = new();
    private EventForwardBatch _sending = new();
    private Task _delivery = Task.CompletedTask;
    private long _accepted;
    private long _delivered;
    private long _batches;
    private long _bytes;
    private long _retries;
    private long _reduced;
    private long _rejected;

    /// <summary>Creates a forwarder. No connection is made until the first batch is sent.</summary>
    public EventForwarder(EventForwardTarget target, EventForwarderOptions? options = null) {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _options = (options ?? new EventForwarderOptions()).Snapshot();
        _transport = target.CreateTransport(_options);
        _maximumBatchBytes = Math.Min(_options.MaximumBatchBytes, _transport.MaximumBatchBytes);
        // A single record and its separators are a batch too.
        _maximumRecordBytes = Math.Min(Math.Max(1, _maximumBatchBytes - SeparatorBytes), _transport.MaximumRecordBytes);
    }

    /// <summary>Gets the number of records that were too large to send.</summary>
    internal long Rejected => Interlocked.Read(ref _rejected);

    /// <summary>Adds an event to the current batch and starts a delivery when the batch is full.</summary>
    /// <exception cref="EventForwardException">An earlier batch could not be delivered.</exception>
    public Task SendAsync(EventObject source, CancellationToken cancellationToken = default) {
        if (source == null) {
            throw new ArgumentNullException(nameof(source));
        }
        ThrowIfUnusable(cancellationToken);
        EventForwardDetail detail = _options.IncludeXml ? EventForwardDetail.WithXml : EventForwardDetail.WithMessage;
        EventForwardDetail first = detail;
        while (true) {
            _record.SetLength(0);
            _transport.WriteEvent(_record, source, detail);
            if (_record.Length <= _maximumRecordBytes || detail == EventForwardDetail.WithoutMessage) {
                break;
            }
            detail++;
        }
        return AddRecordAsync(detail != first, cancellationToken);
    }

    /// <summary>Adds a detection finding to the current batch and starts a delivery when the batch is full.</summary>
    /// <exception cref="EventForwardException">An earlier batch could not be delivered.</exception>
    public Task SendAsync(EventDetectionFinding finding, CancellationToken cancellationToken = default) {
        if (finding == null) {
            throw new ArgumentNullException(nameof(finding));
        }
        ThrowIfUnusable(cancellationToken);
        _record.SetLength(0);
        _transport.WriteFinding(_record, finding);
        return AddRecordAsync(reduced: false, cancellationToken);
    }

    /// <summary>Delivers everything sent so far and returns when the target has accepted it.</summary>
    /// <exception cref="EventForwardException">A batch could not be delivered.</exception>
    public async Task FlushAsync(CancellationToken cancellationToken = default) {
        ThrowIfUnusable(cancellationToken);
        await StartDeliveryAsync(cancellationToken).ConfigureAwait(false);
        await WaitForDeliveryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Returns the current delivery counts.</summary>
    public EventForwardStatistics GetStatistics() => new(
        _target.Description,
        Interlocked.Read(ref _accepted),
        Interlocked.Read(ref _delivered),
        Interlocked.Read(ref _batches),
        Interlocked.Read(ref _bytes),
        Interlocked.Read(ref _retries),
        Interlocked.Read(ref _reduced),
        Interlocked.Read(ref _rejected));

    /// <summary>Stops a delivery in progress and closes the connection. Call <see cref="FlushAsync"/> first to keep the last batch.</summary>
    public void Dispose() {
        if (_disposed.IsCancellationRequested) {
            return;
        }
        _disposed.Cancel();
        // The caller has seen this failure or chose not to wait for it.
        _ = _delivery.ContinueWith(static task => _ = task.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
        _transport.Dispose();
    }

    private Task AddRecordAsync(bool reduced, CancellationToken cancellationToken) {
        if (_record.Length > _maximumRecordBytes) {
            _accepted++;
            _rejected++;
            return Task.CompletedTask;
        }
        bool full = _filling.Count >= _options.MaximumBatchRecords ||
                    _filling.Count > 0 && _filling.Content.Length + _record.Length + SeparatorBytes > _maximumBatchBytes;
        if (full) {
            return AddAfterDeliveryStartsAsync(reduced, cancellationToken);
        }
        Append(reduced);
        return Task.CompletedTask;
    }

    private async Task AddAfterDeliveryStartsAsync(bool reduced, CancellationToken cancellationToken) {
        await StartDeliveryAsync(cancellationToken).ConfigureAwait(false);
        Append(reduced);
    }

    private void Append(bool reduced) {
        _transport.Append(_filling, _record);
        _accepted++;
        if (reduced) {
            _reduced++;
        }
    }

    /// <summary>Waits for the current delivery. The delivery can belong to an earlier call with another token.</summary>
    private async Task WaitForDeliveryAsync(CancellationToken cancellationToken) {
        if (!_delivery.IsCompleted && cancellationToken.CanBeCanceled) {
            var cancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            using CancellationTokenRegistration registration = cancellationToken.Register(
                static state => ((TaskCompletionSource<bool>)state!).TrySetResult(true), cancelled);
            if (await Task.WhenAny(_delivery, cancelled.Task).ConfigureAwait(false) != _delivery) {
                throw new OperationCanceledException(cancellationToken);
            }
        }
        await _delivery.ConfigureAwait(false);
    }

    private async Task StartDeliveryAsync(CancellationToken cancellationToken) {
        await WaitForDeliveryAsync(cancellationToken).ConfigureAwait(false);
        if (_filling.Count == 0) {
            return;
        }
        (_filling, _sending) = (_sending, _filling);
        _filling.Clear();
        EventForwardBatch batch = _sending;
        // Compression and the start of a request would otherwise run before the next event is read.
        _delivery = Task.Run(() => DeliverAsync(batch, cancellationToken), CancellationToken.None);
    }

    private async Task DeliverAsync(EventForwardBatch batch, CancellationToken cancellationToken) {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposed.Token);
        TimeSpan delay = _options.InitialRetryDelay;
        for (int attempt = 1; ; attempt++) {
            EventForwardException failure;
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token)) {
                timeout.CancelAfter(_options.Timeout);
                try {
                    await _transport.SendAsync(batch, timeout.Token).ConfigureAwait(false);
                    Interlocked.Add(ref _delivered, batch.Count);
                    Interlocked.Increment(ref _batches);
                    Interlocked.Add(ref _bytes, batch.Content.Length);
                    return;
                } catch (Exception) when (stop.IsCancellationRequested) {
                    throw new OperationCanceledException(stop.Token);
                } catch (Exception exception) when (timeout.IsCancellationRequested) {
                    failure = new EventForwardException(
                        $"{_target.Description} did not answer within {_options.Timeout.TotalSeconds:0.#} seconds.",
                        isTransient: true, innerException: exception);
                } catch (EventForwardException exception) {
                    failure = exception;
                }
            }
            if (!failure.IsTransient) {
                throw failure;
            }
            if (failure.RetryAfter > LongestRequestedDelay) {
                throw new EventForwardException(
                    $"{failure.Message.TrimEnd('.')}. It asks to wait {failure.RetryAfter.Value.TotalMinutes:0} minutes.",
                    isTransient: true, failure.StatusCode, failure.RetryAfter, failure);
            }
            if (attempt >= _options.MaximumAttempts) {
                throw new EventForwardException(
                    $"{failure.Message.TrimEnd('.')}. Gave up after {attempt} attempt(s).",
                    isTransient: true, failure.StatusCode, failure.RetryAfter, failure);
            }
            TimeSpan wait = delay;
            if (failure.RetryAfter is TimeSpan requested && requested > wait) {
                wait = requested;
            }
            // Forwarders that lost the same server do not all return at the same moment.
            wait += TimeSpan.FromMilliseconds(delay.TotalMilliseconds * 0.2 * _jitter.NextDouble());
            await Task.Delay(wait, stop.Token).ConfigureAwait(false);
            Interlocked.Increment(ref _retries);
            delay = TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, _options.MaximumRetryDelay.Ticks));
        }
    }

    private void ThrowIfUnusable(CancellationToken cancellationToken) {
        if (_disposed.IsCancellationRequested) {
            throw new ObjectDisposedException(nameof(EventForwarder));
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (_delivery.IsFaulted || _delivery.IsCanceled) {
            _delivery.GetAwaiter().GetResult();
        }
    }
}

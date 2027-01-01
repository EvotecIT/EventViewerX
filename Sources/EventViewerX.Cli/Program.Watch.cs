using System.Text.Json;
using EventViewerX.Reporting;
using EventViewerX.Storage;
using EventViewerX.Presentation;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> WatchAsync(CliArguments options) {
        EventType[] types = ParseTypes(options.GetMany("type"));
        EventDefinition? definition = options.Get("definition") is string path ? EventDefinition.Load(path) : null;
        EventMonitoringPresetDefinition? preset = ParsePreset(options.Get("preset"));
        string[] logs = options.GetMany("log");
        if (new[] { types.Length > 0, definition != null, preset != null, logs.Length > 0 }.Count(static isGiven => isGiven) != 1) {
            throw new CliUsageException("evx watch needs one of --log, --type, --preset or --definition.", "watch");
        }
        if (options.Has("collector") && options.Has("machine")) {
            throw new ArgumentException("--machine and --collector are mutually exclusive.");
        }
        if (logs.Length == 0 && new[] { "event-id", "provider", "level" }.FirstOrDefault(options.Has) is string misplaced) {
            throw new ArgumentException($"--{misplaced} requires --log. Event types choose their own events.");
        }
        var filter = new EventFilter {
            EventIds = ParseInts(options.GetMany("event-id")),
            ProviderNames = NullWhenEmpty(options.GetMany("provider")),
            Levels = ParseLevels(options)
        };
        types = preset?.Types.ToArray() ?? types;
        Func<EventTypeRecord, bool>? matchesPreset = preset?.Predicate == null
            ? null
            : EventPredicateEvaluator.Compile(EventPredicateBuilder.ForTypes(types).Normalize(preset.Predicate));
        string? machine = options.Get("collector") ?? options.Get("machine");
        bool collector = options.Get("collector") != null;
        int stopAfter = options.GetInt("stop-after");
        TimeSpan? timeout = options.GetDuration("timeout");
        TimeSpan? interval = options.GetDuration("interval");
        if (timeout.HasValue && timeout.Value <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException("timeout", "Timeout must be greater than zero.");
        }
        if (timeout > TimeSpan.FromDays(DurationText.LongestWaitInDays)) {
            throw new CliUsageException($"--timeout can be up to {DurationText.LongestWaitInDays} days. Without it, the command watches until you stop it.", "watch");
        }
        if (interval.HasValue && interval.Value <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException("interval", "Flush interval must be greater than zero.");
        }
        bool mailDryRun = options.Has("mail-dry-run");
        // A dry run leaves nothing behind that a later run would send.
        string? outbox = mailDryRun ? null : options.Get("outbox");
        string? readyFile = options.Get("ready-file");
        string? summaryFile = options.Get("summary-file");
        string? checkpointStorePath = options.Get("checkpoint-store");
        string checkpointConsumer = options.Get("checkpoint-consumer") ?? "evx-watch";
        bool ignoreStaleBookmark = options.Has("ignore-stale-bookmark");
        if (string.IsNullOrWhiteSpace(checkpointConsumer)) {
            throw new ArgumentException("Checkpoint consumer cannot be empty.", "checkpoint-consumer");
        }
        int notificationBufferCapacity = options.GetInt("notification-buffer-capacity", 4096);
        int deliveryQueueCapacity = options.GetInt("delivery-queue-capacity", 4096);
        int deadLetterAfter = options.GetInt("dead-letter-after", 5);
        TimeSpan retryDelay = options.GetDuration("retry-delay") ?? TimeSpan.FromMinutes(1);
        TimeSpan maximumRetryDelay = options.GetDuration("maximum-retry-delay") ?? TimeSpan.FromHours(1);
        long outboxMaximumBatchBytes = options.GetLong("outbox-maximum-batch-bytes", 64L * 1024 * 1024);
        long outboxMaximumBytes = options.GetLong("outbox-maximum-bytes", 1024L * 1024 * 1024);
        int outboxMaximumPendingBatches = options.GetInt("outbox-maximum-pending-batches", 10000);
        var outboxLimits = new EventNotificationOutboxLimits(
            outboxMaximumBatchBytes,
            outboxMaximumBytes,
            outboxMaximumPendingBatches);
        var retryPolicy = new EventNotificationRetryPolicy {
            InitialDelay = retryDelay,
            MaximumDelay = maximumRetryDelay
        };
        retryPolicy.Validate();
        string? mailProfile = options.Get("mail-profile");
        EventNotificationMailDelivery? mailDelivery = mailProfile == null
            ? null
            : EventNotificationMailDelivery.Create(options.Get("mail-profile-store"));
        string[] mailRecipients = options.GetMany("mail-to");
        if (mailDelivery != null) {
            await mailDelivery.ValidateAsync(mailProfile!, mailRecipients).ConfigureAwait(false);
        }
        using WatchJsonLines? jsonLines = options.Get("jsonl") is { } jsonLinesPath && !string.IsNullOrWhiteSpace(jsonLinesPath)
            ? new WatchJsonLines(jsonLinesPath)
            : null;
        EventWatchScreen? screen = ShowsViews(options) && EventWatchScreen.IsSupported
            ? new EventWatchScreen(new EventLiveView(definition?.Name ?? preset?.Preset.ToString() ?? string.Join(", ", logs.Length > 0 ? logs : types.Select(static type => type.ToString())), string.IsNullOrWhiteSpace(machine) ? Environment.MachineName : machine!))
            : null;
        bool bufferNotifications = !string.IsNullOrWhiteSpace(outbox) || mailProfile != null;
        EventStore? checkpointStore = string.IsNullOrWhiteSpace(checkpointStorePath)
            ? null
            : new EventStore(checkpointStorePath!);
        var buffer = new List<WatchBufferedNotification>();
        var bufferLock = new object();
        var flushTaskLock = new object();
        using var flushGate = new SemaphoreSlim(1, 1);
        Task pendingFlush = Task.CompletedTask;
        List<WatchBufferedNotification>? activeBatch = null;
        string? activeBatchStem = null;
        string? terminalBatchId = null;
        var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        int received = 0;
        int processed = 0;
        int deliveredBatches = 0;
        int resumedBatches = 0;
        int deadLetterBatches = 0;
        EventTypeProjectionPlan? projectionPlan = types.Length == 0
            ? null
            : EventTypeCatalog.CompileProjectionPlan(types);
        IReadOnlyList<EventType> leaves = projectionPlan?.ExpandedTypes ?? Array.Empty<EventType>();

        var sections = new Dictionary<string, EventReportSection>(StringComparer.Ordinal);

        // The live view fills the screen, so notes wait until it is closed.
        var notes = new System.Collections.Concurrent.ConcurrentQueue<string>();
        void WriteNote(string note) {
            if (screen == null) {
                Console.Error.WriteLine(note);
            } else {
                notes.Enqueue(note);
            }
        }

        bool CompleteActiveBatch(string batchId) {
            lock (bufferLock) {
                if (activeBatch == null ||
                    !string.Equals(activeBatchStem, batchId, StringComparison.Ordinal)) {
                    return false;
                }
                buffer.RemoveRange(0, activeBatch.Count);
                activeBatch = null;
                activeBatchStem = null;
                return buffer.Count > 0;
            }
        }

        async Task FlushAsync() {
            await flushGate.WaitAsync().ConfigureAwait(false);
            try {
                if (!string.IsNullOrWhiteSpace(outbox) &&
                    EventNotificationOutbox.ListPending(outbox!).Count > 0) {
                    return;
                }
                List<WatchBufferedNotification> batch;
                string batchStem;
                lock (bufferLock) {
                    if (activeBatch == null) {
                        if (buffer.Count == 0) {
                            return;
                        }
                        activeBatch = buffer.ToList();
                        activeBatchStem = $"EventViewerX-{DateTime.UtcNow:yyyyMMdd-HHmmssfff}-{Guid.NewGuid():N}";
                    }
                    batch = activeBatch;
                    batchStem = activeBatchStem!;
                }
                if (string.Equals(terminalBatchId, batchStem, StringComparison.Ordinal)) {
                    throw new InvalidOperationException(
                        $"Notification batch '{batchStem}' reached the dead-letter threshold; its checkpoint was not advanced.");
                }
                if (string.IsNullOrWhiteSpace(outbox) && mailProfile == null) {
                    return;
                }
                object[] projected = batch
                    .Where(static item => item.Projected != null)
                    .Select(static item => item.Projected!)
                    .ToArray();
                if (projected.Length == 0) {
                    await AdvanceCheckpointsAsync(batch.Select(static item => item.Delivery)).ConfigureAwait(false);
                    bool hasBufferedDeliveries = CompleteActiveBatch(batchStem);
                    if (hasBufferedDeliveries) {
                        QueueFlush();
                    }
                    return;
                }
                EventReport report = EventReportEngine.Create(
                    projected,
                    options.Get("title") ?? "EventViewerX notification");
                EventEmailPackage email = await EventReportEmailRenderer.RenderAsync(report).ConfigureAwait(false);
                if (mailDryRun) {
                    await mailDelivery!.SendAsync(mailProfile!, email, mailRecipients, dryRun: true).ConfigureAwait(false);
                    WriteNote($"Dry run: would send '{email.Subject}' with {projected.Length} event(s) to {string.Join(", ", mailRecipients)}.");
                    if (CompleteActiveBatch(batchStem)) {
                        QueueFlush();
                    }
                    return;
                }
                EventNotificationCheckpointBoundary[] checkpointBoundaries = CreateCheckpointBoundaries(
                    batch.Select(static item => item.Delivery));
                EventNotificationOutboxBatch? durableBatch = null;
                if (!string.IsNullOrWhiteSpace(outbox)) {
                    // After a restart the saved batch moves the position, so its lines have to be in the file.
                    jsonLines?.Flush();
                    EventNotificationOutbox.Save(
                        outbox!,
                        batchStem,
                        report,
                        email,
                        projected.Length,
                        checkpointBoundaries,
                        requiresExternalTransport: mailProfile != null,
                        limits: outboxLimits,
                        transportProfileId: mailProfile,
                        recipients: mailRecipients);
                    durableBatch = EventNotificationOutbox.ListPending(outbox!)
                        .SingleOrDefault(candidate => string.Equals(
                            candidate.Manifest.BatchId,
                            batchStem,
                            StringComparison.Ordinal));
                    if (durableBatch == null) {
                        // Saving a batch again that was already delivered does nothing. It must not be sent twice.
                        await RefreshBufferedCheckpointsAsync().ConfigureAwait(false);
                        if (CompleteActiveBatch(batchStem)) {
                            QueueFlush();
                        }
                        return;
                    }
                }
                try {
                    if (durableBatch != null) {
                        TimeSpan remaining = retryPolicy.GetRemainingDelay(durableBatch.Delivery);
                        if (remaining > TimeSpan.Zero) {
                            return;
                        }
                    }
                    if (mailProfile != null &&
                        (durableBatch == null || !durableBatch.Delivery.TransportAcknowledgedUtc.HasValue)) {
                        Mailozaurr.SendResult result = await mailDelivery!.SendAsync(
                            mailProfile, email, mailRecipients, dryRun: false).ConfigureAwait(false);
                        if (!result.Succeeded || result.Queued) {
                            return;
                        }
                        if (durableBatch != null) {
                            EventNotificationOutbox.MarkTransportAcknowledged(durableBatch);
                        }
                    } else if (mailProfile == null && durableBatch != null &&
                               !durableBatch.Delivery.TransportAcknowledgedUtc.HasValue) {
                        EventNotificationOutbox.MarkTransportAcknowledged(durableBatch);
                    }
                    await AdvanceCheckpointsAsync(batch.Select(static item => item.Delivery)).ConfigureAwait(false);
                    if (durableBatch != null) {
                        EventNotificationOutbox.MarkDelivered(durableBatch);
                    }
                } catch (Exception exception) {
                    if (durableBatch == null) {
                        throw;
                    }
                    EventNotificationOutbox.RecordFailure(durableBatch, exception);
                    return;
                }
                bool hasBufferedNotifications = CompleteActiveBatch(batchStem);
                Interlocked.Increment(ref deliveredBatches);
                if (hasBufferedNotifications) {
                    QueueFlush();
                }
            } finally {
                flushGate.Release();
            }
        }

        async Task AdvanceCheckpointsAsync(IEnumerable<WatchDelivery> deliveries) {
            if (checkpointStore == null || mailDryRun) {
                return;
            }
            jsonLines?.Flush();
            foreach (IGrouping<WatchCheckpointContext, WatchDelivery> group in deliveries
                         .Where(static delivery => !string.IsNullOrWhiteSpace(delivery.Source.BookmarkXml))
                         .GroupBy(static delivery => delivery.Checkpoint)) {
                WatchDelivery newest = group.Last();
                EventStoreCheckpoint next = new() {
                    Consumer = checkpointConsumer,
                    Computer = newest.Checkpoint.Computer,
                    Container = newest.Checkpoint.Container,
                    RecordId = newest.Source.RecordId,
                    BookmarkXml = newest.Source.BookmarkXml,
                    BoundaryIdentity = CheckpointLog.CreateIdentity(newest.Source, newest.Checkpoint.LogName),
                    UpdatedAtUtc = DateTime.UtcNow
                };
                newest.Checkpoint.Current = await checkpointStore.AdvanceCheckpointAsync(
                    next,
                    newest.Checkpoint.Current).ConfigureAwait(false);
            }
        }

        EventNotificationCheckpointBoundary[] CreateCheckpointBoundaries(
            IEnumerable<WatchDelivery> deliveries) {

            if (checkpointStore == null) {
                return Array.Empty<EventNotificationCheckpointBoundary>();
            }
            return deliveries
                .Where(static delivery => !string.IsNullOrWhiteSpace(delivery.Source.BookmarkXml))
                .GroupBy(static delivery => delivery.Checkpoint)
                .Select(group => {
                    WatchDelivery newest = group.Last();
                    EventStoreCheckpoint? expected = newest.Checkpoint.Current;
                    return new EventNotificationCheckpointBoundary {
                        Consumer = checkpointConsumer,
                        Computer = newest.Checkpoint.Computer,
                        Container = newest.Checkpoint.Container,
                        RecordId = newest.Source.RecordId,
                        BookmarkXml = newest.Source.BookmarkXml,
                        BoundaryIdentity = CheckpointLog.CreateIdentity(newest.Source, newest.Checkpoint.LogName),
                        ExpectedExists = expected != null,
                        ExpectedRecordId = expected?.RecordId,
                        ExpectedBookmarkXml = expected?.BookmarkXml,
                        ExpectedUpdatedAtUtc = expected?.UpdatedAtUtc
                    };
                })
                .ToArray();
        }

        async Task AdvancePersistedCheckpointsAsync(
            IEnumerable<EventNotificationCheckpointBoundary> boundaries) {

            EventNotificationCheckpointBoundary[] snapshot = boundaries.ToArray();
            if (checkpointStore == null) {
                if (snapshot.Length != 0) {
                    throw new InvalidOperationException(
                        "A pending notification batch owns checkpoint boundaries, but this watcher was restarted without --checkpoint-store.");
                }
                return;
            }
            foreach (EventNotificationCheckpointBoundary boundary in snapshot) {
                EventStoreCheckpoint next = new() {
                    Consumer = boundary.Consumer,
                    Computer = boundary.Computer,
                    Container = boundary.Container,
                    RecordId = boundary.RecordId,
                    BookmarkXml = boundary.BookmarkXml,
                    BoundaryIdentity = boundary.BoundaryIdentity,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                EventStoreCheckpoint? current = await checkpointStore.GetCheckpointAsync(
                    boundary.Consumer,
                    boundary.Computer,
                    boundary.Container).ConfigureAwait(false);
                if (CheckpointMatches(current, next)) {
                    continue;
                }
                EventStoreCheckpoint? expected = boundary.ExpectedExists
                    ? new EventStoreCheckpoint {
                        Consumer = boundary.Consumer,
                        Computer = boundary.Computer,
                        Container = boundary.Container,
                        RecordId = boundary.ExpectedRecordId,
                        BookmarkXml = boundary.ExpectedBookmarkXml,
                        UpdatedAtUtc = boundary.ExpectedUpdatedAtUtc ?? DateTime.MinValue
                    }
                    : null;
                await checkpointStore.AdvanceCheckpointAsync(next, expected).ConfigureAwait(false);
            }
        }

        async Task RefreshBufferedCheckpointsAsync() {
            if (checkpointStore == null) {
                return;
            }
            WatchCheckpointContext[] contexts;
            lock (bufferLock) {
                contexts = buffer
                    .Select(static item => item.Delivery.Checkpoint)
                    .Distinct()
                    .ToArray();
            }
            foreach (WatchCheckpointContext context in contexts) {
                context.Current = await checkpointStore.GetCheckpointAsync(
                    checkpointConsumer,
                    context.Computer,
                    context.Container).ConfigureAwait(false);
            }
        }

        static bool CheckpointMatches(EventStoreCheckpoint? current, EventStoreCheckpoint expected) =>
            current != null &&
            current.RecordId == expected.RecordId &&
            string.Equals(current.BookmarkXml, expected.BookmarkXml, StringComparison.Ordinal);

        async Task<TimeSpan> ResumeOutboxAsync() {
            TimeSpan idleDelay = TimeSpan.FromMinutes(1);
            if (string.IsNullOrWhiteSpace(outbox)) {
                return idleDelay;
            }
            await flushGate.WaitAsync().ConfigureAwait(false);
            try {
                foreach (EventNotificationOutboxBatch batch in EventNotificationOutbox.ListPending(outbox!)) {
                    if (batch.Delivery.FailedAttempts >= deadLetterAfter) {
                        EventNotificationOutbox.MoveToDeadLetter(batch);
                        Interlocked.Increment(ref deadLetterBatches);
                        lock (bufferLock) {
                            if (string.Equals(activeBatchStem, batch.Manifest.BatchId, StringComparison.Ordinal)) {
                                terminalBatchId = batch.Manifest.BatchId;
                            }
                        }
                        if (string.Equals(terminalBatchId, batch.Manifest.BatchId, StringComparison.Ordinal)) {
                            completed.TrySetException(new InvalidOperationException(
                                $"Notification batch '{batch.Manifest.BatchId}' reached the dead-letter threshold; its checkpoint was not advanced."));
                        }
                        throw new InvalidOperationException(
                            $"Notification batch '{batch.Manifest.BatchId}' reached the dead-letter threshold; " +
                            "newer batches cannot be delivered past its unadvanced checkpoint.");
                    }
                    TimeSpan remaining = retryPolicy.GetRemainingDelay(batch.Delivery);
                    if (remaining > TimeSpan.Zero) {
                        return remaining;
                    }
                    if (!batch.Delivery.TransportAcknowledgedUtc.HasValue &&
                        batch.Manifest.RequiresExternalTransport &&
                        mailProfile == null) {
                        throw new InvalidOperationException(
                            $"Pending notification batch '{batch.Manifest.BatchId}' requires an external transport, but this watcher was restarted without --mail-profile.");
                    }
                    if (batch.Manifest.Checkpoints.Length != 0 && checkpointStore == null) {
                        throw new InvalidOperationException(
                            $"Pending notification batch '{batch.Manifest.BatchId}' owns checkpoint boundaries, but this watcher was restarted without --checkpoint-store.");
                    }
                    if (!batch.Delivery.TransportAcknowledgedUtc.HasValue &&
                        batch.Manifest.RequiresExternalTransport &&
                        (!string.Equals(batch.Manifest.TransportProfileId, mailProfile, StringComparison.Ordinal) ||
                         !batch.Manifest.Recipients.OrderBy(static recipient => recipient, StringComparer.Ordinal)
                             .SequenceEqual(mailRecipients.Select(static recipient => recipient.Trim())
                                 .OrderBy(static recipient => recipient, StringComparer.Ordinal),
                                 StringComparer.Ordinal))) {
                        throw new InvalidOperationException(
                            $"Pending notification batch '{batch.Manifest.BatchId}' belongs to a different mail profile or recipient list. " +
                            "Restore the original --mail-profile and --mail-to options before delivery; the batch remains pending.");
                    }
                    try {
                        string title = string.IsNullOrWhiteSpace(batch.Manifest.Title)
                            ? "EventViewerX notification"
                            : batch.Manifest.Title;
                        if (!batch.Delivery.TransportAcknowledgedUtc.HasValue) {
                            if (batch.Manifest.RequiresExternalTransport) {
                                EventNotificationOutboxBatch message = EventNotificationOutbox.LoadBodies(batch);
                                Mailozaurr.SendResult result = await mailDelivery!.SendAsync(
                                    mailProfile!, message.Html, message.PlainText, title,
                                    mailRecipients, dryRun: false).ConfigureAwait(false);
                                if (!result.Succeeded || result.Queued) {
                                    return idleDelay;
                                }
                            }
                            EventNotificationOutbox.MarkTransportAcknowledged(batch);
                        }
                        await AdvancePersistedCheckpointsAsync(batch.Manifest.Checkpoints).ConfigureAwait(false);
                        await RefreshBufferedCheckpointsAsync().ConfigureAwait(false);
                        EventNotificationOutbox.MarkDelivered(batch);
                        bool hasBufferedNotifications = CompleteActiveBatch(batch.Manifest.BatchId);
                        lock (bufferLock) {
                            hasBufferedNotifications |= buffer.Count > 0;
                        }
                        Interlocked.Increment(ref resumedBatches);
                        if (hasBufferedNotifications) {
                            QueueFlush();
                        }
                    } catch (Exception exception) {
                        EventNotificationOutbox.RecordFailure(batch, exception);
                        EventNotificationOutboxBatch failed = EventNotificationOutbox.ListPending(outbox!)
                            .Single(candidate => string.Equals(
                                candidate.Manifest.BatchId,
                                batch.Manifest.BatchId,
                                StringComparison.Ordinal));
                        if (failed.Delivery.FailedAttempts >= deadLetterAfter) {
                            EventNotificationOutbox.MoveToDeadLetter(failed);
                            Interlocked.Increment(ref deadLetterBatches);
                            lock (bufferLock) {
                                if (string.Equals(activeBatchStem, failed.Manifest.BatchId, StringComparison.Ordinal)) {
                                    terminalBatchId = failed.Manifest.BatchId;
                                }
                            }
                            if (string.Equals(terminalBatchId, failed.Manifest.BatchId, StringComparison.Ordinal)) {
                                completed.TrySetException(new InvalidOperationException(
                                    $"Notification batch '{failed.Manifest.BatchId}' reached the dead-letter threshold; its checkpoint was not advanced."));
                            }
                            throw new InvalidOperationException(
                                $"Notification batch '{failed.Manifest.BatchId}' reached the dead-letter threshold; " +
                                "newer batches cannot be delivered past its unadvanced checkpoint.");
                        }
                        TimeSpan retry = retryPolicy.GetRemainingDelay(failed.Delivery);
                        return retry;
                    }
                }
                return idleDelay;
            } finally {
                flushGate.Release();
            }
        }

        async Task MonitorOutboxRetriesAsync(TimeSpan initialDelay, CancellationToken cancellationToken) {
            try {
                await OutboxRetryLoopAsync(initialDelay, ResumeOutboxAsync, cancellationToken).ConfigureAwait(false);
            } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            } catch (Exception exception) {
                completed.TrySetException(exception);
                throw;
            }
        }

        void QueueFlush() {
            lock (flushTaskLock) {
                pendingFlush = FlushAfterAsync(pendingFlush);
            }
        }

        Task QueueFlushAndWaitAsync() {
            lock (flushTaskLock) {
                pendingFlush = FlushAfterAsync(pendingFlush);
                return pendingFlush;
            }
        }

        async Task FlushAfterAsync(Task previous) {
            try {
                await previous.ConfigureAwait(false);
            } catch {
                // The first failure is already propagated through the completion source.
            }
            try {
                await FlushAsync().ConfigureAwait(false);
            } catch (Exception exception) {
                completed.TrySetException(exception);
                throw;
            }
        }

        void BufferNotification(object? projected, WatchDelivery delivery) {
            bool accepted;
            lock (bufferLock) {
                accepted = buffer.Count < notificationBufferCapacity;
                if (accepted) {
                    buffer.Add(new WatchBufferedNotification(projected, delivery));
                }
            }
            if (!accepted) {
                throw new InvalidOperationException(
                    $"The notification buffer reached its capacity of {notificationBufferCapacity} events before delivery completed.");
            }
            if (interval == null) {
                QueueFlush();
            }
        }

        async ValueTask ProcessAsync(WatchDelivery delivery, CancellationToken cancellationToken) {
            cancellationToken.ThrowIfCancellationRequested();
            if (stopAfter > 0 && Volatile.Read(ref processed) >= stopAfter) {
                return;
            }
            EventObject source = delivery.Source;
            object? projected = definition != null
                ? EventDefinitionEngine.CreateRecord(definition, source)
                : projectionPlan == null
                    ? source
                    : EventTypeCatalog.CreateEventRule(source, projectionPlan);
            if (projected is EventTypeRecord record && matchesPreset?.Invoke(record) == false) {
                projected = null;
            }
            if (projected == null) {
                if (bufferNotifications) {
                    BufferNotification(null, delivery);
                } else {
                    await AdvanceCheckpointsAsync(new[] { delivery }).ConfigureAwait(false);
                }
                return;
            }
            screen?.View.Add(projected);
            string serialized = screen != null && jsonLines == null
                ? string.Empty
                : JsonSerializer.Serialize(ProjectWatched(projected, sections), JsonOptions);
            if (jsonLines != null) {
                jsonLines.WriteLine(serialized);
            } else if (screen == null) {
                lock (Console.Out) {
                    Console.WriteLine(serialized);
                }
            }
            if (bufferNotifications) {
                BufferNotification(projected, delivery);
            } else {
                jsonLines?.Flush();
                await AdvanceCheckpointsAsync(new[] { delivery }).ConfigureAwait(false);
            }
            int count = Interlocked.Increment(ref processed);
            if (stopAfter > 0 && count >= stopAfter) {
                completed.TrySetResult(true);
            }
        }

        await using var deliveryQueue = new EventDeliveryQueue<WatchDelivery>(
            deliveryQueueCapacity,
            ProcessAsync);
        var admission = new WatchAdmission<WatchDelivery>(deliveryQueue);

        void Accept(EventObject source, WatchCheckpointContext checkpoint) {
            Interlocked.Increment(ref received);
            if (!admission.TryAccept(new WatchDelivery(source, checkpoint))) {
                completed.TrySetException(new InvalidOperationException(
                    $"The watcher delivery queue reached its capacity of {deliveryQueueCapacity} events. " +
                    "No event was silently discarded; the watcher is stopping."));
                return;
            }
        }

        WatchSource[] sourcePlans = logs.Length > 0
            ? CreateLogWatchSources(logs, filter, machine, collector)
            : CreateTypedWatchSources(types, definition, preset?.Preset, collector);
        string targetComputer = string.IsNullOrWhiteSpace(machine) ? Environment.MachineName : machine!;
        var watchers = new List<WatcherInfo>();
        DateTime startedUtc = DateTime.UtcNow;
        using var backgroundCancellation = new CancellationTokenSource();
        Task timerTask = Task.CompletedTask;
        Task outboxRetryTask = Task.CompletedTask;
        try {
            TimeSpan initialOutboxRetryDelay = await ResumeOutboxAsync().ConfigureAwait(false);
            // A dry run leaves saved positions as they are, also their names.
            if (checkpointStore != null && definition == null && !mailDryRun) {
                IReadOnlyDictionary<string, IReadOnlyCollection<string>> checkpointMigrations = sourcePlans
                    .Where(static plan => plan.LegacyCheckpointContainers.Length > 0)
                    .GroupBy(
                        static plan => plan.CheckpointContainer,
                        StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(
                        static group => group.Key,
                        static group => (IReadOnlyCollection<string>)group
                            .SelectMany(static plan => plan.LegacyCheckpointContainers)
                            .Distinct(StringComparer.OrdinalIgnoreCase)
                            .ToArray(),
                        StringComparer.OrdinalIgnoreCase);
                await checkpointStore.MigrateCheckpointContainersAsync(
                    checkpointConsumer,
                    targetComputer,
                    checkpointMigrations).ConfigureAwait(false);
            }
            var checkpoints = new List<WatchCheckpointContext>(sourcePlans.Length);
            foreach (WatchSource plan in sourcePlans) {
                EventStoreCheckpoint? savedCheckpoint = checkpointStore == null
                    ? null
                    : await checkpointStore.GetCheckpointAsync(
                        checkpointConsumer,
                        targetComputer,
                        plan.CheckpointContainer).ConfigureAwait(false);
                if (mailDryRun && checkpointStore != null) {
                    foreach (string legacyContainer in plan.LegacyCheckpointContainers) {
                        savedCheckpoint ??= await checkpointStore.GetCheckpointAsync(
                            checkpointConsumer,
                            targetComputer,
                            legacyContainer).ConfigureAwait(false);
                    }
                }
                checkpoints.Add(new WatchCheckpointContext(targetComputer, plan.TargetLog, plan.CheckpointContainer, savedCheckpoint));
            }
            jsonLines?.Begin(continues: checkpoints.Exists(static checkpoint => checkpoint.Current != null));
            foreach ((WatchSource plan, WatchCheckpointContext checkpoint) in sourcePlans.Zip(checkpoints)) {
                string? savedBookmark = checkpoint.Current?.BookmarkXml;
                bool restarts = savedBookmark != null &&
                    !await CheckpointLog.CanContinueAsync(machine, plan.TargetLog, checkpoint.Current!, newest: null, ignoreStaleBookmark, CancellationToken.None).ConfigureAwait(false);
                IReadOnlyList<EventLogSubscriptionQuery> queries = EventSubscriptionPlanner.CreateQueries(new EventSubscriptionDefinition {
                    LogName = plan.TargetLog,
                    MachineName = machine,
                    Filter = plan.Filter,
                    OriginalLogName = plan.OriginalLogName,
                    ReadMode = EventReadMode.StructuredDataAndMessage,
                    Start = savedBookmark == null
                        ? EventLogSubscriptionStart.Future
                        : restarts ? EventLogSubscriptionStart.Oldest : EventLogSubscriptionStart.AfterBookmark,
                    BookmarkXml = restarts ? null : savedBookmark,
                    StrictBookmark = !ignoreStaleBookmark
                });
                WatcherInfo watcher = WatcherManager.StartWatcher(
                    null,
                    queries,
                    eventObject => Accept(eventObject, checkpoint),
                    namedEvents: leaves);
                watcher.SubscriptionFailed += (_, failure) => {
                    if (failure.Terminal) {
                        completed.TrySetException(failure.Exception);
                    }
                };
                watcher.ActionException += (_, exception) =>
                    completed.TrySetException(exception);
                if (watcher.LastSubscriptionFailure is { Terminal: true } startupFailure) {
                    completed.TrySetException(startupFailure.Exception);
                }
                watchers.Add(watcher);
            }
            if (!string.IsNullOrWhiteSpace(readyFile)) {
                WriteJsonFileAtomically(readyFile!, new {
                    Ready = true,
                    ProcessId = Environment.ProcessId,
                    StartedUtc = startedUtc,
                    SourceCount = sourcePlans.Length,
                    Type = types.Select(static type => type.ToString()).ToArray(),
                    Definition = definition?.Name,
                    Preset = preset?.Preset.ToString(),
                    Logs = logs
                });
            }
            timerTask = interval.HasValue
                ? PeriodicFlushAsync(interval.Value, QueueFlushAndWaitAsync, backgroundCancellation.Token)
                : Task.CompletedTask;
            if (!string.IsNullOrWhiteSpace(outbox)) {
                outboxRetryTask = MonitorOutboxRetriesAsync(
                    initialOutboxRetryDelay,
                    backgroundCancellation.Token);
            }
            ConsoleCancelEventHandler handler = (_, eventArgs) => {
                eventArgs.Cancel = true;
                completed.TrySetResult(true);
            };
            Console.CancelKeyPress += handler;
            screen?.Start(() => completed.TrySetResult(true));
            try {
                Task wait = Task.WhenAny(completed.Task, deliveryQueue.Completion).Unwrap();
                if (timeout.HasValue) {
                    Task finished = await Task.WhenAny(wait, Task.Delay(timeout.Value)).ConfigureAwait(false);
                    if (finished == wait) {
                        await wait.ConfigureAwait(false);
                    }
                } else {
                    await wait.ConfigureAwait(false);
                }
            } finally {
                foreach (WatcherInfo watcher in watchers) {
                    watcher.Dispose();
                }
                Console.CancelKeyPress -= handler;
                backgroundCancellation.Cancel();
                try { await timerTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
                try { await outboxRetryTask.ConfigureAwait(false); } catch (OperationCanceledException) { }
            }
            deliveryQueue.Complete();
            await deliveryQueue.Completion.ConfigureAwait(false);
            screen?.Dispose();
            Task queued;
            lock (flushTaskLock) {
                queued = pendingFlush;
            }
            await queued.ConfigureAwait(false);
            await FlushAsync().ConfigureAwait(false);
            foreach (string note in notes) {
                Console.Error.WriteLine(note);
            }
            jsonLines?.Flush();
            if (!string.IsNullOrWhiteSpace(summaryFile)) {
                EventDeliveryQueueSnapshot queueHealth = deliveryQueue.GetSnapshot();
                EventNotificationOutboxHealth? outboxHealth = string.IsNullOrWhiteSpace(outbox)
                    ? null
                    : EventNotificationOutbox.GetHealth(outbox!);
                int pendingNotifications;
                lock (bufferLock) {
                    pendingNotifications = buffer.Count;
                }
                WriteJsonFileAtomically(summaryFile!, new {
                    Received = Volatile.Read(ref received),
                    Observed = Volatile.Read(ref received),
                    Enqueued = queueHealth.Accepted,
                    Processed = Volatile.Read(ref processed),
                    StartedUtc = startedUtc,
                    CompletedUtc = DateTime.UtcNow,
                    StopAfter = stopAfter,
                    SourceCount = sourcePlans.Length,
                    CheckpointStore = checkpointStore?.Path,
                    CheckpointConsumer = checkpointStore == null ? null : checkpointConsumer,
                    DeliveryQueueCapacity = queueHealth.Capacity,
                    DeliveryQueueHighWatermark = queueHealth.HighWatermark,
                    DeliveryQueuePending = queueHealth.Pending,
                    DeliveryQueueOldestPendingUtc = queueHealth.OldestPendingUtc,
                    DeliveryQueueOldestPendingSeconds = queueHealth.OldestPendingAge.TotalSeconds,
                    NotificationBufferCapacity = notificationBufferCapacity,
                    PendingNotifications = pendingNotifications,
                    DeliveredBatches = Volatile.Read(ref deliveredBatches),
                    ResumedBatches = Volatile.Read(ref resumedBatches),
                    DeadLetterBatches = Volatile.Read(ref deadLetterBatches),
                    OutboxPendingBatches = outboxHealth?.PendingBatches,
                    OutboxFailedAttempts = outboxHealth?.FailedAttempts,
                    OutboxOldestPendingUtc = outboxHealth?.OldestPendingUtc,
                    OutboxOldestPendingSeconds = outboxHealth?.OldestPendingAge.TotalSeconds,
                    OutboxTotalBytes = outboxHealth?.TotalBytes,
                    OutboxPendingBytes = outboxHealth?.PendingBytes,
                    OutboxDeliveredBytes = outboxHealth?.DeliveredBytes,
                    OutboxDeadLetterBytes = outboxHealth?.DeadLetterBytes,
                    OutboxStagingBytes = outboxHealth?.StagingBytes,
                    OutboxMaximumBatchBytes = outboxLimits.MaximumBatchBytes,
                    OutboxMaximumBytes = outboxLimits.MaximumOutboxBytes,
                    OutboxMaximumPendingBatches = outboxLimits.MaximumPendingBatches
                });
            }
        } finally {
            screen?.Dispose();
            foreach (WatcherInfo watcher in watchers) {
                watcher.Dispose();
            }
        }
        return 0;
    }
}

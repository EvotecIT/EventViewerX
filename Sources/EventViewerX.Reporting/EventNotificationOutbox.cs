using System.Text.Json;

namespace EventViewerX.Reporting;

/// <summary>Publishes a rendered notification batch as one atomic, retry-safe outbox directory.</summary>
public static partial class EventNotificationOutbox {
    /// <summary>
    /// Writes the report, email bodies, and batch manifest to a temporary directory before atomically
    /// publishing the completed directory. Reusing an existing batch identifier is idempotent, also after the delivered batch
    /// was removed to make room for others. The returned directory does not exist then.
    /// </summary>
    /// <param name="outboxPath">Root directory that owns completed notification batches.</param>
    /// <param name="batchId">File-name-safe identifier for this delivery attempt.</param>
    /// <param name="report">Rendered report model for the batch.</param>
    /// <param name="email">Rendered transport-neutral email payload.</param>
    /// <param name="eventCount">Number of events included in the batch.</param>
    /// <param name="cancellationToken">Cancellation requested before publication.</param>
    /// <returns>The full path of the completed batch directory.</returns>
    public static string Save(
        string outboxPath,
        string batchId,
        EventReport report,
        EventEmailPackage email,
        int eventCount,
        CancellationToken cancellationToken = default) => Save(
            outboxPath,
            batchId,
            report,
            email,
            eventCount,
            Array.Empty<EventNotificationCheckpointBoundary>(),
            cancellationToken: cancellationToken);

    /// <summary>Persists a batch together with the checkpoint boundaries acknowledged by its delivery.</summary>
    public static string Save(
        string outboxPath,
        string batchId,
        EventReport report,
        EventEmailPackage email,
        int eventCount,
        IEnumerable<EventNotificationCheckpointBoundary> checkpoints,
        CancellationToken cancellationToken = default) => Save(
            outboxPath,
            batchId,
            report,
            email,
            eventCount,
            checkpoints,
            requiresExternalTransport: false,
            cancellationToken);

    /// <summary>Persists a batch together with its transport requirement and checkpoint boundaries.</summary>
    public static string Save(
        string outboxPath,
        string batchId,
        EventReport report,
        EventEmailPackage email,
        int eventCount,
        IEnumerable<EventNotificationCheckpointBoundary> checkpoints,
        bool requiresExternalTransport,
        CancellationToken cancellationToken = default) => Save(
            outboxPath,
            batchId,
            report,
            email,
            eventCount,
            checkpoints,
            requiresExternalTransport,
            new EventNotificationOutboxLimits(),
            cancellationToken);

    /// <summary>Persists a bounded batch while enforcing cross-process outbox capacity.</summary>
    public static string Save(
        string outboxPath,
        string batchId,
        EventReport report,
        EventEmailPackage email,
        int eventCount,
        IEnumerable<EventNotificationCheckpointBoundary> checkpoints,
        bool requiresExternalTransport,
        EventNotificationOutboxLimits limits,
        CancellationToken cancellationToken = default) => Save(
            outboxPath,
            batchId,
            report,
            email,
            eventCount,
            checkpoints,
            requiresExternalTransport,
            limits,
            transportProfileId: null,
            recipients: Array.Empty<string>(),
            cancellationToken: cancellationToken);

    /// <summary>Persists a bounded batch with its selected transport profile and recipients.</summary>
    public static string Save(
        string outboxPath,
        string batchId,
        EventReport report,
        EventEmailPackage email,
        int eventCount,
        IEnumerable<EventNotificationCheckpointBoundary> checkpoints,
        bool requiresExternalTransport,
        EventNotificationOutboxLimits limits,
        string? transportProfileId,
        IEnumerable<string> recipients,
        CancellationToken cancellationToken = default) {

        if (string.IsNullOrWhiteSpace(outboxPath)) {
            throw new ArgumentException("Outbox path cannot be empty.", nameof(outboxPath));
        }
        ValidateBatchId(batchId);
        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        if (email == null) {
            throw new ArgumentNullException(nameof(email));
        }
        if (eventCount < 0) {
            throw new ArgumentOutOfRangeException(nameof(eventCount));
        }
        if (limits == null) {
            throw new ArgumentNullException(nameof(limits));
        }
        EventNotificationCheckpointBoundary[] checkpointSnapshot = SnapshotCheckpoints(checkpoints);
        if (recipients == null) {
            throw new ArgumentNullException(nameof(recipients));
        }
        string[] recipientSnapshot = recipients.Select(static recipient => recipient?.Trim() ?? string.Empty).ToArray();
        if (recipientSnapshot.Any(string.IsNullOrWhiteSpace)) {
            throw new ArgumentException("Notification recipients cannot be empty.", nameof(recipients));
        }

        string outboxDirectory = Path.GetFullPath(outboxPath);
        Directory.CreateDirectory(outboxDirectory);
        string completedDirectory = Path.Combine(outboxDirectory, batchId);
        using FileStream writeLock = AcquireWriteLock(
            outboxDirectory,
            limits.WriteLockTimeout,
            cancellationToken);
        if (Directory.Exists(completedDirectory) || WasDeliveredAndRemoved(outboxDirectory, batchId)) {
            return completedDirectory;
        }

        DateTime persistedUtc = DateTime.UtcNow;
        var manifest = new EventNotificationBatchManifest {
            BatchId = batchId,
            EventCount = eventCount,
            Title = report.Title,
            PersistedUtc = persistedUtc,
            RequiresExternalTransport = requiresExternalTransport,
            TransportProfileId = transportProfileId,
            Recipients = recipientSnapshot,
            Checkpoints = checkpointSnapshot
        };
        string reportHtml = EventReportHtmlRenderer.Render(report);
        string manifestJson = JsonSerializer.Serialize(manifest, EventReportingJsonContext.Default.EventNotificationBatchManifest);
        long batchBytes = GetUtf8Bytes(reportHtml) +
                          GetUtf8Bytes(email.Html) +
                          GetUtf8Bytes(email.PlainText) +
                          GetUtf8Bytes(manifestJson);
        if (batchBytes > limits.MaximumBatchBytes) {
            throw new InvalidOperationException(
                $"Notification batch '{batchId}' requires {batchBytes} bytes, exceeding the configured " +
                $"{limits.MaximumBatchBytes}-byte batch limit.");
        }
        EventNotificationOutboxUsage usage = GetUsage(outboxDirectory, locked: true);
        if (usage.PendingBatches >= limits.MaximumPendingBatches) {
            throw new InvalidOperationException(
                $"Notification outbox already contains {usage.PendingBatches} pending batches, reaching the configured limit.");
        }
        long excessBytes = usage.TotalBytes + batchBytes - limits.MaximumOutboxBytes;
        // Delivered batches are only removed when that makes enough room.
        if (excessBytes > 0 && excessBytes <= usage.ReclaimableBytes) {
            excessBytes -= RemoveOldestDelivered(outboxDirectory, usage, excessBytes);
        }
        if (excessBytes > 0) {
            throw new InvalidOperationException(
                $"Notification outbox would exceed the configured {limits.MaximumOutboxBytes}-byte limit by {excessBytes} bytes, " +
                "and removing delivered batches does not make enough room.");
        }

        string pendingDirectory = completedDirectory + ".pending-" + Guid.NewGuid().ToString("N");
        Directory.CreateDirectory(pendingDirectory);
        try {
            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllText(
                Path.Combine(pendingDirectory, "report.html"),
                reportHtml,
                new UTF8Encoding(false));
            cancellationToken.ThrowIfCancellationRequested();
            File.WriteAllText(
                Path.Combine(pendingDirectory, "email.html"),
                email.Html,
                new UTF8Encoding(false));
            File.WriteAllText(
                Path.Combine(pendingDirectory, "email.txt"),
                email.PlainText,
                new UTF8Encoding(false));
            File.WriteAllText(
                Path.Combine(pendingDirectory, "batch.json"),
                manifestJson,
                new UTF8Encoding(false));
            cancellationToken.ThrowIfCancellationRequested();

            try {
                Directory.Move(pendingDirectory, completedDirectory);
            } catch (IOException) when (Directory.Exists(completedDirectory)) {
                // Another retry published the same immutable batch first.
            }
            return completedDirectory;
        } finally {
            if (Directory.Exists(pendingDirectory)) {
                Directory.Delete(pendingDirectory, recursive: true);
            }
        }
    }

    /// <summary>Loads complete, not-yet-delivered batches in persistence order.</summary>
    public static IReadOnlyList<EventNotificationOutboxBatch> GetPending(string outboxPath) =>
        LoadBodies(ListPending(outboxPath));

    /// <summary>
    /// Lists the batches of <see cref="GetPending"/> without the message bodies, which can be large. Load those with
    /// <see cref="LoadBodies(EventNotificationOutboxBatch)"/> for the batch that is sent next.
    /// </summary>
    internal static IReadOnlyList<EventNotificationOutboxBatch> ListPending(string outboxPath) => ReadPending(outboxPath);

    /// <summary>Returns the batch with its message bodies.</summary>
    internal static EventNotificationOutboxBatch LoadBodies(EventNotificationOutboxBatch batch) => new(
        batch.DirectoryPath,
        batch.Manifest,
        batch.Delivery,
        File.ReadAllText(Path.Combine(batch.DirectoryPath, "email.html")),
        File.ReadAllText(Path.Combine(batch.DirectoryPath, "email.txt")));

    private static IReadOnlyList<EventNotificationOutboxBatch> LoadBodies(IEnumerable<EventNotificationOutboxBatch> batches) {
        var result = new List<EventNotificationOutboxBatch>();
        foreach (EventNotificationOutboxBatch batch in batches) {
            try {
                result.Add(LoadBodies(batch));
            } catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException &&
                                                !Directory.Exists(batch.DirectoryPath)) {
                // Another process delivered or moved this batch after it was listed.
            }
        }
        return result;
    }

    private static IReadOnlyList<EventNotificationOutboxBatch> ReadPending(string outboxPath) {
        if (string.IsNullOrWhiteSpace(outboxPath)) {
            throw new ArgumentException("Outbox path cannot be empty.", nameof(outboxPath));
        }
        string root = Path.GetFullPath(outboxPath);
        if (!Directory.Exists(root)) {
            return Array.Empty<EventNotificationOutboxBatch>();
        }
        var result = new List<EventNotificationOutboxBatch>();
        foreach (string directory in Directory.GetDirectories(root)) {
            string name = Path.GetFileName(directory);
            if (name.Contains(".pending-", StringComparison.Ordinal) ||
                string.Equals(name, "dead-letter", StringComparison.OrdinalIgnoreCase)) {
                continue;
            }
            // Delivered batches stay for a long time, so their content is not read again.
            EventNotificationDeliveryState delivery = ReadDeliveryState(directory, locked: false);
            if (delivery.DeliveredUtc.HasValue) {
                continue;
            }
            string manifestPath = Path.Combine(directory, "batch.json");
            string htmlPath = Path.Combine(directory, "email.html");
            string textPath = Path.Combine(directory, "email.txt");
            if (!File.Exists(manifestPath) || !File.Exists(htmlPath) || !File.Exists(textPath)) {
                if (!Directory.Exists(directory)) {
                    // A delivered batch was removed to make room after the directories were listed.
                    continue;
                }
                throw new InvalidDataException($"Outbox batch '{directory}' is incomplete.");
            }
            string manifestJson = File.ReadAllText(manifestPath);
            using JsonDocument manifestDocument = JsonDocument.Parse(manifestJson);
            if (!manifestDocument.RootElement.TryGetProperty(
                    nameof(EventNotificationBatchManifest.SchemaVersion),
                    out JsonElement schemaVersion) ||
                schemaVersion.ValueKind != JsonValueKind.Number ||
                !schemaVersion.TryGetInt32(out _)) {
                throw new InvalidDataException(
                    $"Outbox batch '{directory}' has no explicit manifest schema version and cannot be delivered safely.");
            }
            EventNotificationBatchManifest? manifest =
                JsonSerializer.Deserialize(manifestJson, EventReportingJsonContext.Default.EventNotificationBatchManifest);
            if (manifest == null || string.IsNullOrWhiteSpace(manifest.BatchId) ||
                !string.Equals(manifest.BatchId, name, StringComparison.Ordinal)) {
                throw new InvalidDataException($"Outbox batch '{directory}' has invalid identity metadata.");
            }
            if (manifest.SchemaVersion != 1 &&
                manifest.SchemaVersion != EventNotificationBatchManifest.CurrentSchemaVersion) {
                throw new InvalidDataException(
                    $"Outbox batch '{directory}' uses unsupported manifest schema {manifest.SchemaVersion}. " +
                    $"This build supports schema {EventNotificationBatchManifest.CurrentSchemaVersion}; " +
                    "upgrade the reader or restore a compatible binary before delivery or checkpoint advancement.");
            }
            if (manifest.EventCount < 0 || manifest.PersistedUtc == default) {
                throw new InvalidDataException($"Outbox batch '{directory}' has invalid persistence metadata.");
            }
            manifest.Checkpoints = SnapshotCheckpoints(
                manifest.Checkpoints ?? Array.Empty<EventNotificationCheckpointBoundary>());
            manifest.Recipients ??= Array.Empty<string>();
            if (manifest.SchemaVersion == 1 && manifest.RequiresExternalTransport &&
                !delivery.TransportAcknowledgedUtc.HasValue) {
                throw new InvalidDataException(
                    $"Outbox batch '{directory}' uses schema 1 without bound recipients. " +
                    "It cannot be delivered automatically; resolve it with a compatible reader or manual recovery.");
            }
            result.Add(new EventNotificationOutboxBatch(
                directory,
                manifest,
                delivery,
                html: string.Empty,
                plainText: string.Empty));
        }
        return result.OrderBy(static batch => batch.Manifest.PersistedUtc)
            .ThenBy(static batch => batch.Manifest.BatchId, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Returns pending-batch count, retry count, and oldest age for health reporting.</summary>
    public static EventNotificationOutboxHealth GetHealth(string outboxPath) {
        IReadOnlyList<EventNotificationOutboxBatch> pending = ListPending(outboxPath);
        EventNotificationOutboxUsage usage = GetUsage(Path.GetFullPath(outboxPath));
        return new EventNotificationOutboxHealth(
            pending.Count,
            pending.Sum(static batch => batch.Delivery.FailedAttempts),
            pending.Count == 0 ? null : pending.Min(static batch => batch.Manifest.PersistedUtc),
            usage.TotalBytes,
            usage.PendingBytes,
            usage.DeliveredBytes,
            usage.DeadLetterBytes,
            usage.StagingBytes);
    }

    /// <summary>
    /// Loads the oldest contiguous pending batches whose retry backoff has elapsed, without bypassing an older batch.
    /// </summary>
    public static IReadOnlyList<EventNotificationOutboxBatch> GetReady(
        string outboxPath,
        EventNotificationRetryPolicy? retryPolicy = null,
        DateTime? nowUtc = null) {

        retryPolicy ??= new EventNotificationRetryPolicy();
        retryPolicy.Validate();
        DateTime now = (nowUtc ?? DateTime.UtcNow).ToUniversalTime();
        var ready = new List<EventNotificationOutboxBatch>();
        foreach (EventNotificationOutboxBatch batch in ListPending(outboxPath)) {
            if (!retryPolicy.IsReady(batch.Delivery, now)) {
                break;
            }
            ready.Add(batch);
        }
        return LoadBodies(ready);
    }

    /// <summary>Records one failed delivery attempt atomically without changing the batch payload.</summary>
    public static void RecordFailure(EventNotificationOutboxBatch batch, Exception exception) {
        if (batch == null) {
            throw new ArgumentNullException(nameof(batch));
        }
        if (exception == null) {
            throw new ArgumentNullException(nameof(exception));
        }
        using FileStream writeLock = AcquireBatchMutationLock(batch.DirectoryPath);
        EventNotificationDeliveryState current = ReadDeliveryState(batch.DirectoryPath, locked: true);
        current.FailedAttempts++;
        current.LastAttemptUtc = DateTime.UtcNow;
        string error = exception.GetType().Name + ": " + exception.Message.Trim();
        current.LastError = error.Length <= 2048 ? error : error.Substring(0, 2048);
        WriteDeliveryState(batch.DirectoryPath, current);
    }

    /// <summary>Records an acknowledged delivery atomically.</summary>
    public static void MarkDelivered(EventNotificationOutboxBatch batch) {
        if (batch == null) {
            throw new ArgumentNullException(nameof(batch));
        }
        using FileStream writeLock = AcquireBatchMutationLock(batch.DirectoryPath);
        EventNotificationDeliveryState current = ReadDeliveryState(batch.DirectoryPath, locked: true);
        current.LastAttemptUtc = DateTime.UtcNow;
        current.LastError = null;
        current.TransportAcknowledgedUtc ??= current.LastAttemptUtc;
        current.DeliveredUtc = current.LastAttemptUtc;
        WriteDeliveryState(batch.DirectoryPath, current);
    }

    /// <summary>Persists downstream transport acknowledgement before checkpoint completion.</summary>
    public static void MarkTransportAcknowledged(EventNotificationOutboxBatch batch) {
        if (batch == null) {
            throw new ArgumentNullException(nameof(batch));
        }
        using FileStream writeLock = AcquireBatchMutationLock(batch.DirectoryPath);
        EventNotificationDeliveryState current = ReadDeliveryState(batch.DirectoryPath, locked: true);
        current.LastAttemptUtc = DateTime.UtcNow;
        current.LastError = null;
        current.TransportAcknowledgedUtc = current.LastAttemptUtc;
        WriteDeliveryState(batch.DirectoryPath, current);
    }

    /// <summary>Moves a repeatedly failing batch into the outbox dead-letter directory.</summary>
    public static string MoveToDeadLetter(EventNotificationOutboxBatch batch) {
        if (batch == null) {
            throw new ArgumentNullException(nameof(batch));
        }
        string root = Path.GetDirectoryName(batch.DirectoryPath) ??
            throw new InvalidDataException("Outbox batch has no parent directory.");
        using FileStream writeLock = AcquireWriteLock(
            root,
            TimeSpan.FromSeconds(30),
            CancellationToken.None);
        string deadLetterRoot = Path.Combine(root, "dead-letter");
        Directory.CreateDirectory(deadLetterRoot);
        string batchName = Path.GetFileName(batch.DirectoryPath);
        ValidateBatchId(batchName);
        string destination = Path.Combine(deadLetterRoot, batchName);
        if (Directory.Exists(destination)) {
            throw new IOException($"Dead-letter batch '{destination}' already exists.");
        }
        Directory.Move(batch.DirectoryPath, destination);
        return destination;
    }

    private static FileStream AcquireBatchMutationLock(string batchDirectory) {
        string root = Path.GetDirectoryName(batchDirectory) ??
            throw new InvalidDataException("Outbox batch has no parent directory.");
        return AcquireWriteLock(
            root,
            TimeSpan.FromSeconds(30),
            CancellationToken.None);
    }

    /// <param name="directory">Directory of the batch.</param>
    /// <param name="locked">The caller holds the lock of the outbox, so nobody replaces the file.</param>
    private static EventNotificationDeliveryState ReadDeliveryState(string directory, bool locked) {
        string path = Path.Combine(directory, "delivery.json");
        string json;
        try {
            json = RetryWhileInUse(() => {
                // A reader must not keep a sender from recording the delivery.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(stream);
                return reader.ReadToEnd();
            });
        } catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) {
            // While the file is replaced, it is missing for a moment. The other file of the replacement is there then.
            if (!locked && HasStateFile(directory)) {
                using FileStream writeLock = AcquireBatchMutationLock(directory);
                return ReadDeliveryState(directory, locked: true);
            }
            return new EventNotificationDeliveryState();
        }
        return JsonSerializer.Deserialize(json, EventReportingJsonContext.Default.EventNotificationDeliveryState) ??
            throw new InvalidDataException($"Outbox delivery state '{path}' is empty.");
    }

    private static bool HasStateFile(string directory) {
        try {
            return Directory.GetFiles(directory).Select(Path.GetFileName).Any(static name =>
                name == "delivery.json" || name!.StartsWith(".", StringComparison.Ordinal));
        } catch (DirectoryNotFoundException) {
            return false;
        }
    }

    private static void WriteDeliveryState(string directory, EventNotificationDeliveryState state) {
        string path = Path.Combine(directory, "delivery.json");
        string json = JsonSerializer.Serialize(state, EventReportingJsonContext.Default.EventNotificationDeliveryState);
        // A mail that was sent but not recorded would be sent again, so a program that has the file open is waited for.
        RetryWhileInUse(() => {
            FilePublication.WriteText(path, json);
            return true;
        });
    }

    private static T RetryWhileInUse<T>(Func<T> action) {
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (true) {
            try {
                return action();
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException &&
                                                exception is not FileNotFoundException and not DirectoryNotFoundException &&
                                                stopwatch.Elapsed < TimeSpan.FromSeconds(5)) {
                Thread.Sleep(20);
            }
        }
    }

    private static void ValidateBatchId(string batchId) {
        if (string.IsNullOrWhiteSpace(batchId)) {
            throw new ArgumentException("Batch identifier cannot be empty.", nameof(batchId));
        }
        if (!string.Equals(batchId, Path.GetFileName(batchId), StringComparison.Ordinal) ||
            batchId == "." || batchId == ".." ||
            batchId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            batchId.EndsWith(".", StringComparison.Ordinal) || batchId.EndsWith(" ", StringComparison.Ordinal)) {
            throw new ArgumentException("Batch identifier must be a file-name-safe value without path segments.", nameof(batchId));
        }
        // Readers skip directories with these names, so such a batch would never be sent. The files are the outbox's own.
        if (string.Equals(batchId, "dead-letter", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(batchId, LockFileName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(batchId, DeliveredFileName, StringComparison.OrdinalIgnoreCase) ||
            batchId.Contains(".pending-", StringComparison.Ordinal)) {
            throw new ArgumentException(
                $"Batch identifier cannot be 'dead-letter', '{LockFileName}' or '{DeliveredFileName}', or contain '.pending-', because the outbox uses these names itself.",
                nameof(batchId));
        }
    }

    private static EventNotificationCheckpointBoundary[] SnapshotCheckpoints(
        IEnumerable<EventNotificationCheckpointBoundary> checkpoints) {

        if (checkpoints == null) {
            throw new ArgumentNullException(nameof(checkpoints));
        }
        var snapshot = new List<EventNotificationCheckpointBoundary>();
        foreach (EventNotificationCheckpointBoundary? checkpoint in checkpoints) {
            if (checkpoint == null ||
                string.IsNullOrWhiteSpace(checkpoint.Consumer) ||
                string.IsNullOrWhiteSpace(checkpoint.Computer) ||
                string.IsNullOrWhiteSpace(checkpoint.Container)) {
                throw new InvalidDataException(
                    "Notification checkpoint boundaries require consumer, computer, and container identities.");
            }
            if (checkpoint.ExpectedExists && !checkpoint.ExpectedUpdatedAtUtc.HasValue) {
                throw new InvalidDataException(
                    "An existing notification checkpoint boundary requires its expected update time.");
            }
            var candidate = new EventNotificationCheckpointBoundary {
                Consumer = checkpoint.Consumer.Trim(),
                Computer = checkpoint.Computer.Trim(),
                Container = checkpoint.Container.Trim(),
                RecordId = checkpoint.RecordId,
                BookmarkXml = checkpoint.BookmarkXml,
                BoundaryIdentity = checkpoint.BoundaryIdentity,
                ExpectedExists = checkpoint.ExpectedExists,
                ExpectedRecordId = checkpoint.ExpectedRecordId,
                ExpectedBookmarkXml = checkpoint.ExpectedBookmarkXml,
                ExpectedUpdatedAtUtc = checkpoint.ExpectedUpdatedAtUtc?.ToUniversalTime()
            };
            if (snapshot.Any(existing =>
                    string.Equals(existing.Consumer, candidate.Consumer, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(existing.Computer, candidate.Computer, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(existing.Container, candidate.Container, StringComparison.OrdinalIgnoreCase))) {
                throw new InvalidDataException(
                    $"Notification batch contains duplicate checkpoint boundary '{candidate.Consumer}' for {candidate.Computer}/{candidate.Container}.");
            }
            snapshot.Add(candidate);
        }
        return snapshot.ToArray();
    }

    private static int GetUtf8Bytes(string value) => Encoding.UTF8.GetByteCount(value ?? string.Empty);
}

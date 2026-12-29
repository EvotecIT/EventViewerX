using System.Diagnostics;

namespace EventViewerX.Reporting;

public static partial class EventNotificationOutbox {
    private const string LockFileName = ".eventviewerx-outbox.lock";
    // Contains the marker of an unfinished batch, so no reader takes it for a batch to send.
    private const string RemovedMarker = ".pending-removed-";

    private static FileStream AcquireWriteLock(
        string outboxDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken) {

        string lockPath = Path.Combine(outboxDirectory, LockFileName);
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (true) {
            cancellationToken.ThrowIfCancellationRequested();
            try {
                return new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    FileOptions.None);
            } catch (IOException) when (stopwatch.Elapsed < timeout) {
                Thread.Sleep(50);
            }
        }
    }

    private static EventNotificationOutboxUsage GetUsage(string root) {
        if (!Directory.Exists(root)) {
            return new EventNotificationOutboxUsage();
        }

        var usage = new EventNotificationOutboxUsage();
        foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) {
            if (string.Equals(Path.GetFileName(file), LockFileName, StringComparison.Ordinal)) {
                continue;
            }
            usage.TotalBytes += GetFileBytes(file);
        }

        foreach (string directory in Directory.GetDirectories(root)) {
            string name = Path.GetFileName(directory);
            long bytes = GetDirectoryBytes(directory);
            if (string.Equals(name, "dead-letter", StringComparison.OrdinalIgnoreCase)) {
                usage.DeadLetterBytes += bytes;
                continue;
            }
            if (name.Contains(".pending-", StringComparison.Ordinal)) {
                usage.StagingBytes += bytes;
                if (name.Contains(RemovedMarker, StringComparison.Ordinal)) {
                    usage.Removed.Add((directory, bytes));
                }
                continue;
            }

            EventNotificationDeliveryState delivery = ReadDeliveryState(directory);
            if (delivery.DeliveredUtc.HasValue) {
                usage.DeliveredBytes += bytes;
                usage.Delivered.Add((delivery.DeliveredUtc.Value, directory, bytes));
            } else if (Directory.Exists(directory)) {
                usage.PendingBatches++;
                usage.PendingBytes += bytes;
            }
        }
        return usage;
    }

    /// <summary>Removes delivered batches, the oldest first, and returns the bytes that this freed.</summary>
    private static long RemoveOldestDelivered(EventNotificationOutboxUsage usage, long requiredBytes) {
        long freed = 0;
        foreach ((string directory, long bytes) in usage.Removed) {
            // An earlier removal could not finish.
            if (TryDelete(directory)) {
                freed += bytes;
            }
        }
        foreach ((_, string directory, long bytes) in usage.Delivered.OrderBy(static batch => batch.DeliveredUtc)) {
            if (freed >= requiredBytes) {
                break;
            }
            // An interrupted removal must not leave a directory that looks like an undelivered batch.
            string removed = directory + RemovedMarker + Guid.NewGuid().ToString("N");
            try {
                Directory.Move(directory, removed);
            } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                // Someone is reading this batch. A later one can be removed instead.
                continue;
            }
            if (TryDelete(removed)) {
                freed += bytes;
            }
        }
        return freed;
    }

    private static bool TryDelete(string directory) {
        try {
            Directory.Delete(directory, recursive: true);
            return true;
        } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
            return false;
        }
    }

    // Another process can remove a delivered batch while the sizes are read.
    private static long GetDirectoryBytes(string directory) {
        try {
            return Directory.GetFiles(directory, "*", SearchOption.AllDirectories).Sum(GetFileBytes);
        } catch (DirectoryNotFoundException) {
            return 0;
        }
    }

    private static long GetFileBytes(string path) {
        try {
            return new FileInfo(path).Length;
        } catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException) {
            return 0;
        }
    }

    private sealed class EventNotificationOutboxUsage {
        internal int PendingBatches { get; set; }
        internal List<(DateTime DeliveredUtc, string Directory, long Bytes)> Delivered { get; } = new();
        internal List<(string Directory, long Bytes)> Removed { get; } = new();
        internal long TotalBytes { get; set; }
        internal long PendingBytes { get; set; }
        internal long DeliveredBytes { get; set; }
        internal long DeadLetterBytes { get; set; }
        internal long StagingBytes { get; set; }
    }
}

using System.Diagnostics;
using System.Text.Json;

namespace EventViewerX.Reporting;

public static partial class EventNotificationOutbox {
    private const string LockFileName = ".eventviewerx-outbox.lock";
    // Contains the marker of an unfinished batch, so no reader takes it for a batch to send.
    private const string RemovedMarker = ".pending-removed-";
    // The directory of a batch shows that it was sent. This file does so for delivered batches that made room for others.
    private const string DeliveredFileName = ".eventviewerx-outbox.delivered.json";
    private const int MaximumDeliveredIdentifiers = 10000;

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

    private static EventNotificationOutboxUsage GetUsage(string root, bool locked = false) {
        if (!Directory.Exists(root)) {
            return new EventNotificationOutboxUsage();
        }

        var usage = new EventNotificationOutboxUsage();
        foreach (string file in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) {
            if (Path.GetFileName(file) is LockFileName or DeliveredFileName) {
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
                if (GetRemovedIdentifier(directory) != null) {
                    usage.Removed.Add((directory, bytes));
                }
                continue;
            }

            EventNotificationDeliveryState delivery = ReadDeliveryState(directory, locked);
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
    private static long RemoveOldestDelivered(string root, EventNotificationOutboxUsage usage, long requiredBytes) {
        long freed = 0;
        // An earlier removal that could not finish is tried again.
        List<(string Directory, long Bytes)> removed = usage.Removed.ToList();
        using IEnumerator<(DateTime DeliveredUtc, string Directory, long Bytes)> delivered =
            usage.Delivered.OrderBy(static batch => batch.DeliveredUtc).GetEnumerator();
        while (true) {
            while (freed + removed.Sum(static batch => batch.Bytes) < requiredBytes && delivered.MoveNext()) {
                // An interrupted removal must not leave a directory that looks like an undelivered batch.
                string target = delivered.Current.Directory + RemovedMarker + Guid.NewGuid().ToString("N");
                try {
                    Directory.Move(delivered.Current.Directory, target);
                    removed.Add((target, delivered.Current.Bytes));
                } catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) {
                    // Someone is reading this batch. A later one can be removed instead.
                }
            }
            if (removed.Count == 0) {
                return freed;
            }
            // Until this file is written, the names of the renamed directories tell that the batches were sent.
            RememberDelivered(root, removed.Select(static batch => GetRemovedIdentifier(batch.Directory)!));
            freed += removed.Where(static batch => TryDelete(batch.Directory)).Sum(static batch => batch.Bytes);
            removed.Clear();
            if (freed >= requiredBytes) {
                return freed;
            }
        }
    }

    /// <summary>Whether a batch was delivered and then removed to make room.</summary>
    private static bool WasDeliveredAndRemoved(string root, string batchId) =>
        ReadDeliveredIdentifiers(root).Contains(batchId, IdentifierComparer(root)) ||
        Directory.GetDirectories(root).Any(directory => IdentifierComparer(root).Equals(GetRemovedIdentifier(directory), batchId));

    /// <summary>
    /// The batch that a directory held before it was renamed for removal. Null for every other directory: version 5.0.0
    /// accepted batch names that contain the marker, and such a batch may not have been sent.
    /// </summary>
    private static string? GetRemovedIdentifier(string directory) {
        string name = Path.GetFileName(directory);
        int marker = name.LastIndexOf(RemovedMarker, StringComparison.Ordinal);
        return marker > 0 && Guid.TryParseExact(name.Substring(marker + RemovedMarker.Length), "N", out _)
            ? name.Substring(0, marker)
            : null;
    }

    /// <summary>Batches are directories, so their names are equal when the file system says so.</summary>
    private static StringComparer IdentifierComparer(string root) =>
        FileSystemPathIdentity.IsCaseSensitive(root) ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    private static void RememberDelivered(string root, IEnumerable<string> batchIds) {
        string[] known = ReadDeliveredIdentifiers(root);
        string[] all = known.Concat(batchIds).Distinct(IdentifierComparer(root)).ToArray();
        if (all.Length == known.Length) {
            return;
        }
        FilePublication.WriteText(
            Path.Combine(root, DeliveredFileName),
            JsonSerializer.Serialize(
                all.Skip(Math.Max(0, all.Length - MaximumDeliveredIdentifiers)).ToArray(),
                EventReportingJsonContext.Default.StringArray));
    }

    private static string[] ReadDeliveredIdentifiers(string root) {
        string path = Path.Combine(root, DeliveredFileName);
        if (!File.Exists(path)) {
            return Array.Empty<string>();
        }
        try {
            return JsonSerializer.Deserialize(File.ReadAllText(path), EventReportingJsonContext.Default.StringArray) ??
                Array.Empty<string>();
        } catch (JsonException exception) {
            throw new InvalidDataException(
                $"'{path}' can't be read, so it is unknown which removed batches were already sent. " +
                "Restore it, or delete it to accept that a repeated batch is sent again.",
                exception);
        }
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
        internal long ReclaimableBytes => Delivered.Sum(static batch => batch.Bytes) + Removed.Sum(static batch => batch.Bytes);
        internal long TotalBytes { get; set; }
        internal long PendingBytes { get; set; }
        internal long DeliveredBytes { get; set; }
        internal long DeadLetterBytes { get; set; }
        internal long StagingBytes { get; set; }
    }
}

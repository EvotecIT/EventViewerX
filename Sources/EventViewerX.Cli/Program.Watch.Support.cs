using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    internal static string CreateWatchCheckpointContainer(string logName, string xpath) {
        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(logName + "\n" + xpath));
        return logName + "|" + BitConverter.ToString(hash).Replace("-", string.Empty);
    }

    private static void WriteJsonFileAtomically(string path, object value) {
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory);
        }
        string temporaryPath = fullPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try {
            File.WriteAllText(temporaryPath, JsonSerializer.Serialize(value, JsonOptions), new UTF8Encoding(false));
            File.Move(temporaryPath, fullPath, overwrite: true);
        } finally {
            if (File.Exists(temporaryPath)) {
                File.Delete(temporaryPath);
            }
        }
    }

    private static StreamWriter? CreateJsonLinesWriter(string? path) {
        if (string.IsNullOrWhiteSpace(path)) {
            return null;
        }
        string fullPath = Path.GetFullPath(path);
        string? directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory);
        }
        return new StreamWriter(
            new FileStream(fullPath, FileMode.Create, FileAccess.Write, FileShare.Read),
            new UTF8Encoding(false),
            bufferSize: 65536);
    }

    private static async Task PeriodicFlushAsync(TimeSpan interval, Func<Task> flush, CancellationToken cancellationToken) {
        if (interval <= TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }
        while (true) {
            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
            await flush().ConfigureAwait(false);
        }
    }

    private static async Task OutboxRetryLoopAsync(
        TimeSpan initialDelay,
        Func<Task<TimeSpan>> resume,
        CancellationToken cancellationToken) {

        if (initialDelay < TimeSpan.Zero) {
            throw new ArgumentOutOfRangeException(nameof(initialDelay));
        }
        TimeSpan delay = initialDelay;
        while (true) {
            if (delay > TimeSpan.Zero) {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
            }
            cancellationToken.ThrowIfCancellationRequested();
            delay = await resume().ConfigureAwait(false);
            if (delay <= TimeSpan.Zero) {
                delay = TimeSpan.FromMilliseconds(100);
            }
        }
    }

    private sealed class WatchCheckpointContext {
        internal WatchCheckpointContext(string computer, string container, EventStoreCheckpoint? current) {
            Computer = computer;
            Container = container;
            Current = current;
        }

        internal string Computer { get; }
        internal string Container { get; }
        internal EventStoreCheckpoint? Current { get; set; }
    }

    private sealed class WatchDelivery {
        internal WatchDelivery(EventObject source, WatchCheckpointContext checkpoint) {
            Source = source;
            Checkpoint = checkpoint;
        }

        internal EventObject Source { get; }
        internal WatchCheckpointContext Checkpoint { get; }
    }

    private sealed class WatchBufferedNotification {
        internal WatchBufferedNotification(object? projected, WatchDelivery delivery) {
            Projected = projected;
            Delivery = delivery;
        }

        internal object? Projected { get; }
        internal WatchDelivery Delivery { get; }
    }
}

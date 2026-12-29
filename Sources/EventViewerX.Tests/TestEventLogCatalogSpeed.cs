using System.Diagnostics.Eventing.Reader;
using Xunit;

namespace EventViewerX.Tests;

public class TestEventLogCatalogSpeed {
    [Fact]
    public void ParallelReadsKeepTheOrderAndTheLimit() {
        int running = 0, most = 0;
        int[] result = EventLogCatalog.SelectInOrder(Enumerable.Range(0, 20), 3, item => {
            int now = Interlocked.Increment(ref running);
            lock (this) { most = Math.Max(most, now); }
            Thread.Sleep(20 - item);
            Interlocked.Decrement(ref running);
            return item;
        }).ToArray();

        Assert.Equal(Enumerable.Range(0, 20), result);
        Assert.InRange(most, 1, 3);
    }

    [Fact]
    public void StoppingEarlyWaitsForReadsThatStarted() {
        int running = 0;
        _ = EventLogCatalog.SelectInOrder(Enumerable.Range(0, 20), 4, item => {
            Interlocked.Increment(ref running);
            Thread.Sleep(30);
            Interlocked.Decrement(ref running);
            return item;
        }).First();

        Assert.Equal(0, Volatile.Read(ref running));
    }

    [Fact]
    public void ProvidersOfAListedLogAreReadWhenAskedFor() {
        if (!OperatingSystem.IsWindows()) { return; }
        using var configuration = new EventLogConfiguration("Application");

        EventLogDetails log = Assert.Single(EventLogCatalog.DisplayEventLogs(new[] { "Applicatio?" }));

        Assert.Equal(configuration.ProviderNames.OrderBy(static name => name), log.ProviderNames.OrderBy(static name => name));
    }
}

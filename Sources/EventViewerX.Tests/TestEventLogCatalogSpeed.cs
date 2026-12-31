using Xunit;

using EventViewerX.Native;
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
        using var configuration = new EventLogConfiguration("Application", EventLogSession.Local);

        EventLogDetails log = Assert.Single(EventLogCatalog.DisplayEventLogResults(new[] { "Applicatio?" })).Details!;

        Assert.Equal(configuration.ProviderNames.OrderBy(static name => name), log.ProviderNames.OrderBy(static name => name));
    }

    [Fact]
    public void ListedProvidersAreReadWhenUsedAndAheadOfSomebodyWhoWantsThemAll() {
        int[] reads = new int[6];
        var reader = new EventProviderDetailReader(6, 3, index => {
            Interlocked.Increment(ref reads[index]);
            return new EventProviderDetails { DisplayName = index.ToString() };
        });

        Assert.Equal("4", reader.Get(4).DisplayName);
        Assert.Equal(1, reads.Sum());
        for (int index = 0; index < 6; index++) { Assert.Equal(index.ToString(), reader.Get(index).DisplayName); }
        Assert.All(reads, static count => Assert.Equal(1, count));
    }

    [Fact]
    public void AListedProviderKnowsTheSameAsOneThatIsReadAtOnce() {
        if (!OperatingSystem.IsWindows()) return;
        string[] name = { "Microsoft-Windows-Kernel-General" };
        EventProviderMetadataSnapshot expected = EventLogCatalog.GetProviders(null, name).Single().Provider!;

        EventProviderMetadataSnapshot listed = EventLogCatalog.GetProviders(new EventLogCatalogQuery { ReadDetailsOnDemand = true }, name).Single().Provider!;

        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(expected), System.Text.Json.JsonSerializer.Serialize(listed));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ListingStopsWhenItIsCancelled(bool onDemand) {
        if (!OperatingSystem.IsWindows()) return;
        using var cancellation = new System.Threading.CancellationTokenSource();
        using IEnumerator<EventProviderCatalogResult> providers = EventLogCatalog.GetProviders(new EventLogCatalogQuery { ReadDetailsOnDemand = onDemand }, null, cancellation.Token).GetEnumerator();
        Assert.True(providers.MoveNext());

        cancellation.Cancel();

        Assert.Throws<OperationCanceledException>(() => providers.MoveNext());
    }

    [Fact]
    public void FailedHelpLinkIsReportedOnceItWasRead() {
        var provider = new EventProviderMetadataSnapshot("Contoso", static () => new EventProviderDetails { Diagnostics = new[] { "Tasks: broken" } }, static () => (null, "HelpLink: timeout"));

        Assert.Equal(new[] { "Tasks: broken" }, provider.Diagnostics);
        Assert.Null(provider.HelpLink);
        Assert.Equal(new[] { "Tasks: broken", "HelpLink: timeout" }, provider.Diagnostics);
    }

    [Fact]
    public void ProvidersComeInTheOrderOfTheirNames() {
        if (!OperatingSystem.IsWindows()) return;
        string[] names = EventLogCatalog.GetProviders(null, new[] { "Microsoft-Windows-Kernel-*" }).Select(static result => result.ProviderName).ToArray();

        Assert.True(names.Length > 1);
        Assert.Equal(names.OrderBy(static name => name, StringComparer.OrdinalIgnoreCase), names);
    }
}

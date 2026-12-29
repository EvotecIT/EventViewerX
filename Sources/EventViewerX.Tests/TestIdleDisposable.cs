using System;
using System.Threading;
using Xunit;

namespace EventViewerX.Tests;

public class TestIdleDisposable {
    [Fact]
    public void ClosesWhenIdleAndOpensAgain() {
        int opened = 0;
        using var closed = new SemaphoreSlim(0);
        var shared = new IdleDisposable<Resource>(() => { opened++; return new Resource(closed); }, TimeSpan.FromMilliseconds(50));

        // An earlier use that ended must not close it for one that still runs.
        shared.Use(first => {
            shared.Use(second => { Assert.Same(first, second); return true; });
            Assert.False(closed.Wait(200));
            return true;
        });
        Assert.True(closed.Wait(TimeSpan.FromSeconds(30)));
        Assert.Equal(1, opened);

        shared.Use(static _ => true);
        Assert.Equal(2, opened);
        Assert.True(closed.Wait(TimeSpan.FromSeconds(30)));
    }

    private sealed class Resource(SemaphoreSlim closed) : IDisposable {
        public void Dispose() => closed.Release();
    }
}

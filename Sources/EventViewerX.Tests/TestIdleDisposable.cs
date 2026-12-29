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
        using (var first = shared.Acquire()) {
            var second = shared.Acquire();
            Assert.Same(first.Value, second.Value);
            second.Dispose();
            second.Dispose();
            Assert.False(closed.Wait(200));
        }
        Assert.True(closed.Wait(TimeSpan.FromSeconds(30)));
        Assert.Equal(1, opened);

        shared.Acquire().Dispose();
        Assert.Equal(2, opened);
        Assert.True(closed.Wait(TimeSpan.FromSeconds(30)));
    }

    [Fact]
    public void FailureIsSharedForAWhile() {
        int attempts = 0;
        var shared = new IdleDisposable<Resource>(() => throw new TimeoutException($"No answer {++attempts}"), TimeSpan.FromMinutes(5));

        Assert.Throws<TimeoutException>(() => shared.Acquire());
        Assert.Equal("No answer 1", Assert.Throws<InvalidOperationException>(() => shared.Acquire()).Message);

        shared = new IdleDisposable<Resource>(() => throw new TimeoutException($"No answer {++attempts}"), TimeSpan.Zero);
        Assert.Throws<TimeoutException>(() => shared.Acquire());
        Assert.Throws<TimeoutException>(() => shared.Acquire());
    }

    private sealed class Resource(SemaphoreSlim closed) : IDisposable {
        public void Dispose() => closed.Release();
    }
}

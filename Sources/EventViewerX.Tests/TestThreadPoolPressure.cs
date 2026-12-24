using System.Diagnostics;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

/// <summary>Work that must finish while other code occupies the whole thread pool.</summary>
[Collection("NativeOperationLifetime")]
public sealed class TestThreadPoolPressure {
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(4);

    [Fact]
    public void ProcessOutputIsReadWhileThePoolIsBusy() {
        using var pressure = new PoolPressure();

        string output = BoundedProcessRunner.Run(
            new ProcessStartInfo("hostname") {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
            },
            TimeSpan.FromSeconds(30),
            CancellationToken.None);

        Assert.NotEmpty(output);
    }

    [Fact]
    public void SubscriptionDeliversWhileThePoolIsBusy() {
        if (!OperatingSystem.IsWindows()) return;
        using var pressure = new PoolPressure();
        using var delivered = new ManualResetEventSlim();

        using var subscription = new EventLogSubscription(
            new EventLogSubscriptionQuery("System") {
                Start = EventLogSubscriptionStart.Oldest, ReadMode = EventReadMode.Metadata
            },
            _ => delivered.Set());

        bool arrived = delivered.Wait(Deadline);
        pressure.Release();

        Assert.True(arrived);
    }

    [Fact]
    public void CancellationStopsASubscriptionWhileThePoolIsBusy() {
        if (!OperatingSystem.IsWindows()) return;
        using var cancellation = new CancellationTokenSource();
        using var subscription = new EventLogSubscription(
            new EventLogSubscriptionQuery("System") { ReadMode = EventReadMode.Metadata },
            _ => { },
            cancellationToken: cancellation.Token);
        using var pressure = new PoolPressure();

        cancellation.Cancel();
        bool stopped = subscription.IsStopped;
        pressure.Release();

        Assert.True(stopped);
    }

    [Fact]
    public void LateResultIsCleanedUpWhileThePoolIsBusy() {
        using var pressure = new PoolPressure();
        using var cancellation = new CancellationTokenSource();
        using var finish = new ManualResetEventSlim();
        using var cleaned = new ManualResetEventSlim();

        Assert.Throws<OperationCanceledException>(() => BoundedNativeOperation.Execute(
            () => {
                finish.Wait();
                return true;
            },
            30000,
            "timed out",
            cancellation.Token,
            _ => cleaned.Set(),
            operationAccepted: cancellation.Cancel));
        finish.Set();
        bool cleanedUp = cleaned.Wait(Deadline);
        pressure.Release();

        Assert.True(cleanedUp);
    }

    /// <summary>Blocks every pool thread. The pool adds only one or two threads a second, so queued work waits.</summary>
    private sealed class PoolPressure : IDisposable {
        private readonly ManualResetEventSlim _release = new();
        private readonly CountdownEvent _blockers;

        internal PoolPressure() {
            ThreadPool.GetMinThreads(out int minimum, out _);
            int count = Math.Max(minimum, ThreadPool.ThreadCount) + 64;
            _blockers = new CountdownEvent(count);
            for (int index = 0; index < count; index++) {
                ThreadPool.UnsafeQueueUserWorkItem(_ => {
                    _release.Wait();
                    _blockers.Signal();
                }, null);
            }
        }

        internal void Release() => _release.Set();

        public void Dispose() {
            Release();
            _blockers.Wait();
            _blockers.Dispose();
            _release.Dispose();
        }
    }
}

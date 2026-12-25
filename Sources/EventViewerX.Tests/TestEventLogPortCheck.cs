using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

[Collection("NativeOperationLifetime")]
public sealed class TestEventLogPortCheck {
    private static string NewHost() => $"evx-{Guid.NewGuid():N}.invalid";

    [Theory]
    [InlineData(null, 2, false)]
    [InlineData(49665, 1, false)]
    [InlineData(49665, 2, true)]
    public void OnlyAKnownPortThatFailsTwiceIsBlockedAndTheAnswerIsReused(int? port, int failures, bool blocked) {
        string host = NewHost();
        int lookups = 0;
        int attempts = 0;
        void Check() => EventLogPortCheck.EnsureOpen(
            host,
            135,
            30000,
            CancellationToken.None,
            _ => { lookups++; return port; },
            (_, _) => ++attempts > failures);

        for (int read = 0; read < 2; read++) {
            if (blocked) {
                var failure = Assert.Throws<EventLogPortBlockedException>(Check);
                Assert.Equal((host, port), (failure.MachineName, (int?)failure.Port));
                Assert.Contains("Remote Event Log Management", failure.Message);
            } else {
                Check();
            }
        }

        Assert.Equal(1, lookups);
        Assert.True(attempts <= 2);
        EventLogSessionManager.ClearHostCache(host);
        attempts = 2;
        Check();
        Assert.Equal(2, lookups);
    }

    [Fact]
    public void ReadsAndSessionsRefuseABlockedComputerBeforeASessionOpens() {
        if (!OperatingSystem.IsWindows()) return;

        // This computer answers RPC on port 135, and 127.0.0.2 is not taken for the local computer.
        const string host = "127.0.0.2";
        if (RpcEndpointProbe.Probe(host, 135, 2000, CancellationToken.None) != RpcEndpointProbeStatus.Connected) return;
        EventLogSessionManager.ClearHostCache(host);
        try {
            Assert.Throws<EventLogPortBlockedException>(() => EventLogPortCheck.EnsureOpen(
                host, 135, 30000, CancellationToken.None, static _ => 49665, static (_, _) => false));

            Exception session = Assert.ThrowsAny<Exception>(() => WindowsEventRemoteSession.OpenBounded(
                host, null, EventLogAuthentication.Default, 5000, CancellationToken.None));
            using EventLogSessionOpenResult details = EventLogSessionManager.OpenSessionResult(host, 5000);
            Exception read = Assert.ThrowsAny<Exception>(() =>
                EventLogEngine.ReadChannel("System", null, host, new EventLogQueryOptions { MaxEvents = 1 }).ToList());

            Assert.IsType<EventLogPortBlockedException>(session);
            Assert.IsType<EventLogPortBlockedException>(read);
            Assert.Equal(EventLogSessionOpenStatus.RpcUnavailable, details.Status);
            Assert.Contains("TCP 49665", details.ErrorMessage);
            Assert.True(EventLogRemoteQueryFailureClassifier.TryClassify(host, read, out EventLogRemoteQueryFailureKind kind));
            Assert.Equal(EventLogRemoteQueryFailureKind.HostUnavailable, kind);
        } finally {
            EventLogSessionManager.ClearHostCache(host);
        }
    }

    [Theory]
    [InlineData(1135, 135)]
    [InlineData(135, 1135)]
    public void AnotherEndpointPortInTheQueryOrTheSettingsSkipsTheCheck(int queryPort, int settingsPort) {
        int original = Settings.RpcProbePort;
        try {
            Settings.RpcProbePort = settingsPort;
            EventLogPortCheck.EnsureOpen(NewHost(), queryPort, 30000, CancellationToken.None, static _ => 49665, static (_, _) => false);
        } finally {
            Settings.RpcProbePort = original;
        }
    }

    [Fact]
    public void AShortWaitDoesNotSpoilTheAnswerForTheNextCaller() {
        string host = NewHost();
        using var release = new ManualResetEventSlim();
        void Check(int timeout, CancellationToken cancellationToken = default) => EventLogPortCheck.EnsureOpen(
            host, 135, timeout, cancellationToken, _ => { release.Wait(); return 49665; }, static (_, _) => false);
        using var canceled = new CancellationTokenSource(20);

        Assert.Throws<TimeoutException>(() => Check(20));
        Assert.ThrowsAny<OperationCanceledException>(() => Check(30000, canceled.Token));
        release.Set();

        Assert.Throws<EventLogPortBlockedException>(() => Check(30000));
    }

    [Theory]
    [InlineData(1, "0100070200C201", 49665)]
    [InlineData(1, "01000F02000000", null)]
    [InlineData(0, "", null)]
    [InlineData(1, "0100", null)]
    public void AMapperAnswerHasAPortOnlyForATcpFloor(int towers, string floor, int? port) {
        byte[] answer = new byte[40].Concat(BitConverter.GetBytes(towers)).Concat(new byte[towers * 4 + 8])
            .Concat(new byte[] { 1, 0 }).Concat(Convert.FromHexString(floor)).ToArray();

        Assert.Equal(port, RpcEndpointMapper.ReadPort(answer));
    }
}

using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using EventViewerX.Forwarding;
using EventViewerX.Native;
using Xunit;

namespace EventViewerX.Tests;

public sealed class TestEventForwarding {
    private static readonly EventForwarderOptions Fast = new() {
        InitialRetryDelay = TimeSpan.FromMilliseconds(10),
        MaximumRetryDelay = TimeSpan.FromMilliseconds(20)
    };

    [Fact]
    public async Task SplunkReceivesEveryEventOnceAndInOrderAcrossBatches() {
        EventObject[] events = ReadEvents();
        using var server = new LoopbackHttpServer(static _ => (200, "{\"text\":\"Success\",\"code\":0}"));
        var target = new SplunkForwardTarget(server.Address, "test-token", allowUnencrypted: true) { Index = "windows" };
        using var forwarder = new EventForwarder(target, new EventForwarderOptions { MaximumBatchRecords = 3 });

        foreach (EventObject source in events) {
            await forwarder.SendAsync(source);
        }
        await forwarder.FlushAsync();

        Assert.True(server.Requests.Count > 1);
        Assert.All(server.Requests, static request => {
            Assert.Equal("/services/collector/event", request.Path);
            Assert.Equal("Splunk test-token", request.Authorization);
            Assert.False(string.IsNullOrEmpty(request.Channel));
        });
        JsonElement[] records = server.Requests.SelectMany(static request => ReadLines(request.Body)).ToArray();
        Assert.Equal(events.Select(static source => source.RecordId), records.Select(static record =>
            (long?)record.GetProperty("event").GetProperty("recordId").GetInt64()));
        EventObject first = events[0];
        Assert.Equal(first.MachineName, records[0].GetProperty("host").GetString());
        Assert.Equal(first.LogName, records[0].GetProperty("source").GetString());
        Assert.Equal("windows", records[0].GetProperty("index").GetString());
        Assert.Equal(
            new DateTimeOffset(first.TimeCreated.ToUniversalTime()).ToUnixTimeMilliseconds(),
            (long)(records[0].GetProperty("time").GetDecimal() * 1000));
        Assert.Equal(first.Message, records[0].GetProperty("event").GetProperty("message").GetString());
        Assert.Equal(first.Data.Count, records[0].GetProperty("event").GetProperty("data").EnumerateObject().Count());
        EventForwardStatistics statistics = forwarder.GetStatistics();
        Assert.Equal(events.Length, statistics.Delivered);
        Assert.True(statistics.IsComplete);
    }

    [Fact]
    public async Task ABusyServerReceivesTheSameBatchAgain() {
        int attempts = 0;
        using var server = new LoopbackHttpServer(_ => Interlocked.Increment(ref attempts) < 3
            ? (503, "{\"text\":\"Server is busy\",\"code\":9}")
            : (200, "{}"));
        using var forwarder = new EventForwarder(
            new SplunkForwardTarget(server.Address, "test-token", allowUnencrypted: true), Fast);

        await forwarder.SendAsync(ReadEvents()[0]);
        await forwarder.FlushAsync();

        Assert.Equal(3, server.Requests.Count);
        Assert.Single(server.Requests.Select(static request => request.Body).Distinct());
        Assert.Equal(2, forwarder.GetStatistics().Retries);
        Assert.Equal(1, forwarder.GetStatistics().Delivered);
    }

    [Fact]
    public async Task ARejectedTokenStopsDeliveryWithoutAnotherAttempt() {
        using var server = new LoopbackHttpServer(static _ => (403, "{\"text\":\"Invalid token\",\"code\":4}"));
        using var forwarder = new EventForwarder(
            new SplunkForwardTarget(server.Address, "secret-value", allowUnencrypted: true), Fast);
        EventObject source = ReadEvents()[0];

        await forwarder.SendAsync(source);
        EventForwardException failure = await Assert.ThrowsAsync<EventForwardException>(() => forwarder.FlushAsync());

        Assert.False(failure.IsTransient);
        Assert.Equal(403, failure.StatusCode);
        Assert.Contains("Invalid token", failure.Message);
        Assert.DoesNotContain("secret-value", failure.ToString());
        Assert.Single(server.Requests);
        Assert.False(forwarder.GetStatistics().IsComplete);
        // Later events must not appear to be accepted.
        await Assert.ThrowsAsync<EventForwardException>(() => forwarder.SendAsync(source));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("7200")]
    public async Task AnAnswerThatCannotBeReadIsStillJudgedByItsStatus(string retryAfter) {
        int attempts = 0;
        using var server = new LoopbackHttpServer(_ => Interlocked.Increment(ref attempts) == 1 ? (503, "{}") : (200, "{}")) {
            FailureHeaders = { ["Content-Type"] = "text/plain; charset=unknown-encoding", ["Retry-After"] = retryAfter }
        };
        using var forwarder = new EventForwarder(
            new SplunkForwardTarget(server.Address, "test-token", allowUnencrypted: true), Fast);

        await forwarder.SendAsync(ReadEvents()[0]);
        if (retryAfter == "0") {
            await forwarder.FlushAsync();
            Assert.Equal(1, forwarder.GetStatistics().Delivered);
            return;
        }

        // Two hours are longer than a delivery waits, and trying earlier would ignore the server.
        EventForwardException failure = await Assert.ThrowsAsync<EventForwardException>(() => forwarder.FlushAsync());
        Assert.True(failure.IsTransient);
        Assert.Equal(TimeSpan.FromHours(2), failure.RetryAfter);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task CancellingAFlushDoesNotWaitForAnEarlierDelivery() {
        using var release = new ManualResetEventSlim();
        using var server = new LoopbackHttpServer(_ => {
            release.Wait(TimeSpan.FromSeconds(30));
            return (200, "{}");
        });
        using var forwarder = new EventForwarder(
            new SplunkForwardTarget(server.Address, "test-token", allowUnencrypted: true),
            new EventForwarderOptions { MaximumBatchRecords = 1 });
        EventObject source = ReadEvents()[0];
        await forwarder.SendAsync(source);
        // Starts the delivery of the first event, without a token.
        await forwarder.SendAsync(source);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        Task flush = forwarder.FlushAsync(cancellation.Token);
        try {
            Assert.Same(flush, await Task.WhenAny(flush, Task.Delay(TimeSpan.FromSeconds(10))));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => flush);
            // The second event waits in the batch. A third one has no room, so it is not taken over.
            using var second = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => forwarder.SendAsync(source, second.Token));
            Assert.Equal(2, forwarder.GetStatistics().Accepted);
        } finally {
            release.Set();
        }
    }

    [Fact]
    public async Task ASingleRecordStaysWithinTheBatchLimit() {
        using var server = new LoopbackHttpServer(static _ => (200, "{}"));
        var target = new SplunkForwardTarget(server.Address, "test-token", allowUnencrypted: true);
        EventObject source = CreateEvent(1, new string('x', 200));
        async Task SendAsync(int maximumBatchBytes) {
            using var forwarder = new EventForwarder(target, new EventForwarderOptions { MaximumBatchBytes = maximumBatchBytes });
            await forwarder.SendAsync(source);
            await forwarder.FlushAsync();
        }

        await SendAsync(100_000);
        int complete = Encoding.UTF8.GetByteCount(Assert.Single(server.Requests).Body);
        // The record without its line feed is exactly as long as the limit, so the event is sent without its message.
        await SendAsync(complete - 1);

        Assert.InRange(Encoding.UTF8.GetByteCount(server.Requests[1].Body), 1, complete - 1);
    }

    [Fact]
    public void AnUnencryptedAddressNeedsConsent() {
        Assert.Throws<ArgumentException>(() => new SplunkForwardTarget(new Uri("http://splunk.example.com:8088"), "token"));
    }

    [Fact]
    public async Task SentinelReusesItsTokenAndReplacesARevokedOne() {
        int tokens = 0;
        using var server = new LoopbackHttpServer(request => {
            if (request.Path.EndsWith("/oauth2/v2.0/token", StringComparison.Ordinal)) {
                return (200, $"{{\"token_type\":\"Bearer\",\"expires_in\":3599,\"access_token\":\"token-{Interlocked.Increment(ref tokens)}\"}}");
            }
            // The first token works for two batches.
            return request.Authorization == "Bearer token-1" && request.Body.Contains("\"RecordId\":3", StringComparison.Ordinal)
                ? (401, "{\"error\":{\"code\":\"InvalidToken\"}}")
                : (204, string.Empty);
        });
        SentinelCredential credential = SentinelCredential.FromClientSecret(
            server.Address, "https://monitor.azure.com", "tenant", "client", "a&b=c");
        var target = new SentinelForwardTarget(server.Address, "dcr-1", "Custom-EventViewerX", credential, allowUnencrypted: true);
        using var forwarder = new EventForwarder(target, Fast);

        for (int recordId = 1; recordId <= 4; recordId++) {
            await forwarder.SendAsync(CreateEvent(recordId, "message"));
            await forwarder.FlushAsync();
        }

        LoopbackHttpServer.Request[] tokenRequests = server.Requests.Where(static request => request.Path.Contains("oauth2")).ToArray();
        Assert.Equal(2, tokenRequests.Length);
        Assert.Contains("client_secret=a%26b%3Dc", tokenRequests[0].Body);
        Assert.Contains("scope=https%3A%2F%2Fmonitor.azure.com%2F%2F.default", tokenRequests[0].Body);
        LoopbackHttpServer.Request upload = server.Requests.First(static request => !request.Path.Contains("oauth2"));
        Assert.Equal("/dataCollectionRules/dcr-1/streams/Custom-EventViewerX?api-version=2023-01-01", upload.Path);
        Assert.Equal(4, forwarder.GetStatistics().Delivered);
        Assert.Equal(0, forwarder.GetStatistics().Retries);
    }

    [Fact]
    public async Task SentinelBatchesStayWithinTheServiceLimit() {
        using var server = new LoopbackHttpServer(static _ => (204, string.Empty));
        var target = new SentinelForwardTarget(server.Address, "dcr-1", "Custom-EventViewerX",
            SentinelCredential.FromTokenProvider(static _ => Task.FromResult("token")), allowUnencrypted: true);
        using var forwarder = new EventForwarder(target, new EventForwarderOptions { MaximumBatchBytes = int.MaxValue });

        for (int recordId = 1; recordId <= 60; recordId++) {
            await forwarder.SendAsync(CreateEvent(recordId, new string('x', 30000)));
        }
        await forwarder.FlushAsync();

        Assert.All(server.Requests, static request => Assert.InRange(Encoding.UTF8.GetByteCount(request.Body), 1, 1_000_000));
        int[] ids = server.Requests.SelectMany(static request => JsonDocument.Parse(request.Body).RootElement.EnumerateArray())
            .Select(static row => row.GetProperty("RecordId").GetInt32()).ToArray();
        Assert.Equal(Enumerable.Range(1, 60), ids);
    }

    [Theory]
    [InlineData(SyslogProtocol.Tcp)]
    [InlineData(SyslogProtocol.Tls)]
    public async Task SyslogReconnectsWhenTheServerClosesTheConnection(SyslogProtocol protocol) {
        using X509Certificate2? certificate = protocol == SyslogProtocol.Tls ? ForwardingTestCertificate.Create() : null;
        using var server = new LoopbackSyslogServer(certificate, messagesPerConnection: 1);
        using var forwarder = new EventForwarder(new SyslogForwardTarget("127.0.0.1", protocol, server.Port) {
            ServerCertificateSha256 = certificate == null ? null : Convert.ToHexString(SHA256.HashData(certificate.RawData))
        }, Fast);

        for (int recordId = 1; recordId <= 3; recordId++) {
            await forwarder.SendAsync(CreateEvent(recordId, "Zażółć\r\nline"));
            await forwarder.FlushAsync();
            await server.ReceiveAsync(1);
            // Lets the close reach this side of the connection.
            await Task.Delay(200);
        }

        string[] messages = await server.ReceiveAsync(0);
        Assert.Equal(3, server.Connections);
        Assert.Equal(new[] { 1, 2, 3 }, messages.Select(static message => ReadSyslogJson(message).GetProperty("recordId").GetInt32()));
        // Facility 13 with severity 3 for an error, and a header with a name that is safe for syslog.
        Assert.StartsWith("<107>1 2026-01-02T03:04:05.000000Z HOST_1 EventViewerX - 1000 - {", messages[0]);
        Assert.DoesNotContain('\n', messages[0]);
        Assert.Equal("Zażółć\r\nline", ReadSyslogJson(messages[0]).GetProperty("message").GetString());
    }

    [Fact]
    public async Task SyslogOverTlsAcceptsOnlyATrustedOrNamedCertificate() {
        using X509Certificate2 certificate = ForwardingTestCertificate.Create();
        using var server = new LoopbackSyslogServer(certificate);
        using (var untrusted = new EventForwarder(new SyslogForwardTarget("localhost", SyslogProtocol.Tls, server.Port), Fast)) {
            await untrusted.SendAsync(CreateEvent(1, "message"));
            EventForwardException failure = await Assert.ThrowsAsync<EventForwardException>(() => untrusted.FlushAsync());
            Assert.False(failure.IsTransient);
            Assert.Contains("certificate", failure.Message);
        }
        using var trusted = new EventForwarder(new SyslogForwardTarget("localhost", SyslogProtocol.Tls, server.Port) {
            ServerCertificateSha256 = Convert.ToHexString(SHA256.HashData(certificate.RawData))
        }, Fast);

        await trusted.SendAsync(CreateEvent(2, "message"));
        await trusted.FlushAsync();
        Assert.Equal(2, ReadSyslogJson(Assert.Single(await server.ReceiveAsync(1))).GetProperty("recordId").GetInt32());
        // What a server sends after the handshake does not end the connection.
        int connections = server.Connections;
        await trusted.SendAsync(CreateEvent(3, "message"));
        await trusted.FlushAsync();
        await server.ReceiveAsync(1);
        Assert.Equal(connections, server.Connections);
    }

    [Fact]
    public async Task AFindingKeepsItsRuleAndEvidenceInSentinelAndSyslog() {
        EventObservation observation = EventObservation.Create(CreateEvent(7, "message"));
        EventDetectionPlan plan = EventDetectionPlan.Compile(new[] {
            new EventDetectionRule(new EventDetectionRuleDefinition {
                RuleId = "EVX-TEST-FORWARD",
                Title = "Forwarded finding",
                Severity = EventDetectionSeverity.High,
                EventIds = new[] { 1000 }
            })
        });
        EventDetectionFinding finding = Assert.Single(EventDetectionEngine.Evaluate(new[] { observation }, plan).Findings);
        using var azure = new LoopbackHttpServer(static _ => (204, string.Empty));
        using var syslog = new LoopbackSyslogServer();
        var sentinel = new SentinelForwardTarget(azure.Address, "dcr-1", "Custom-EventViewerX",
            SentinelCredential.FromTokenProvider(static _ => Task.FromResult("token")), allowUnencrypted: true);

        foreach (EventForwardTarget target in new EventForwardTarget[] {
            sentinel, new SyslogForwardTarget("127.0.0.1", SyslogProtocol.Tcp, syslog.Port)
        }) {
            using var forwarder = new EventForwarder(target);
            await forwarder.SendAsync(finding);
            await forwarder.FlushAsync();
        }

        JsonElement row = JsonDocument.Parse(Assert.Single(azure.Requests).Body).RootElement[0];
        Assert.Equal("Finding", row.GetProperty("RecordType").GetString());
        Assert.Equal("EVX-TEST-FORWARD", row.GetProperty("RuleId").GetString());
        Assert.Equal("High", row.GetProperty("Severity").GetString());
        string message = Assert.Single(await syslog.ReceiveAsync(1));
        Assert.StartsWith("<107>1 2026-01-02T03:04:05.000000Z HOST_1 EventViewerX - FINDING - {", message);
        foreach (JsonElement details in new[] { row.GetProperty("Details"), ReadSyslogJson(message) }) {
            Assert.Equal(observation.Identity, details.GetProperty("evidenceIdentities")[0].GetString());
        }
    }

    [Fact]
    public async Task AnEventLargerThanADatagramIsSentWithoutItsMessageAndCounted() {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        using var forwarder = new EventForwarder(
            new SyslogForwardTarget("127.0.0.1", SyslogProtocol.Udp, port) { MaximumMessageBytes = 2048 });

        await forwarder.SendAsync(CreateEvent(1, new string('x', 5000)));
        await forwarder.SendAsync(CreateEvent(2, "short"));
        await forwarder.FlushAsync();

        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        JsonElement large = ReadSyslogJson(Encoding.UTF8.GetString((await server.ReceiveAsync(deadline.Token)).Buffer));
        JsonElement small = ReadSyslogJson(Encoding.UTF8.GetString((await server.ReceiveAsync(deadline.Token)).Buffer));
        Assert.True(large.GetProperty("messageOmitted").GetBoolean());
        Assert.False(large.TryGetProperty("message", out _));
        Assert.Equal("short", small.GetProperty("message").GetString());
        Assert.Equal(1, forwarder.GetStatistics().Reduced);
        Assert.Equal(2, forwarder.GetStatistics().Delivered);
    }

#if NET10_0_OR_GREATER
    [Fact]
    public async Task ForwardingALogContinuesAfterTheLastDeliveredEvent() {
        const string log = "Application";
        string folder = Directory.CreateTempSubdirectory("evx-forward-").FullName;
        try {
            var store = new EventViewerX.Storage.EventStore(Path.Combine(folder, "positions.db"));
            int answered = 0;
            // The second delivery fails, so its events must be sent again by the next run.
            using var server = new LoopbackHttpServer(_ => Interlocked.Increment(ref answered) == 2 ? (400, "{}") : (200, "{}"));
            var target = new SplunkForwardTarget(server.Address, "token", allowUnencrypted: true);

            async Task RunAsync() {
                using var forwarder = new EventForwarder(target, Fast);
                var source = new EventViewerX.Cli.LogForwarder(
                    log, null, new EventFilter(), EventReadMode.StructuredData, store, "test", acceptGap: false);
                await source.ForwardAsync(forwarder, maximumEvents: 3, CancellationToken.None);
            }

            await RunAsync();
            await Assert.ThrowsAsync<EventForwardException>(RunAsync);
            await RunAsync();
            await RunAsync();

            long[][] batches = server.Requests.Select(static request => ReadLines(request.Body)
                .Select(static record => record.GetProperty("event").GetProperty("recordId").GetInt64()).ToArray()).ToArray();
            Assert.Equal(batches[1], batches[2]);
            long[] expected = EventLogEngine.ReadChannel(new EventLogChannelQuery(log) {
                Oldest = true, ReadMode = EventReadMode.Metadata, XPath = $"*[System[EventRecordID >= {batches[0][0]}]]", MaxEvents = 9
            }).Select(static source => source.RecordId!.Value).ToArray();
            Assert.Equal(expected, batches[0].Concat(batches[2]).Concat(batches[3]));
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task AFilteredLogContinuesWhenNoMatchFollowsTheSavedPosition() {
        const string log = "Application";
        string folder = Directory.CreateTempSubdirectory("evx-forward-").FullName;
        try {
            var store = new EventViewerX.Storage.EventStore(Path.Combine(folder, "positions.db"));
            EventObject saved = EventLogEngine.ReadChannel(new EventLogChannelQuery(log) {
                ReadMode = EventReadMode.Metadata, IncludeBookmark = true, MaxEvents = 2
            }).Last();
            using var server = new LoopbackHttpServer(static _ => (200, "{}"));
            using var forwarder = new EventForwarder(new SplunkForwardTarget(server.Address, "token", allowUnencrypted: true), Fast);
            // No event has this ID.
            var source = new EventViewerX.Cli.LogForwarder(
                log, null, new EventFilter { EventIds = new[] { 64999 } }, EventReadMode.StructuredData, store, "test", acceptGap: false);
            await store.AdvanceCheckpointAsync(new EventViewerX.Storage.EventStoreCheckpoint {
                Consumer = "test", Computer = source.Computer, Container = source.Container,
                RecordId = saved.RecordId, BookmarkXml = saved.BookmarkXml
            }, null, CancellationToken.None);

            Assert.Equal(0, await source.ForwardAsync(forwarder, maximumEvents: 0, CancellationToken.None));

            // The next run does not search the same events again.
            EventViewerX.Storage.EventStoreCheckpoint? reached =
                await store.GetCheckpointAsync("test", source.Computer, source.Container, CancellationToken.None);
            Assert.True(reached!.RecordId > saved.RecordId);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    // The log was replaced and has passed the saved position again.
    [InlineData("other event", false)]
    // Earlier versions saved only the position and the time of saving.
    [InlineData("saved before the event was written", false)]
    [InlineData("saved after the event was written", true)]
    [InlineData("same event", true)]
    // An earlier version moved the position and did not know the description.
    [InlineData("description of another position", true)]
    public async Task ALogThatWasReplacedIsNotContinued(string position, bool continues) {
        const string log = "Application";
        string folder = Directory.CreateTempSubdirectory("evx-forward-").FullName;
        try {
            string path = Path.Combine(folder, "positions.db");
            var store = new EventViewerX.Storage.EventStore(path);
            EventObject[] newest = EventLogEngine.ReadChannel(new EventLogChannelQuery(log) {
                ReadMode = EventReadMode.Metadata, IncludeBookmark = true, MaxEvents = 5
            }).ToArray();
            EventObject saved = newest[4];
            string identity = EventViewerX.Cli.CheckpointLog.CreateIdentity(saved, log)!;
            using var server = new LoopbackHttpServer(static _ => (200, "{}"));
            using var forwarder = new EventForwarder(new SplunkForwardTarget(server.Address, "token", allowUnencrypted: true), Fast);
            EventViewerX.Cli.LogForwarder Create(bool acceptGap) => new(
                log, null, new EventFilter(), EventReadMode.StructuredData, store, "test", acceptGap);
            await store.AdvanceCheckpointAsync(new EventViewerX.Storage.EventStoreCheckpoint {
                Consumer = "test", Computer = Create(false).Computer, Container = Create(false).Container,
                RecordId = saved.RecordId, BookmarkXml = saved.BookmarkXml,
                BoundaryIdentity = position switch {
                    "same event" => identity,
                    "other event" => saved.RecordId + ":" + EventViewerX.Cli.CheckpointLog.CreateIdentity(newest[3], log)!.Split(':')[1],
                    "description of another position" => "1:0000",
                    _ => null
                }
            }, null);
            if (position == "saved before the event was written") {
                new DBAClientX.SQLite().ExecuteNonQuery(path, "UPDATE evx_checkpoints SET updated_utc = '2001-01-01T00:00:00.0000000Z';");
            }

            if (continues) {
                await Create(acceptGap: false).ForwardAsync(forwarder, maximumEvents: 1, CancellationToken.None);
                JsonElement sent = Assert.Single(server.Requests.SelectMany(static request => ReadLines(request.Body)));
                Assert.Equal(saved.RecordId + 1, sent.GetProperty("event").GetProperty("recordId").GetInt64());
                return;
            }
            InvalidDataException refused = await Assert.ThrowsAsync<InvalidDataException>(
                () => Create(acceptGap: false).ForwardAsync(forwarder, maximumEvents: 1, CancellationToken.None));
            Assert.Contains("cleared or replaced", refused.Message);
            Assert.Contains("--ignore-stale-bookmark", refused.Message);
            Assert.Empty(server.Requests);

            await Create(acceptGap: true).ForwardAsync(forwarder, maximumEvents: 1, CancellationToken.None);
            JsonElement first = Assert.Single(server.Requests.SelectMany(static request => ReadLines(request.Body)));
            Assert.True(first.GetProperty("event").GetProperty("recordId").GetInt64() < saved.RecordId);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData("Application", "application")]
    // The first one is also the name that is used now.
    [InlineData("APPLICATION", "Application")]
    public async Task APositionBelongsToTheLogHoweverItsNameIsTyped(params string[] typed) {
        string folder = Directory.CreateTempSubdirectory("evx-forward-").FullName;
        try {
            var store = new EventViewerX.Storage.EventStore(Path.Combine(folder, "positions.db"));
            EventViewerX.Cli.LogForwarder Create(string log) => new(
                log, null, new EventFilter(), EventReadMode.StructuredData, store, "test", acceptGap: false);
            Assert.Equal(Create("Application").Container, Create("application").Container);

            // Version 5.0.0 kept the name the way it was typed.
            EventObject saved = EventLogEngine.ReadChannel(new EventLogChannelQuery("Application") {
                ReadMode = EventReadMode.Metadata, IncludeBookmark = true, MaxEvents = 5
            }).Last();
            foreach (string name in typed) {
                await store.AdvanceCheckpointAsync(new EventViewerX.Storage.EventStoreCheckpoint {
                    Consumer = "test", Computer = Environment.MachineName,
                    Container = EventViewerX.Cli.Program.CreateWatchCheckpointContainer(name, "forward:;"),
                    RecordId = saved.RecordId, BookmarkXml = saved.BookmarkXml
                }, null);
            }
            using var server = new LoopbackHttpServer(static _ => (200, "{}"));
            using var forwarder = new EventForwarder(new SplunkForwardTarget(server.Address, "token", allowUnencrypted: true), Fast);

            await Create("application").ForwardAsync(forwarder, maximumEvents: 1, CancellationToken.None);

            JsonElement sent = Assert.Single(server.Requests.SelectMany(static request => ReadLines(request.Body)));
            Assert.Equal(saved.RecordId + 1, sent.GetProperty("event").GetProperty("recordId").GetInt64());
            // The old names are gone, so forgetting the new one starts from the beginning.
            Assert.Equal(Create("Application").Container, Assert.Single(await store.GetCheckpointsAsync()).Container);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task EachSelectionOfLevelsHasItsOwnPositionAndContinuesAPositionOfVersion500() {
        const string log = "Application";
        string folder = Directory.CreateTempSubdirectory("evx-forward-").FullName;
        try {
            var store = new EventViewerX.Storage.EventStore(Path.Combine(folder, "positions.db"));
            EventViewerX.Cli.LogForwarder Create(params byte[] levels) => new(
                log, null, new EventFilter { Levels = levels }, EventReadMode.StructuredData, store, "test", acceptGap: false);
            string released = EventViewerX.Cli.Program.CreateWatchCheckpointContainer(log, "forward:;");
            Assert.Equal(3, new[] { Create(), Create(2), Create(2, 3) }.Select(static source => source.Container).Distinct().Count());

            EventObject newest = EventLogEngine.ReadChannel(new EventLogChannelQuery(log) {
                ReadMode = EventReadMode.Metadata, IncludeBookmark = true, MaxEvents = 1
            }).Single();
            await store.AdvanceCheckpointAsync(new EventViewerX.Storage.EventStoreCheckpoint {
                Consumer = "test", Computer = Environment.MachineName, Container = released,
                RecordId = newest.RecordId, BookmarkXml = newest.BookmarkXml
            }, null);
            using var server = new LoopbackHttpServer(static _ => (200, "{}"));
            using var forwarder = new EventForwarder(new SplunkForwardTarget(server.Address, "token", allowUnencrypted: true), Fast);

            await Create(0, 1, 2, 3, 4).ForwardAsync(forwarder, maximumEvents: 1, CancellationToken.None);

            Assert.All(server.Requests.SelectMany(static request => ReadLines(request.Body)), record =>
                Assert.True(record.GetProperty("event").GetProperty("recordId").GetInt64() > newest.RecordId));
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public async Task ARunWithAnEndTimeLeavesLaterEventsForTheNextRun() {
        const string log = "Application";
        string folder = Directory.CreateTempSubdirectory("evx-forward-").FullName;
        try {
            var store = new EventViewerX.Storage.EventStore(Path.Combine(folder, "positions.db"));
            using var server = new LoopbackHttpServer(static _ => (200, "{}"));
            using var forwarder = new EventForwarder(new SplunkForwardTarget(server.Address, "token", allowUnencrypted: true), Fast);
            async Task<long> RunAsync(EventFilter filter) => await new EventViewerX.Cli.LogForwarder(
                log, null, filter, EventReadMode.StructuredData, store, "test", acceptGap: false)
                .ForwardAsync(forwarder, maximumEvents: 2, CancellationToken.None);

            Assert.Equal(0, await RunAsync(new EventFilter { EndTime = new DateTime(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc) }));

            Assert.Equal(2, await RunAsync(new EventFilter()));
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(1722, true)]
    [InlineData(1753, true)]
    [InlineData(1460, true)]
    [InlineData(5, false)]
    [InlineData(15007, false)]
    [InlineData(15001, false)]
    public void OnlyFailuresThatCanPassAreTriedAgainWhileFollowing(int error, bool isPassing) {
        Assert.Equal(isPassing, EventViewerX.Cli.Program.IsPassing(new System.ComponentModel.Win32Exception(error)));
        Assert.True(EventViewerX.Cli.Program.IsPassing(new TimeoutException()));
    }
#endif

    private static EventObject[] ReadEvents() {
        string path = Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "Tests", "Logs", "NamedFilterExamples.evtx"));
        return EventLogEngine.ReadFile(new EventLogFileQuery(path) {
            Oldest = true,
            ReadMode = EventReadMode.StructuredDataAndMessage
        }).ToArray();
    }

    private static EventObject CreateEvent(long recordId, string message) {
        var metadata = new NativeEventMetadata(
            "Contoso-Service", null, id: 1000, qualifiers: null, level: 2, task: null, opcode: null, keywords: null,
            timeCreated: new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc), recordId: recordId, activityId: null,
            relatedActivityId: null, processId: null, threadId: null, logName: "Application", machineName: "HOST 1",
            userId: null, version: null);
        return new EventObject(
            new NativeEventMessage(metadata, message, "Error", string.Empty, string.Empty, Array.Empty<string>(), null,
                "en-US", EventMessageRenderStatus.Rendered, 0),
            "HOST 1", "Application");
    }

    private static IEnumerable<JsonElement> ReadLines(string body) => body
        .Split('\n', StringSplitOptions.RemoveEmptyEntries)
        .Select(static line => JsonDocument.Parse(line).RootElement);

    private static JsonElement ReadSyslogJson(string message) =>
        JsonDocument.Parse(message[message.IndexOf('{')..]).RootElement;
}

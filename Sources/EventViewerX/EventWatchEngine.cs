using System.Runtime.CompilerServices;
using System.Threading.Channels;
using System.Xml.Linq;

namespace EventViewerX;

/// <summary>Streams events as Windows writes them, from the same queries that read finished logs.</summary>
/// <remarks>
/// A stream runs until it is canceled, reaches the query's MaxEvents, or no source is left. Every log of every computer
/// has its own subscription, so one that can't be opened doesn't stop the others. Files and end times can't be watched.
/// </remarks>
public static class EventWatchEngine {
    private const int Buffered = 256;

    /// <summary>Streams new events of a channel or structured query.</summary>
    /// <param name="query">Channels and filters, such as those from <see cref="EventQueryPlanner"/>.</param>
    /// <param name="options">How to start and where failures go; null watches new events and stops at the first failure.</param>
    /// <param name="cancellationToken">Stops watching.</param>
    /// <returns>Events in the order they arrive.</returns>
    public static IAsyncEnumerable<EventObject> WatchAsync(
        EventLogBatchQuery query,
        EventWatchOptions? options = null,
        CancellationToken cancellationToken = default) =>
        WatchAsync(query, options, StartSubscription, cancellationToken);

    /// <summary>Streams new typed events.</summary>
    /// <param name="query">Event types, computers and filters. A start time or period also returns events since then.</param>
    /// <param name="options">How to start and where failures go; null watches new events and stops at the first failure.</param>
    /// <param name="cancellationToken">Stops watching.</param>
    /// <returns>Typed events in the order they arrive.</returns>
    public static IAsyncEnumerable<EventTypeRecord> WatchAsync(
        EventTypeQuery query,
        EventWatchOptions? options = null,
        CancellationToken cancellationToken = default) =>
        EventTypeEngine.WatchAsync(query, options ?? new EventWatchOptions(), cancellationToken);

    /// <summary>Streams new events of a custom definition.</summary>
    /// <param name="query">Definition, computers and filters. A start time or period also returns events since then.</param>
    /// <param name="options">How to start and where failures go; null watches new events and stops at the first failure.</param>
    /// <param name="cancellationToken">Stops watching.</param>
    /// <returns>Records in the order they arrive.</returns>
    public static IAsyncEnumerable<CustomEventRecord> WatchAsync(
        EventDefinitionQuery query,
        EventWatchOptions? options = null,
        CancellationToken cancellationToken = default) =>
        EventDefinitionEngine.WatchAsync(query, options ?? new EventWatchOptions(), cancellationToken);

    internal delegate IDisposable Subscribe(
        EventLogSubscriptionQuery query,
        Action<EventObject> received,
        Action<EventLogSubscriptionFailure> failed,
        CancellationToken cancellationToken);

    internal static IAsyncEnumerable<EventObject> WatchAsync(
        EventLogBatchQuery query,
        EventWatchOptions? options,
        Subscribe subscribe,
        CancellationToken cancellationToken) {
        if (query == null) { throw new ArgumentNullException(nameof(query)); }
        options ??= new EventWatchOptions();
        return ReadAsync(
            CreateSources(query, options.IncludeExisting),
            query.MaxEvents,
            query.MaxConcurrency,
            options.FailureHandler,
            subscribe,
            cancellationToken);
    }

    /// <summary>A period says when to start here. It can't also say when to stop, because that moment is now.</summary>
    internal static DateTime? ResolveStart(DateTime? startTime, DateTime? endTime, TimePeriod? period) {
        if (endTime.HasValue) { throw new ArgumentException("A watch has no end time. Cancel it or set a maximum number of events."); }
        return EventTimeRange.Resolve(startTime, null, period).StartTime;
    }

    private static IDisposable StartSubscription(
        EventLogSubscriptionQuery query,
        Action<EventObject> received,
        Action<EventLogSubscriptionFailure> failed,
        CancellationToken cancellationToken) =>
        new EventLogSubscription(query, received, failed, cancellationToken);

    private static async IAsyncEnumerable<EventObject> ReadAsync(
        IReadOnlyList<Source> sources,
        long maxEvents,
        int maxConcurrency,
        Action<EventLogSubscriptionFailure>? failureHandler,
        Subscribe subscribe,
        [EnumeratorCancellation] CancellationToken cancellationToken) {
        using var watch = new Watch(sources, failureHandler, subscribe, cancellationToken);
        // Computers that answer deliver events while others are still connecting.
        Task starting = watch.StartAsync(maxConcurrency);
        try {
            long returned = 0;
            while (await watch.Events.WaitToReadAsync(cancellationToken).ConfigureAwait(false)) {
                while (watch.Events.TryRead(out EventObject? item)) {
                    cancellationToken.ThrowIfCancellationRequested();
                    yield return item;
                    if (++returned == maxEvents) { yield break; }
                }
            }
        } finally {
            watch.Stop();
            await starting.ConfigureAwait(false);
        }
    }

    private static List<Source> CreateSources(EventLogBatchQuery batch, bool includeExisting) {
        if (batch.FileQueries.Count > 0) { throw new ArgumentException("Saved event files can't be watched, because nothing is added to them.", nameof(batch)); }
        var sources = new List<Source>();
        foreach (EventLogChannelQuery channel in batch.ChannelQueries) {
            RejectBookmark(channel.BookmarkXml);
            sources.Add(new Source(
                new EventLogSubscriptionQuery(channel.LogName) {
                    MachineName = channel.MachineName,
                    Credential = EventLogCredentialIdentity.Copy(channel.Credential),
                    Authentication = channel.Authentication,
                    XPath = channel.XPath,
                    Start = Start(includeExisting),
                    ReadMode = channel.ReadMode,
                    MessageCulture = channel.MessageCulture,
                    FallbackMessageCulture = channel.FallbackMessageCulture,
                    BufferCapacity = channel.BufferCapacity,
                    RemoteConnectionTimeoutMilliseconds = channel.RemoteConnectionTimeoutMilliseconds
                },
                channel.ManagedStartTimeUtc,
                channel.ManagedPredicate));
        }
        foreach (EventLogStructuredQuery structured in batch.StructuredQueries) {
            RejectBookmark(structured.BookmarkXml);
            if (structured.ResolveSourceKinds().Contains(EventLogQuerySourceKind.File)) {
                throw new ArgumentException("Saved event files can't be watched, because nothing is added to them.", nameof(batch));
            }
            foreach ((string logName, string queryXml) in SplitByLog(structured)) {
                sources.Add(new Source(
                    new EventLogSubscriptionQuery(logName) {
                        MachineName = structured.MachineName,
                        Credential = EventLogCredentialIdentity.Copy(structured.Credential),
                        Authentication = structured.Authentication,
                        XPath = queryXml,
                        Start = Start(includeExisting),
                        TolerateQueryErrors = structured.TolerateQueryErrors,
                        ReadMode = structured.ReadMode,
                        MessageCulture = structured.MessageCulture,
                        FallbackMessageCulture = structured.FallbackMessageCulture,
                        BufferCapacity = structured.BufferCapacity,
                        RemoteConnectionTimeoutMilliseconds = structured.RemoteConnectionTimeoutMilliseconds
                    },
                    structured.ManagedStartTimeUtc,
                    predicate: null));
            }
        }
        if (sources.Count == 0) { throw new ArgumentException("The query has no event log to watch.", nameof(batch)); }
        return sources;
    }

    private static EventLogSubscriptionStart Start(bool includeExisting) =>
        includeExisting ? EventLogSubscriptionStart.Oldest : EventLogSubscriptionStart.Future;

    private static void RejectBookmark(string? bookmarkXml) {
        if (!string.IsNullOrWhiteSpace(bookmarkXml)) { throw new ArgumentException("A watch can't start at a bookmark."); }
    }

    /// <summary>
    /// Windows refuses a whole query list when it can't open one of its logs. Queries for the same log stay together, so
    /// Windows still returns an event that matches several of them once.
    /// </summary>
    private static IEnumerable<(string LogName, string QueryXml)> SplitByLog(EventLogStructuredQuery structured) {
        (string[] Logs, XElement Query)[] queries = EventLogStructuredQueryParser.ParseQueries(structured.QueryXml)
            .Select(static query => (Logs(query), query))
            .ToArray();
        if (queries.Any(static item => item.Logs.Length != 1)) {
            string all = string.Join(", ", queries.SelectMany(static item => item.Logs).Distinct(StringComparer.OrdinalIgnoreCase));
            yield return (all.Length == 0 ? "query list" : all, structured.QueryXml);
            yield break;
        }
        foreach (IGrouping<string, (string[] Logs, XElement Query)> group in queries.GroupBy(static item => item.Logs[0], StringComparer.OrdinalIgnoreCase)) {
            yield return (group.Key, new XElement("QueryList", group.Select(static item => item.Query)).ToString(SaveOptions.DisableFormatting));
        }
    }

    private static string[] Logs(XElement query) => query
        .DescendantsAndSelf()
        .Select(static element => element.Attribute("Path")?.Value.Trim())
        .OfType<string>()
        .Where(static path => path.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();

    private sealed class Source {
        private readonly DateTime? _startUtc;
        private readonly Func<EventObject, bool>? _predicate;
        private int _lost;

        internal Source(EventLogSubscriptionQuery query, DateTime? startUtc, Func<EventObject, bool>? predicate) {
            Query = query;
            _startUtc = startUtc;
            _predicate = predicate;
        }

        internal EventLogSubscriptionQuery Query { get; }

        internal bool Matches(EventObject item) =>
            (_startUtc == null || item.TimeCreated.ToUniversalTime() >= _startUtc) &&
            (_predicate == null || _predicate(item));

        /// <summary>A subscription can fail while it starts and report the same failure from its worker.</summary>
        internal bool Lose() => Interlocked.Exchange(ref _lost, 1) == 0;
    }

    private sealed class Watch : IDisposable {
        private readonly object _gate = new();
        private readonly IReadOnlyList<Source> _sources;
        private readonly Action<EventLogSubscriptionFailure>? _failureHandler;
        private readonly Subscribe _subscribe;
        private readonly CancellationTokenSource _stop;
        private readonly CancellationToken _stopToken;
        private readonly List<IDisposable> _subscriptions = new();
        private readonly Channel<EventObject> _events = Channel.CreateBounded<EventObject>(
            new BoundedChannelOptions(Buffered) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        private int _left;

        internal Watch(IReadOnlyList<Source> sources, Action<EventLogSubscriptionFailure>? failureHandler, Subscribe subscribe, CancellationToken cancellationToken) {
            _sources = sources;
            _failureHandler = failureHandler;
            _subscribe = subscribe;
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _stopToken = _stop.Token;
            _left = sources.Count;
        }

        internal ChannelReader<EventObject> Events => _events.Reader;

        internal void Stop() => _stop.Cancel();

        /// <summary>Opening a remote session blocks for up to its timeout, so each source gets its own worker.</summary>
        internal Task StartAsync(int maxConcurrency) {
            int next = -1;
            void Work() {
                int index;
                while (!_stopToken.IsCancellationRequested && (index = Interlocked.Increment(ref next)) < _sources.Count) { Start(_sources[index]); }
            }
            return Task.WhenAll(Enumerable.Range(0, Math.Min(Math.Max(1, maxConcurrency), _sources.Count))
                .Select(_ => Task.Factory.StartNew(Work, CancellationToken.None, TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach, TaskScheduler.Default)));
        }

        private void Start(Source source) {
            try {
                IDisposable subscription = _subscribe(source.Query, item => Receive(source, item), failure => Fail(source, failure), _stopToken);
                lock (_subscriptions) { _subscriptions.Add(subscription); }
            } catch (Exception exception) {
                Fail(source, new EventLogSubscriptionFailure(source.Query.LogName, source.Query.MachineName, exception, terminal: true));
            }
        }

        // A full buffer makes the subscription wait. Windows keeps the events in the log until it continues.
        private void Receive(Source source, EventObject item) {
            if (!source.Matches(item) || _events.Writer.TryWrite(item)) { return; }
            _events.Writer.WriteAsync(item, _stopToken).AsTask().GetAwaiter().GetResult();
        }

        private void Fail(Source source, EventLogSubscriptionFailure failure) {
            if (_stopToken.IsCancellationRequested || failure.Terminal && !source.Lose()) { return; }
            lock (_gate) {
                if (_failureHandler == null) {
                    _events.Writer.TryComplete(failure.Exception);
                    return;
                }
                try {
                    _failureHandler(failure);
                } catch (Exception exception) {
                    _events.Writer.TryComplete(exception);
                    return;
                }
                if (failure.Terminal && --_left == 0) { _events.Writer.TryComplete(); }
            }
        }

        public void Dispose() {
            _stop.Cancel();
            lock (_subscriptions) {
                foreach (IDisposable subscription in _subscriptions) { subscription.Dispose(); }
                _subscriptions.Clear();
            }
            _stop.Dispose();
        }
    }
}

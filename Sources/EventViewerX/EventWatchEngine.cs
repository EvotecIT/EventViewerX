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

    /// <summary>Finds the logs of one computer. Reports what it can't find, and returns null when nothing is left.</summary>
    internal delegate EventLogBatchQuery? Plan(Action<EventLogSubscriptionFailure> failed, CancellationToken cancellationToken);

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
        IReadOnlyList<Source> sources = CreateSources(query, options.IncludeExisting);
        return ReadAsync(
            // Sources count what they deliver, so every enumeration starts with its own.
            new Func<Action<EventLogSubscriptionFailure>, CancellationToken, IReadOnlyList<Source>>[] { (_, _) => sources.Select(static source => source.Restart()).ToArray() },
            query.MaxEvents,
            query.MaxConcurrency,
            options.FailureHandler,
            subscribe,
            cancellationToken);
    }

    /// <summary>Plans every computer on its own, so that the others are already watched while a slow one is asked for its logs.</summary>
    internal static IAsyncEnumerable<EventObject> WatchAsync(
        IEnumerable<Plan> plans,
        EventWatchOptions options,
        int maxConcurrency,
        CancellationToken cancellationToken,
        Subscribe? subscribe = null) =>
        WatchAsync(plans.Select(plan => (plan, options.IncludeExisting)), options, maxConcurrency, cancellationToken, subscribe);

    /// <summary>Every plan says whether it also returns what is already in its logs. <paramref name="options"/> does not decide that.</summary>
    internal static IAsyncEnumerable<EventObject> WatchAsync(
        IEnumerable<(Plan Plan, bool IncludeExisting)> plans,
        EventWatchOptions options,
        int maxConcurrency,
        CancellationToken cancellationToken,
        Subscribe? subscribe = null) {
        (Plan Plan, bool IncludeExisting)[] items = plans.ToArray();
        IAsyncEnumerable<EventObject> events = ReadAsync(
            items.Select(item => new Func<Action<EventLogSubscriptionFailure>, CancellationToken, IReadOnlyList<Source>>((failed, token) =>
                item.Plan(failed, token) is { } batch ? CreateSources(batch, item.IncludeExisting) : Array.Empty<Source>())).ToArray(),
            maxEvents: 0,
            maxConcurrency,
            options.FailureHandler,
            subscribe ?? StartSubscription,
            cancellationToken);
        // The same log can then have two subscriptions, and both return a new event that matches their filters.
        return items.Select(static item => item.IncludeExisting).Distinct().Count() > 1 ? DistinctAsync(events, cancellationToken) : events;
    }

    private static async IAsyncEnumerable<EventObject> DistinctAsync(
        IAsyncEnumerable<EventObject> events, [EnumeratorCancellation] CancellationToken cancellationToken) {
        const int Remembered = 100_000;
        // A forwarded event keeps the record ID of its own computer and log, so the collector's log can hold the same ID many times.
        var seen = new HashSet<(string, string, string, string, long, DateTime)>();
        // Old events are counted on their own. Replaying many of them must not push out a new event that the other subscription already returned.
        var old = new Queue<(string, string, string, string, long, DateTime)>();
        var recent = new Queue<(string, string, string, string, long, DateTime)>();
        // The clock of the other computer can be behind.
        DateTime started = DateTime.UtcNow.AddHours(-1);
        await foreach (EventObject item in events.WithCancellation(cancellationToken).ConfigureAwait(false)) {
            if (item.RecordId is long record) {
                var key = (item.QueriedMachine.ToUpperInvariant(), item.ContainerLog.ToUpperInvariant(),
                    item.ComputerName.ToUpperInvariant(), item.OriginalLogName.ToUpperInvariant(), record, item.TimeCreated);
                if (!seen.Add(key)) { continue; }
                var order = item.TimeCreated.ToUniversalTime() < started ? old : recent;
                order.Enqueue(key);
                if (order.Count > Remembered) { seen.Remove(order.Dequeue()); }
            }
            yield return item;
        }
    }

    /// <summary>A period says when to start here. It can't also say when to stop, because that moment is now.</summary>
    internal static DateTime? ResolveStart(DateTime? startTime, DateTime? endTime, TimePeriod? period) {
        RejectEnd(endTime);
        return EventTimeRange.Resolve(startTime, null, period).StartTime;
    }

    private static IDisposable StartSubscription(
        EventLogSubscriptionQuery query,
        Action<EventObject> received,
        Action<EventLogSubscriptionFailure> failed,
        CancellationToken cancellationToken) =>
        new EventLogSubscription(query, received, failed, cancellationToken);

    private static async IAsyncEnumerable<EventObject> ReadAsync(
        IReadOnlyList<Func<Action<EventLogSubscriptionFailure>, CancellationToken, IReadOnlyList<Source>>> plans,
        long maxEvents,
        int maxConcurrency,
        Action<EventLogSubscriptionFailure>? failureHandler,
        Subscribe subscribe,
        [EnumeratorCancellation] CancellationToken cancellationToken) {
        using var watch = new Watch(maxConcurrency, failureHandler, subscribe, cancellationToken);
        // Computers that answer deliver events while others are still connecting.
        Task starting = watch.StartAsync(plans);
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
        if (batch.MaxEvents < 0) { throw new ArgumentOutOfRangeException(nameof(batch), "Maximum events must be greater than or equal to zero."); }
        var sources = new List<Source>();
        foreach (EventLogChannelQuery channel in batch.ChannelQueries) {
            RejectBookmark(channel.BookmarkXml);
            RejectEnd(channel.ManagedEndTimeUtc);
            RejectOwnLimit(channel.MaxEvents, batch.MaxEvents);
            ForwardedEventsQuerySafety.EnsureNativeChannelQueryIsSafe(channel.LogName, channel.XPath);
            sources.Add(new Source(
                new EventLogSubscriptionQuery(channel.LogName) {
                    MachineName = channel.MachineName,
                    Credential = EventLogCredentialIdentity.Copy(channel.Credential),
                    Authentication = channel.Authentication,
                    XPath = channel.XPath,
                    Start = Start(includeExisting),
                    ReadMode = channel.ReadMode,
                    MessageCulture = channel.MessageCulture,
                    MessageFile = channel.MessageFile,
                    FallbackMessageCulture = channel.FallbackMessageCulture,
                    RemoteMessageText = channel.RemoteMessageText,
                    MaxConcurrency = Math.Min(channel.MaxConcurrency, batch.MaxConcurrency),
                    BufferCapacity = channel.BufferCapacity,
                    RemoteConnectionTimeoutMilliseconds = channel.RemoteConnectionTimeoutMilliseconds
                },
                channel.ManagedStartTimeUtc,
                channel.ManagedPredicate,
                channel.ManagedMaxEventsScanned,
                channel.ManagedScanLimitReached));
        }
        foreach (EventLogStructuredQuery structured in batch.StructuredQueries) {
            RejectBookmark(structured.BookmarkXml);
            RejectEnd(structured.ManagedEndTimeUtc);
            RejectOwnLimit(structured.MaxEvents, batch.MaxEvents);
            ForwardedEventsQuerySafety.EnsureNativeStructuredQueryIsSafe(EventLogStructuredQueryParser.ParseQueries(structured.QueryXml));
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
                        MessageFile = structured.MessageFile,
                        FallbackMessageCulture = structured.FallbackMessageCulture,
                        RemoteMessageText = structured.RemoteMessageText,
                        MaxConcurrency = Math.Min(structured.MaxConcurrency, batch.MaxConcurrency),
                        BufferCapacity = structured.BufferCapacity,
                        RemoteConnectionTimeoutMilliseconds = structured.RemoteConnectionTimeoutMilliseconds
                    },
                    structured.ManagedStartTimeUtc));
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

    private static void RejectEnd(DateTime? endTime) {
        if (endTime.HasValue) { throw new ArgumentException("A watch has no end time. Cancel it or set a maximum number of events."); }
    }

    /// <summary>A watch counts the events of all logs together. The planner repeats that limit in every query.</summary>
    private static void RejectOwnLimit(long maxEvents, long batchMaxEvents) {
        if (maxEvents != 0 && (maxEvents < 0 || batchMaxEvents == 0 || maxEvents < batchMaxEvents)) {
            throw new ArgumentException("A watch can't limit the events of one query. Set MaxEvents of the batch.");
        }
    }

    /// <summary>
    /// Windows refuses a whole query list when it can't open one of its logs. Queries for the same log stay together, so
    /// Windows still returns an event that matches several of them once.
    /// </summary>
    private static IEnumerable<(string LogName, string QueryXml)> SplitByLog(EventLogStructuredQuery structured) {
        var queries = new List<(string Log, XElement Query)>();
        foreach (XElement query in EventLogStructuredQueryParser.ParseQueries(structured.QueryXml)) {
            string[] logs = query.Elements().Where(static element => element.Name.LocalName == "Select").Select(Log)
                .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            if (logs.Length == 0 || logs.Contains(string.Empty)) {
                // Windows explains what is wrong with a query that doesn't name its log.
                yield return ("query list", structured.QueryXml);
                yield break;
            }
            foreach (string log in logs) {
                // Suppress only affects events of its own log.
                queries.Add((log, new XElement(query.Name,
                    query.Attributes().Where(static attribute => attribute.Name.LocalName != "Path"),
                    new XAttribute("Path", log),
                    query.Elements().Where(clause => string.Equals(Log(clause), log, StringComparison.OrdinalIgnoreCase)).Select(clause => {
                        var copy = new XElement(clause);
                        copy.SetAttributeValue("Path", log);
                        return copy;
                    }))));
            }
        }
        foreach (IGrouping<string, (string Log, XElement Query)> group in queries.GroupBy(static item => item.Log, StringComparer.OrdinalIgnoreCase)) {
            yield return (group.Key, new XElement("QueryList", group.Select(static item => item.Query)).ToString(SaveOptions.DisableFormatting));
        }
    }

    /// <summary>A clause without its own path uses the path of its query.</summary>
    private static string Log(XElement clause) =>
        clause.Attribute("Path")?.Value.Trim() is { Length: > 0 } own ? own : clause.Parent?.Attribute("Path")?.Value.Trim() ?? string.Empty;

    private sealed class Source {
        private readonly DateTime? _startUtc;
        private readonly Func<EventObject, bool>? _predicate;
        private readonly long _maxScanned;
        private readonly Action? _scanLimitReached;
        private long _scanned;
        private int _ended;

        internal Source(EventLogSubscriptionQuery query, DateTime? startUtc, Func<EventObject, bool>? predicate = null, long maxScanned = 0, Action? scanLimitReached = null) {
            Query = query;
            _startUtc = startUtc;
            _predicate = predicate;
            _maxScanned = maxScanned;
            _scanLimitReached = scanLimitReached;
        }

        internal EventLogSubscriptionQuery Query { get; }

        /// <summary>The same source before its first event.</summary>
        internal Source Restart() => new(Query, _startUtc, _predicate, _maxScanned, _scanLimitReached);

        internal bool Ended => Volatile.Read(ref _ended) != 0;

        internal bool Matches(EventObject item) =>
            (_startUtc == null || item.TimeCreated.ToUniversalTime() >= _startUtc) &&
            (_predicate == null || _predicate(item));

        /// <summary>Counts what Windows delivers, also when a filter that runs here drops it. True for the last event of the limit.</summary>
        internal bool ReachesLimit() {
            if (_maxScanned <= 0 || Interlocked.Increment(ref _scanned) != _maxScanned) { return false; }
            _scanLimitReached?.Invoke();
            return true;
        }

        /// <summary>True for the first caller. A subscription can fail while it starts and report the same failure from its worker.</summary>
        internal bool End() => Interlocked.Exchange(ref _ended, 1) == 0;
    }

    private sealed class Watch : IDisposable {
        private readonly object _gate = new();
        private readonly SemaphoreSlim _slots;
        private readonly Action<EventLogSubscriptionFailure>? _failureHandler;
        private readonly Subscribe _subscribe;
        private readonly CancellationTokenSource _stop;
        private readonly CancellationToken _stopToken;
        private readonly Dictionary<Source, IDisposable> _subscriptions = new();
        private readonly Channel<EventObject> _events = Channel.CreateBounded<EventObject>(
            new BoundedChannelOptions(Buffered) { SingleReader = true, FullMode = BoundedChannelFullMode.Wait });
        // Plans and sources that can still deliver events.
        private int _left;

        internal Watch(int maxConcurrency, Action<EventLogSubscriptionFailure>? failureHandler, Subscribe subscribe, CancellationToken cancellationToken) {
            _slots = new SemaphoreSlim(Math.Max(1, maxConcurrency));
            _failureHandler = failureHandler;
            _subscribe = subscribe;
            _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            _stopToken = _stop.Token;
        }

        internal ChannelReader<EventObject> Events => _events.Reader;

        internal void Stop() => _stop.Cancel();

        internal Task StartAsync(IReadOnlyList<Func<Action<EventLogSubscriptionFailure>, CancellationToken, IReadOnlyList<Source>>> plans) {
            _left = plans.Count;
            return Task.WhenAll(plans.Select(async plan => {
                IReadOnlyList<Source> sources = Array.Empty<Source>();
                await RunAsync(() => sources = Find(plan)).ConfigureAwait(false);
                await Task.WhenAll(sources.Select(source => RunAsync(() => Start(source)))).ConfigureAwait(false);
            }));
        }

        /// <summary>Asking a computer for its logs and opening one blocks for up to the timeout, so each gets its own thread.</summary>
        private async Task RunAsync(Action action) {
            try {
                await _slots.WaitAsync(_stopToken).ConfigureAwait(false);
            } catch (OperationCanceledException) {
                return;
            }
            try {
                await Task.Factory.StartNew(action, CancellationToken.None, TaskCreationOptions.LongRunning | TaskCreationOptions.DenyChildAttach, TaskScheduler.Default).ConfigureAwait(false);
            } finally {
                _slots.Release();
            }
        }

        private IReadOnlyList<Source> Find(Func<Action<EventLogSubscriptionFailure>, CancellationToken, IReadOnlyList<Source>> plan) {
            try {
                IReadOnlyList<Source> sources = plan(failure => Report(failure), _stopToken);
                lock (_gate) { _left += sources.Count; }
                Leave();
                return sources;
            } catch (OperationCanceledException) when (_stopToken.IsCancellationRequested) {
                // The reader has stopped.
            } catch (Exception exception) {
                _events.Writer.TryComplete(exception);
            }
            return Array.Empty<Source>();
        }

        private void Start(Source source) {
            try {
                IDisposable subscription = _subscribe(source.Query, item => Receive(source, item), failure => Fail(source, failure), _stopToken);
                lock (_subscriptions) { _subscriptions.Add(source, subscription); }
                // It can reach its limit before it is known here.
                if (source.Ended) { Release(source); }
            } catch (Exception exception) {
                Fail(source, new EventLogSubscriptionFailure(source.Query.LogName, source.Query.MachineName, exception, terminal: true));
            }
        }

        // A full buffer makes the subscription wait. Windows keeps the events in the log until it continues.
        private void Receive(Source source, EventObject item) {
            if (source.Ended) { return; }
            if (source.Matches(item) && !_events.Writer.TryWrite(item)) {
                _events.Writer.WriteAsync(item, _stopToken).AsTask().GetAwaiter().GetResult();
            }
            if (source.ReachesLimit() && source.End()) {
                Release(source);
                Leave();
            }
        }

        /// <summary>Stops reading a log that has nothing more to say while others are still watched.</summary>
        private void Release(Source source) {
            IDisposable? subscription;
            lock (_subscriptions) {
                if (!_subscriptions.TryGetValue(source, out subscription)) { return; }
                _subscriptions.Remove(source);
            }
            // A subscription waits for its own handler when it is disposed, and this can run inside that handler.
            _ = Task.Run(subscription.Dispose);
        }

        private void Fail(Source source, EventLogSubscriptionFailure failure) {
            if (_stopToken.IsCancellationRequested || failure.Terminal && !source.End()) { return; }
            if (Report(failure) && failure.Terminal) { Leave(); }
        }

        /// <summary>False when the failure ended the stream.</summary>
        private bool Report(EventLogSubscriptionFailure failure) {
            lock (_gate) {
                if (_failureHandler == null) {
                    _events.Writer.TryComplete(failure.Exception);
                    return false;
                }
                try {
                    _failureHandler(failure);
                    return true;
                } catch (Exception exception) {
                    _events.Writer.TryComplete(exception);
                    return false;
                }
            }
        }

        private void Leave() {
            lock (_gate) {
                if (--_left == 0) { _events.Writer.TryComplete(); }
            }
        }

        public void Dispose() {
            _stop.Cancel();
            IDisposable[] subscriptions;
            lock (_subscriptions) {
                subscriptions = _subscriptions.Values.ToArray();
                _subscriptions.Clear();
            }
            // A subscription waits for its handler, which can be waiting for the lock to release a log.
            foreach (IDisposable subscription in subscriptions) { subscription.Dispose(); }
            _stop.Dispose();
        }
    }
}

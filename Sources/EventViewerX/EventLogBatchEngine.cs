using System.Runtime.ExceptionServices;

namespace EventViewerX;

/// <summary>
/// Streams a deterministic bounded merge of several native Windows Event Log queries.
/// Each source retains native record order; the next available source head is chosen by timestamp.
/// Windows records can contain non-monotonic timestamps, so this intentionally does not claim a full chronological sort.
/// </summary>
public static partial class EventLogBatchEngine {
    /// <summary>
    /// Reads a channel or file batch while keeping only one detached event per source in merge memory.
    /// </summary>
    public static IEnumerable<EventObject> Read(
        EventLogBatchQuery query,
        CancellationToken cancellationToken = default) {

        EventLogBatchExecutionPlan plan =
            CreateExecutionPlan(query);
        return ReadSynchronously(
            plan,
            cancellationToken);
    }

    private static EventLogBatchExecutionPlan CreateExecutionPlan(
        EventLogBatchQuery query,
        EventQueryExecutionInfo? executionInfo = null) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        if (query.MaxEvents < 0) {
            throw new ArgumentOutOfRangeException(
                nameof(query),
                "Maximum events must be greater than or equal to zero.");
        }
        ValidateReadModes(query);
        ValidateConcurrency(query.MaxConcurrency);
        // The limits of the batch would hide wrong ones of a source.
        foreach ((long maxEvents, int maxConcurrency) in query.ChannelQueries.Select(static source => (source.MaxEvents, source.MaxConcurrency))
                     .Concat(query.FileQueries.Select(static source => (source.MaxEvents, source.MaxConcurrency)))
                     .Concat(query.StructuredQueries.Select(static source => (source.MaxEvents, source.MaxConcurrency)))) {
            if (maxEvents < 0) {
                throw new ArgumentOutOfRangeException(
                    nameof(query),
                    "Maximum events must be greater than or equal to zero.");
            }
            ValidateConcurrency(maxConcurrency);
        }

        Action<EventLogQueryFailure>? failureHandler =
            CreateSerializedFailureHandler(
                query.FailureHandler);
        EventSourceSnapshot[] sources = SnapshotSources(query, failureHandler, executionInfo);
        bool oldest = sources.Length > 0 && sources[0].Oldest;
        if (sources.Any(source => source.Oldest != oldest)) {
            throw new ArgumentException(
                "Every source in a batch must use the same ordering direction.",
                nameof(query));
        }
        return new EventLogBatchExecutionPlan(
            sources,
            oldest,
            query.MaxEvents,
            query.MaxConcurrency,
            query.ContinueOnError,
            failureHandler,
            executionInfo);
    }

    private static void ValidateConcurrency(int maxConcurrency) {
        if (maxConcurrency <= 0 ||
            maxConcurrency > EventLogLimits.MaximumConcurrency) {
            throw new ArgumentOutOfRangeException(
                nameof(maxConcurrency),
                $"Maximum concurrency must be between 1 and {EventLogLimits.MaximumConcurrency}.");
        }
    }

    private static void ValidateReadModes(
        EventLogBatchQuery query) {

        foreach (EventReadMode readMode in query.ChannelQueries
                     .Select(static source => source.ReadMode)
                     .Concat(query.FileQueries.Select(
                         static source => source.ReadMode))
                     .Concat(query.StructuredQueries.Select(
                         static source => source.ReadMode))) {
            EventReadModeValidation.EnsureDefined(
                readMode,
                nameof(query));
        }
    }

    private static EventSourceSnapshot[] SnapshotSources(
        EventLogBatchQuery query,
        Action<EventLogQueryFailure>? failureHandler,
        EventQueryExecutionInfo? executionInfo) {
        long sourceLimit = query.MaxEvents;
        EventSourceSnapshot[] channels =
            query.ChannelQueries
                .Select(channel => {
                    EventLogChannelQuery snapshot =
                        EventLogQuerySnapshot.Copy(
                            channel,
                            sourceLimit);
                    snapshot.MaxConcurrency = Math.Min(snapshot.MaxConcurrency, query.MaxConcurrency);
                    return new EventSourceSnapshot(
                        snapshot.LogName,
                        snapshot.MachineName,
                        snapshot.Oldest,
                        cancellationToken =>
                            EventLogEngine.ReadChannel(
                                snapshot,
                                cancellationToken),
                        () => new[] { new EventQuerySourceExplanation(EventLogQuerySourceKind.Channel,
                            snapshot.LogName, snapshot.MachineName, snapshot.XPath, snapshot.ReadMode, snapshot.MaxEvents) });
                })
                .ToArray();
        EventSourceSnapshot[] files =
            query.FileQueries
                .Select(file => {
                    EventLogFileQuery snapshot =
                        EventLogQuerySnapshot.Copy(
                            file,
                            sourceLimit);
                    snapshot.MaxConcurrency = Math.Min(snapshot.MaxConcurrency, query.MaxConcurrency);
                    return new EventSourceSnapshot(
                        snapshot.Path,
                        null,
                        snapshot.Oldest,
                        cancellationToken =>
                            EventLogEngine.ReadFile(
                                snapshot,
                                cancellationToken),
                        () => new[] { new EventQuerySourceExplanation(EventLogQuerySourceKind.File,
                            snapshot.Path, null, snapshot.XPath, snapshot.ReadMode, snapshot.MaxEvents) });
                })
                .ToArray();
        EventLogStructuredQuery[] structuredSources =
            query.StructuredQueries
                .SelectMany(static structured =>
                    ExpandStructuredSources(
                        structured))
                .ToArray();
        EventSourceSnapshot[] structured =
            structuredSources
                .Select(structured => {
                    EventLogStructuredQuery snapshot =
                        EventLogQuerySnapshot.Copy(
                            structured,
                            sourceLimit);
                    snapshot.MaxConcurrency = Math.Min(snapshot.MaxConcurrency, query.MaxConcurrency);
                    IReadOnlyList<EventLogStructuredQuerySource> logs = snapshot.ResolveSources();
                    if (query.ContinueOnError && !snapshot.TolerateQueryErrors && logs.Count > 1) {
                        // One native query reads all of these logs, so Windows has to skip and name the ones that fail.
                        snapshot.TolerateQueryErrors = true;
                        snapshot.FailureHandler = failure => {
                            executionInfo?.RecordFailure();
                            failureHandler?.Invoke(failure);
                        };
                    }
                    return new EventSourceSnapshot(
                        EventLogStructuredQuerySource.Describe(logs),
                        snapshot.MachineName,
                        snapshot.Oldest,
                        cancellationToken =>
                            !snapshot.Oldest && snapshot.TolerateQueryErrors && snapshot.FailureHandler != null && logs.Count > 1
                                ? ReadTogether(snapshot, logs, cancellationToken)
                                : EventLogEngine.ReadStructured(
                                    snapshot,
                                    cancellationToken),
                        () => snapshot.ResolveSources().Select(source => new EventQuerySourceExplanation(
                            source.Kind, source.Source, snapshot.MachineName, snapshot.QueryXml,
                            snapshot.ReadMode, snapshot.MaxEvents)).ToArray());
                })
                .ToArray();
        // Empty only when no computer could be reached and the failures were reported.
        return channels
            .Concat(files)
            .Concat(structured)
            .ToArray();
    }

    internal static IReadOnlyList<EventLogStructuredQuery>
        ExpandStructuredSources(
            EventLogStructuredQuery source) {

        if (source == null) {
            throw new ArgumentNullException(nameof(source));
        }
        if (source.GetIndependentSourceCount() <= 1) {
            return new[] { source };
        }

        EventLogBatchQuery split =
            EventLogBatchQuery.ForStructured(
                new[] { source });
        return EventLogBatchConsolidator
            .Consolidate(split)
            .StructuredQueries
            .ToArray();
    }

    private static IEnumerable<EventObject> ReadSynchronously(
        EventLogBatchExecutionPlan plan,
        CancellationToken cancellationToken) {

        var primingTimer = System.Diagnostics.Stopwatch.StartNew();
        EventSourceCursor?[] primed =
            PrimeSourcesSynchronously(
                plan.Sources,
                plan.MaxConcurrency,
                plan.ContinueOnError,
                plan.FailureHandler,
                cancellationToken,
                plan.ExecutionInfo);
        if (plan.ExecutionInfo != null) {
            plan.ExecutionInfo.PrimingDuration = primingTimer.Elapsed;
        }
        foreach (EventObject item in ReadPrimed(plan, primed, cancellationToken)) {
            yield return item;
        }
    }

    private static IEnumerable<EventObject> ReadPrimed(
        EventLogBatchExecutionPlan plan,
        EventSourceCursor?[] primed,
        CancellationToken cancellationToken) {
        var cursors = primed
            .Where(static cursor => cursor != null)
            .Cast<EventSourceCursor>()
            .ToList();
        var queue = new SortedSet<EventSourceCursor>(
            new EventSourceCursorComparer(plan.Oldest));
        foreach (EventSourceCursor cursor in cursors) {
            queue.Add(cursor);
        }

        long returned = 0;
        try {
            while (queue.Count > 0) {
                cancellationToken.ThrowIfCancellationRequested();
                EventSourceCursor cursor = queue.Min!;
                queue.Remove(cursor);
                yield return cursor.Current;
                returned++;
                if (plan.MaxEvents > 0 &&
                    returned >= plan.MaxEvents) {
                    yield break;
                }

                if (TryMoveNext(
                        cursor,
                        plan.ContinueOnError,
                        plan.FailureHandler,
                        cancellationToken)) {
                    queue.Add(cursor);
                }
            }
        } finally {
            DisposeAll(cursors);
        }
    }

    /// <summary>Closes every source, also when one of them fails, and then reports the first failure.</summary>
    private static void DisposeAll(IEnumerable<EventSourceCursor> cursors) {
        ExceptionDispatchInfo? failure = null;
        foreach (EventSourceCursor cursor in cursors) {
            try {
                cursor.Dispose();
            } catch (Exception exception) {
                failure ??= ExceptionDispatchInfo.Capture(exception);
            }
        }
        failure?.Throw();
    }

    private static EventSourceCursor?[] PrimeSourcesSynchronously(
        EventSourceSnapshot[] sources,
        int maxConcurrency,
        bool continueOnError,
        Action<EventLogQueryFailure>? failureHandler,
        CancellationToken cancellationToken,
        EventQueryExecutionInfo? executionInfo) {

        return PrimeConcurrently<EventSourceCursor>(
            sources.Length,
            maxConcurrency,
            cancellationToken,
            (index, primingToken) => {
                CancellationTokenSource sourceLifetime =
                    CreatePrimedSourceLifetime(
                        cancellationToken,
                        primingToken);
                EventSourceCursor? cursor;
                try {
                    cursor = TryOpenCursor(
                        index,
                        sources[index],
                        continueOnError,
                        failureHandler,
                        sourceLifetime.Token,
                        sourceLifetime,
                        executionInfo);
                } catch {
                    sourceLifetime.Dispose();
                    throw;
                }
                if (cursor == null) {
                    sourceLifetime.Dispose();
                    return null;
                }
                try {
                    if (TryMoveNext(
                            cursor,
                            continueOnError,
                            failureHandler,
                            primingToken)) {
                        EventSourceCursor result =
                            cursor;
                        cursor = null;
                        return result;
                    }
                    return null;
                } finally {
                    cursor?.Dispose();
                }
            });
    }

    internal static CancellationTokenSource CreatePrimedSourceLifetime(
        CancellationToken requestToken,
        CancellationToken primingToken) {

        // The priming token belongs to the bounded startup phase and is
        // disposed as soon as all source heads are available. A source may
        // continue enumerating long after that point, so retain an owned
        // linked source whose token remains registrable for the cursor's
        // complete lifetime. Fatal priming cancellation still reaches every
        // active source, while request cancellation remains effective after
        // priming has completed.
        return CancellationTokenSource.CreateLinkedTokenSource(
            requestToken,
            primingToken);
    }

    private static EventSourceCursor? TryOpenCursor(
        int index,
        EventSourceSnapshot source,
        bool continueOnError,
        Action<EventLogQueryFailure>? failureHandler,
        CancellationToken cancellationToken,
        CancellationTokenSource? sourceLifetime = null,
        EventQueryExecutionInfo? executionInfo = null) {

        try {
            return new EventSourceCursor(
                index,
                source,
                source.Open(cancellationToken)
                    .GetEnumerator(),
                sourceLifetime,
                executionInfo);
        } catch (Exception exception) when (exception is OperationCanceledException or ArgumentOutOfRangeException) {
            // Opening checks the options first. A wrong one is a mistake of the caller, not a failure of the source.
            throw;
        } catch (Exception exception) {
            executionInfo?.RecordFailure();
            if (!continueOnError) {
                throw;
            }
            failureHandler?.Invoke(new EventLogQueryFailure(
                source.Source,
                source.MachineName,
                exception,
                source.GetLogs()));
            return null;
        }
    }

    private static bool TryMoveNext(
        EventSourceCursor cursor,
        bool continueOnError,
        Action<EventLogQueryFailure>? failureHandler,
        CancellationToken cancellationToken) {

        try {
            cancellationToken.ThrowIfCancellationRequested();
            return cursor.MoveNext();
        } catch (OperationCanceledException) {
            throw;
        } catch (Exception exception) {
            cursor.ExecutionInfo?.RecordFailure();
            if (!continueOnError) {
                throw;
            }
            failureHandler?.Invoke(new EventLogQueryFailure(
                cursor.Source.Source,
                cursor.Source.MachineName,
                exception,
                cursor.Source.GetLogs()));
            cursor.Dispose();
            return false;
        }
    }

    private static Action<EventLogQueryFailure>?
        CreateSerializedFailureHandler(
            Action<EventLogQueryFailure>? failureHandler) {

        if (failureHandler == null) {
            return null;
        }
        var synchronization = new object();
        return failure => {
            lock (synchronization) {
                failureHandler(failure);
            }
        };
    }

    /// <summary>Orders events that were created at the same moment.</summary>
    private static int CompareSimultaneousEvents(
        EventObject left,
        EventObject right,
        bool oldest) {

        int machineComparison = string.Compare(
            left.GatheredFrom,
            right.GatheredFrom,
            StringComparison.OrdinalIgnoreCase);
        if (machineComparison != 0) {
            return oldest ? machineComparison : -machineComparison;
        }

        int logComparison = string.Compare(
            left.LogName,
            right.LogName,
            StringComparison.OrdinalIgnoreCase);
        if (logComparison != 0) {
            return oldest ? logComparison : -logComparison;
        }

        int recordComparison = oldest
            ? Nullable.Compare(left.RecordId, right.RecordId)
            : Nullable.Compare(right.RecordId, left.RecordId);
        if (recordComparison != 0) {
            return recordComparison;
        }

        int idComparison = left.Id.CompareTo(right.Id);
        return oldest ? idComparison : -idComparison;
    }

    private sealed class EventSourceSnapshot {
        internal EventSourceSnapshot(
            string source,
            string? machineName,
            bool oldest,
            Func<CancellationToken, IEnumerable<EventObject>> open,
            Func<EventQuerySourceExplanation[]> explain) {

            Source = source;
            MachineName = machineName;
            Oldest = oldest;
            Open = open;
            Explain = explain;
        }

        internal string Source { get; }
        internal string? MachineName { get; }
        internal bool Oldest { get; }
        internal Func<EventQuerySourceExplanation[]> Explain { get; }
        internal string[] GetLogs() => Explain().Select(static log => log.Source).ToArray();
        internal Func<CancellationToken, IEnumerable<EventObject>> Open {
            get;
        }
    }

    private sealed class EventLogBatchExecutionPlan {
        internal EventLogBatchExecutionPlan(
            EventSourceSnapshot[] sources,
            bool oldest,
            long maxEvents,
            int maxConcurrency,
            bool continueOnError,
            Action<EventLogQueryFailure>? failureHandler,
            EventQueryExecutionInfo? executionInfo) {

            Sources = sources;
            Oldest = oldest;
            MaxEvents = maxEvents;
            MaxConcurrency = maxConcurrency;
            ContinueOnError = continueOnError;
            FailureHandler = failureHandler;
            ExecutionInfo = executionInfo;
        }

        internal EventSourceSnapshot[] Sources { get; }
        internal bool Oldest { get; }
        internal long MaxEvents { get; }
        internal int MaxConcurrency { get; }
        internal bool ContinueOnError { get; }
        internal Action<EventLogQueryFailure>? FailureHandler { get; }
        internal EventQueryExecutionInfo? ExecutionInfo { get; }
    }

    private sealed class EventSourceCursor : IDisposable {
        private readonly IEnumerator<EventObject> _enumerator;
        private readonly CancellationTokenSource? _sourceLifetime;
        private bool _disposed;
        private long? _currentUtcTicks;

        internal EventSourceCursor(
            int index,
            EventSourceSnapshot source,
            IEnumerator<EventObject> enumerator,
            CancellationTokenSource? sourceLifetime = null,
            EventQueryExecutionInfo? executionInfo = null) {

            Index = index;
            Source = source;
            _enumerator = enumerator;
            _sourceLifetime = sourceLifetime;
            ExecutionInfo = executionInfo;
        }

        internal int Index { get; }
        internal EventSourceSnapshot Source { get; }
        internal EventQueryExecutionInfo? ExecutionInfo { get; }
        internal EventObject Current => _enumerator.Current;
        /// <summary>Sources return local or UTC times, and local times repeat an hour when summer time ends.</summary>
        internal long CurrentUtcTicks => _currentUtcTicks ??= Current.TimeCreated.ToUniversalTime().Ticks;

        internal bool MoveNext() {
            long started = ExecutionInfo == null ? 0 : System.Diagnostics.Stopwatch.GetTimestamp();
            bool moved;
            _currentUtcTicks = null;
            try {
                moved = _enumerator.MoveNext();
            } finally {
                ExecutionInfo?.RecordSourceRead(started);
            }
            if (moved) {
                ExecutionInfo?.RecordNativeEvent();
                return true;
            }
            Dispose();
            return false;
        }

        public void Dispose() {
            if (_disposed) {
                return;
            }
            _disposed = true;
            try {
                _enumerator.Dispose();
            } finally {
                _sourceLifetime?.Dispose();
            }
        }
    }

    private sealed class EventSourceCursorComparer : IComparer<EventSourceCursor> {
        private readonly bool _oldest;

        internal EventSourceCursorComparer(bool oldest) {
            _oldest = oldest;
        }

        public int Compare(
            EventSourceCursor? left,
            EventSourceCursor? right) {

            if (ReferenceEquals(left, right)) {
                return 0;
            }
            if (left == null) {
                return 1;
            }
            if (right == null) {
                return -1;
            }

            int timeComparison = _oldest
                ? left.CurrentUtcTicks.CompareTo(right.CurrentUtcTicks)
                : right.CurrentUtcTicks.CompareTo(left.CurrentUtcTicks);
            if (timeComparison != 0) {
                return timeComparison;
            }
            int eventComparison = CompareSimultaneousEvents(
                left.Current,
                right.Current,
                _oldest);
            return eventComparison != 0
                ? eventComparison
                : left.Index.CompareTo(right.Index);
        }
    }
}

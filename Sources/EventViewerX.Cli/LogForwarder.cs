using System.Globalization;
using System.Xml.Linq;
using EventViewerX.Forwarding;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

/// <summary>Reads new events of one log after a saved position and forwards them.</summary>
/// <remarks>The log itself keeps the events while a target is unavailable, so nothing is queued on this computer.</remarks>
internal sealed class LogForwarder {
    // Limits how much is sent again after a failure in a long backlog.
    private const int EventsPerPosition = 5000;
    private readonly string _logName;
    private readonly string? _machineName;
    private readonly EventFilter _filter;
    private readonly EventReadMode _readMode;
    private readonly EventStore? _store;
    private readonly string _consumer;
    private readonly bool _acceptGap;
    private readonly string _earlierSelection;
    private readonly bool _hasLevels;
    private EventStoreCheckpoint[] _superseded = [];
    private Position? _position;
    private EventStoreCheckpoint? _checkpoint;
    private bool _isInitialized;
    private bool _hasStarted;

    internal LogForwarder(
        string logName, string? machineName, EventFilter filter, EventReadMode readMode,
        EventStore? store, string consumer, bool acceptGap) {

        _logName = logName;
        _machineName = machineName;
        _filter = filter;
        _readMode = readMode;
        _store = store;
        _consumer = consumer;
        _acceptGap = acceptGap;
        Computer = string.IsNullOrWhiteSpace(machineName) ? Environment.MachineName : machineName!;
        string[] selection = Program.DescribeFilter(filter);
        // Version 5.0.0 left the levels out of the name and wrote the log the way it was typed.
        _earlierSelection = "forward:" + string.Join(';', selection[..2]);
        _hasLevels = selection[2].Length > 0;
        Container = Program.CreateWatchCheckpointContainer(
            logName.ToUpperInvariant(), _hasLevels ? "forward:" + string.Join(';', selection) : _earlierSelection);
    }

    internal string Computer { get; }

    internal string Container { get; }

    /// <summary>
    /// Finds the position to start from. Every log needs this before the first delivery, because a target that is
    /// unavailable would otherwise move the start of the logs that come later.
    /// </summary>
    /// <param name="onlyNew">Without a saved position, starts at the end of the log.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    internal async Task InitializeAsync(bool onlyNew, CancellationToken cancellationToken) {
        if (_isInitialized) {
            return;
        }
        if (_store != null) {
            _checkpoint = await _store.GetCheckpointAsync(_consumer, Computer, Container, cancellationToken)
                .ConfigureAwait(false);
            string? bookmark = _checkpoint?.BookmarkXml;
            EventStoreCheckpoint[] earlier = _checkpoint == null || !_hasLevels
                ? await FindEarlierAsync(_store, cancellationToken).ConfigureAwait(false)
                : [];
            if (!_hasLevels) {
                _superseded = earlier;
            }
            if (_checkpoint == null && earlier.Length > 0) {
                bookmark = earlier[0].BookmarkXml;
                if (_hasLevels) {
                    // A run without levels can still use that position, so it stays.
                    await Console.Error.WriteLineAsync(
                        $"'{_logName}' on {Computer}: these levels have no position yet, so it continues where forwarding without --level stopped.")
                        .ConfigureAwait(false);
                }
            }
            _position = bookmark == null ? null : Position.FromBookmark(bookmark);
            _hasStarted = _position != null;
        }
        if (_position == null && onlyNew &&
            await ReadEdgeAsync(oldest: false, cancellationToken).ConfigureAwait(false) is Position newest) {
            await SaveAsync(newest, cancellationToken).ConfigureAwait(false);
        }
        _isInitialized = true;
    }

    /// <summary>
    /// Finds the positions of the same log and filter under the names that version 5.0.0 gave them, one for each way
    /// the log was typed. The latest is first.
    /// </summary>
    private async Task<EventStoreCheckpoint[]> FindEarlierAsync(EventStore store, CancellationToken cancellationToken) =>
        !File.Exists(store.Path) ? [] : (await store.GetCheckpointsAsync(cancellationToken).ConfigureAwait(false))
        .Where(saved => string.Equals(saved.Consumer, _consumer, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(saved.Computer, Computer, StringComparison.OrdinalIgnoreCase) &&
            saved.Container != Container &&
            saved.Container.LastIndexOf('|') is int end and > 0 &&
            string.Equals(saved.Container[..end], _logName, StringComparison.OrdinalIgnoreCase) &&
            saved.Container == Program.CreateWatchCheckpointContainer(saved.Container[..end], _earlierSelection))
        .OrderByDescending(static saved => saved.UpdatedAtUtc)
        .ToArray();

    /// <summary>Forwards what the log holds now, after the saved position.</summary>
    /// <param name="forwarder">Destination.</param>
    /// <param name="maximumEvents">Zero for no limit.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    internal async Task<long> ForwardAsync(
        EventForwarder forwarder, long maximumEvents, CancellationToken cancellationToken) {

        await InitializeAsync(onlyNew: false, cancellationToken).ConfigureAwait(false);
        // Read before the events. A filter can skip everything up to here, and the next pass must not search it again.
        Position? newest = await ReadEdgeAsync(oldest: false, cancellationToken).ConfigureAwait(false);
        if (_position != null) {
            if (newest?.RecordId == _position.RecordId) {
                return 0;
            }
            await ValidatePositionAsync(cancellationToken).ConfigureAwait(false);
        }
        if (newest == null) {
            return 0;
        }

        EventFilter filter = _filter.Clone();
        if (_hasStarted) {
            // The start time only chooses where the first run begins. A relative one would skip events after an outage.
            filter.StartTime = null;
        }
        // A log can hold events out of time order. With a saved position the run therefore ends at the first event
        // after the end time, because a position behind that event would leave it out for good.
        DateTime? end = _store == null ? null : filter.EndTime?.ToUniversalTime();
        if (end != null) {
            filter.EndTime = null;
        }
        EventLogBatchQuery query = EventLogQueryFactory.ForChannels(
            new[] { _logName }, new[] { _machineName }, filter,
            new EventLogQueryOptions {
                Oldest = true,
                ReadMode = _readMode,
                MaxEvents = maximumEvents,
                IncludeBookmark = true,
                BookmarkXml = _position?.BookmarkXml,
                // The filter can exclude the saved event. Windows then refuses a strict position after the last match.
                StrictBookmark = false
            });
        long count = 0;
        string? last = null;
        bool reachedEnd = false;
        await foreach (EventObject source in EventLogEngine.ReadBatchAsync(query, cancellationToken).ConfigureAwait(false)) {
            string bookmark = source.BookmarkXml ??
                throw new InvalidDataException($"An event of '{_logName}' has no bookmark.");
            if (source.TimeCreated.ToUniversalTime() > end) {
                reachedEnd = true;
                break;
            }
            if (count == 0 && _position != null && Position.FromBookmark(bookmark).RecordId != _position.RecordId + 1) {
                // The log can have overwritten events between the first check and the query.
                await ValidatePositionAsync(cancellationToken).ConfigureAwait(false);
            }
            // Waiting for an event that is too large would hold back every later one, so it is named and left in the log.
            if (!await Program.TrySendAsync(forwarder, source, cancellationToken).ConfigureAwait(false)) {
                await Program.WriteTooLargeAsync(
                    $"'{_logName}' on {Computer}", source.Id, Position.FromBookmark(bookmark).RecordId).ConfigureAwait(false);
            }
            last = bookmark;
            if (++count % EventsPerPosition == 0) {
                await forwarder.FlushAsync(cancellationToken).ConfigureAwait(false);
                await SaveAsync(Position.FromBookmark(last), cancellationToken).ConfigureAwait(false);
                await ValidatePositionAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        if (count == 0 && _position != null) {
            await ValidatePositionAsync(cancellationToken).ConfigureAwait(false);
        }
        await forwarder.FlushAsync(cancellationToken).ConfigureAwait(false);
        Position? reached = last == null ? null : Position.FromBookmark(last);
        // Later events that this run left out are still to be sent.
        bool stoppedEarly = maximumEvents > 0 && count >= maximumEvents || reachedEnd;
        if (!stoppedEarly && (reached == null || newest.RecordId > reached.RecordId)) {
            reached = newest;
        }
        if (reached != null) {
            await SaveAsync(reached, cancellationToken).ConfigureAwait(false);
        }
        return count;
    }

    /// <summary>Checks that the log still holds every event after the position.</summary>
    private async Task ValidatePositionAsync(CancellationToken cancellationToken) {
        Position? oldest = await ReadEdgeAsync(oldest: true, cancellationToken).ConfigureAwait(false);
        Position? newest = await ReadEdgeAsync(oldest: false, cancellationToken).ConfigureAwait(false);
        try {
            new EventStoreCheckpoint { RecordId = _position!.RecordId }
                .ValidateAvailableRange(oldest?.RecordId, newest?.RecordId);
        } catch (InvalidDataException exception) {
            if (!_acceptGap) {
                throw new InvalidDataException(
                    $"'{_logName}' on {Computer}: {exception.Message} Use --ignore-stale-bookmark to continue with the oldest event that is left.",
                    exception);
            }
            await Console.Error.WriteLineAsync(
                $"'{_logName}' on {Computer}: {exception.Message} Continuing with the oldest event that is left.")
                .ConfigureAwait(false);
            _position = null;
        }
    }

    private async Task<Position?> ReadEdgeAsync(bool oldest, CancellationToken cancellationToken) {
        EventLogBatchQuery query = EventLogBatchQuery.ForChannels(new[] {
            new EventLogChannelQuery(_logName) {
                MachineName = _machineName,
                Oldest = oldest,
                ReadMode = EventReadMode.Metadata,
                MaxEvents = 1,
                IncludeBookmark = true
            }
        });
        await foreach (EventObject source in EventLogEngine.ReadBatchAsync(query, cancellationToken).ConfigureAwait(false)) {
            return source.BookmarkXml is string bookmark ? Position.FromBookmark(bookmark) : null;
        }
        return null;
    }

    private async Task SaveAsync(Position position, CancellationToken cancellationToken) {
        if (_store != null) {
            _checkpoint = await _store.AdvanceCheckpointAsync(new EventStoreCheckpoint {
                Consumer = _consumer,
                Computer = Computer,
                Container = Container,
                RecordId = position.RecordId,
                BookmarkXml = position.BookmarkXml
            }, _checkpoint, cancellationToken).ConfigureAwait(false);
            foreach (EventStoreCheckpoint old in _superseded) {
                await _store.DeleteCheckpointAsync(old.Consumer, old.Computer, old.Container, cancellationToken).ConfigureAwait(false);
            }
            _superseded = [];
        }
        _position = position;
        _hasStarted = true;
    }

    /// <summary>
    /// The record number comes from the bookmark. A forwarded event keeps the number it had on its own computer, which
    /// says nothing about its place in this log.
    /// </summary>
    private sealed record Position(string BookmarkXml, long RecordId) {
        internal static Position FromBookmark(string bookmarkXml) {
            string? value = XElement.Parse(bookmarkXml).Elements()
                .FirstOrDefault(static element => element.Name.LocalName == "Bookmark")?.Attribute("RecordId")?.Value;
            return long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out long recordId)
                ? new Position(bookmarkXml, recordId)
                : throw new InvalidDataException("The event bookmark has no record number.");
        }
    }
}

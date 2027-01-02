using EventViewerX.Native;
using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    internal static async Task<CollectionCheckpointContext?>
        PrepareCollectionCheckpointAsync(
            EventReportRequest request,
            CliArguments options,
            CancellationToken cancellationToken = default) {

        cancellationToken.ThrowIfCancellationRequested();

        string? consumer = options.Get("checkpoint");
        if (consumer == null) {
            return null;
        }
        if (string.IsNullOrWhiteSpace(consumer)) {
            throw new ArgumentException("--checkpoint requires a non-empty consumer name.");
        }
        string storePath = options.Get("write-store") ??
            throw new ArgumentException(
                "--checkpoint requires --write-store so events and progress commit atomically.");
        if (options.Has("explain")) {
            throw new ArgumentException(
                "--checkpoint cannot be combined with --explain because explanation does not read or persist events.");
        }
        if (options.GetLong("max") > 0) {
            throw new ArgumentException(
                "--checkpoint cannot be combined with --max because a result-limited query cannot advance durable collection progress safely.");
        }
        if (options.Has("end")) {
            throw new ArgumentException(
                "--checkpoint cannot be combined with --end because durable collection owns its upper record boundary.");
        }
        if (request.Collectors == null || request.Collectors.Count != 1 ||
            request.MachineNames != null && request.MachineNames.Count > 0 ||
            request.Paths != null && request.Paths.Count > 0) {
            throw new ArgumentException(
                "--checkpoint currently requires exactly one --collector target and does not support direct machines or offline files.");
        }

        string? target = request.Collectors[0];
        string computer = NormalizeCheckpointComputer(target);
        string container = request.CollectorLogName;
        var store = new EventStore(storePath);
        EventStoreCheckpoint? saved = await store.GetCheckpointAsync(
            consumer,
            computer,
            container,
            cancellationToken).ConfigureAwait(false);
        EventLogRecordRange range = ReadRecordRange(target, container, cancellationToken);
        if (saved != null) {
            CheckpointLog.Validate(target, container, saved, range.Newest, cancellationToken);
        }

        if (saved != null) {
            request.StartTime = null;
            request.TimePeriod = null;
            if (CheckpointLog.GetPosition(saved) is long position) {
                string resolvedBookmarkXml = string.IsNullOrWhiteSpace(saved.BookmarkXml)
                    ? EventBookmarkXml.Create(container, position)
                    : saved.BookmarkXml!;
                request.BookmarkXmlResolver =
                    (_, _) => resolvedBookmarkXml;
                // The log was checked above, so a position without later events only means that nothing is new.
                request.StrictBookmark = false;
            }
        } else if (!request.StartTime.HasValue && !request.TimePeriod.HasValue) {
            throw new ArgumentException(
                "The first --checkpoint run requires --since or --start to declare the intentional initial backfill window.");
        }
        (DateTime? start, _) = EventTimeRange.Resolve(request.StartTime, null, request.TimePeriod);
        request.Oldest = true;

        return new CollectionCheckpointContext(
            store,
            new EventStoreCheckpoint {
                Consumer = consumer.Trim(),
                Computer = computer,
                Container = container,
                RecordId = range.NewestRecordId,
                BookmarkXml = range.Newest?.BookmarkXml,
                BoundaryIdentity = range.Newest == null ? null : CheckpointLog.CreateIdentity(range.Newest, container)
            },
            saved,
            target,
            range,
            start?.ToUniversalTime());
    }

    private static EventLogRecordRange ReadRecordRange(
        string? machineName,
        string logName,
        CancellationToken cancellationToken = default) {

        EventObject? oldest = CheckpointLog.ReadEdge(
            machineName,
            logName,
            oldest: true,
            cancellationToken);
        EventObject? newest = CheckpointLog.ReadEdge(
            machineName,
            logName,
            oldest: false,
            cancellationToken);
        if ((oldest == null) != (newest == null)) {
            throw new InvalidDataException(
                $"The retained record range for '{logName}' on '{NormalizeCheckpointComputer(machineName)}' changed while it was inspected; retry collection before advancing the checkpoint.");
        }
        long? oldestPosition = oldest == null ? null : EventCheckpointBoundary.GetPosition(oldest);
        long? newestPosition = newest == null ? null : EventCheckpointBoundary.GetPosition(newest);
        if (oldest != null &&
            (!oldestPosition.HasValue || !newestPosition.HasValue ||
             oldestPosition.Value < 0 ||
             newestPosition.Value < oldestPosition.Value ||
             string.IsNullOrWhiteSpace(newest!.BookmarkXml))) {
            throw new InvalidDataException(
                $"The retained record range for '{logName}' on '{NormalizeCheckpointComputer(machineName)}' is inconsistent; retry collection before advancing the checkpoint.");
        }
        return new EventLogRecordRange(
            oldestPosition,
            oldest?.TimeCreated.ToUniversalTime(),
            newestPosition,
            newest);
    }

    private static string NormalizeCheckpointComputer(string? machineName) =>
        EventLogTarget.IsLocalMachine(machineName)
            ? EventLogTarget.LocalMachineName
            : machineName!.Trim().TrimEnd('.');

    /// <summary>
    /// Stores the events together with the checkpoint. The returned report says when events may be missing, which a later
    /// run can't find out anymore.
    /// </summary>
    internal static async Task<EventReport> WriteCheckpointedStoreAsync(
        EventReport report,
        CollectionCheckpointContext context,
        CancellationToken cancellationToken = default) {

        cancellationToken.ThrowIfCancellationRequested();

        EventLogRecordRange currentRange = ReadRecordRange(
            context.MachineName,
            context.NextCheckpoint.Container,
            cancellationToken);
        if (context.SavedCheckpoint != null) {
            CheckpointLog.Validate(
                context.MachineName, context.NextCheckpoint.Container, context.SavedCheckpoint, currentRange.Newest, cancellationToken);
        }
        if (context.CapturedRange.NewestRecordId.HasValue &&
            (!currentRange.NewestRecordId.HasValue ||
             currentRange.NewestRecordId.Value <
             context.CapturedRange.NewestRecordId.Value)) {
            throw new InvalidDataException(
                "The collector channel was cleared or replaced while collection was running; no events or checkpoint were committed.");
        }
        // The first run has no saved event, and a log can also be replaced while it is read.
        if (currentRange.Newest != null) {
            CheckpointLog.Validate(
                context.MachineName, context.NextCheckpoint.Container, context.NextCheckpoint, currentRange.Newest, cancellationToken);
        }
        if (context.CapturedRange.OldestRecordId.HasValue &&
            currentRange.OldestRecordId.HasValue &&
            currentRange.OldestRecordId.Value <
            context.CapturedRange.OldestRecordId.Value) {
            throw new InvalidDataException(
                "The collector channel's retained record range moved backwards while collection was running; no events or checkpoint were committed.");
        }
        if (report.ScanLimitReached) {
            throw new InvalidDataException(
                "The collection candidate limit was reached; no events or checkpoint were committed. Increase --max-candidates and retry.");
        }
        if (report.Coverage.Count == 0) {
            throw new InvalidDataException(
                "Collection returned no source-coverage evidence; no events or checkpoint were committed.");
        }
        EventReportCoverage[] failures = report.Coverage
            .Where(static coverage => !coverage.Succeeded)
            .ToArray();
        if (failures.Length > 0) {
            throw new InvalidDataException(
                "Collection was incomplete for " +
                string.Join(
                    ", ",
                    failures.Select(static failure =>
                        $"{failure.MachineName}/{failure.LogName} ({failure.Status})")) +
                "; no events or checkpoint were committed.");
        }

        if (DescribeGap(context, currentRange) is string gap) {
            report = report.WithDiagnostic(EventCompletenessDiagnostic.Compose(report.CompletenessDiagnostic, gap)!);
        }
        EventStoreWriteResult result = await context.Store
            .WriteAsync(
                report,
                context.NextCheckpoint,
                context.SavedCheckpoint,
                cancellationToken)
            .ConfigureAwait(false);
        Console.Error.WriteLine(
            $"Stored {result.Inserted} new rows; skipped {result.Duplicates} duplicates and committed checkpoint '{context.NextCheckpoint.Consumer}' at record {context.NextCheckpoint.RecordId?.ToString() ?? "<empty>"} in {Path.GetFullPath(context.Store.Path)}.");
        return report;
    }

    /// <summary>
    /// Finds events that the log lost before this run could read them. The range is the one after reading, so it also shows
    /// what was overwritten meanwhile. Repeating the run would not bring those events back, so it isn't refused.
    /// </summary>
    internal static string? DescribeGap(CollectionCheckpointContext context, EventLogRecordRange range) {
        string container = context.NextCheckpoint.Container, computer = context.NextCheckpoint.Computer;
        if (context.SavedCheckpoint == null) {
            return context.StartUtc is { } start && EventLogReach.MayLackEventsSince(range.OldestRecordId, range.OldestTimeUtc, start)
                ? EventLogReach.Describe(container, computer, range.OldestTimeUtc!.Value, start)
                : null;
        }
        // A saved position was checked already.
        return CheckpointLog.GetPosition(context.SavedCheckpoint) == null && EventLogReach.LacksEventsAfter(null, range.OldestRecordId)
            ? $"The log {container} on {computer} was empty at the last run, and its oldest event is now number {range.OldestRecordId}, so earlier events may be missing."
            : null;
    }

    internal sealed class CollectionCheckpointContext {
        internal CollectionCheckpointContext(
            EventStore store,
            EventStoreCheckpoint nextCheckpoint,
            EventStoreCheckpoint? savedCheckpoint,
            string? machineName,
            EventLogRecordRange capturedRange,
            DateTime? startUtc) {

            Store = store;
            NextCheckpoint = nextCheckpoint;
            SavedCheckpoint = savedCheckpoint;
            MachineName = machineName;
            CapturedRange = capturedRange;
            StartUtc = startUtc;
        }

        internal EventStore Store { get; }
        internal EventStoreCheckpoint NextCheckpoint { get; }
        internal EventStoreCheckpoint? SavedCheckpoint { get; }
        internal string? MachineName { get; }
        internal EventLogRecordRange CapturedRange { get; }

        /// <summary>Time from which the first run wants events. Later runs continue at the checkpoint.</summary>
        internal DateTime? StartUtc { get; }
    }

    internal readonly struct EventLogRecordRange {
        internal EventLogRecordRange(
            long? oldestRecordId,
            DateTime? oldestTimeUtc,
            long? newestRecordId,
            EventObject? newest) {

            OldestRecordId = oldestRecordId;
            OldestTimeUtc = oldestTimeUtc;
            NewestRecordId = newestRecordId;
            Newest = newest;
        }

        internal long? OldestRecordId { get; }
        internal DateTime? OldestTimeUtc { get; }
        internal long? NewestRecordId { get; }
        internal EventObject? Newest { get; }
    }
}

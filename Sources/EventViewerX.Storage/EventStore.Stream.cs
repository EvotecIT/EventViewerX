using DBAClientX;
using EventViewerX.Reporting;

namespace EventViewerX.Storage;

public sealed partial class EventStore {
    /// <summary>
    /// Streams selected history in deterministic time and insertion order without retaining the result set.
    /// Schema and rows share a deferred read snapshot, so concurrent writers can continue.
    /// Keyset pages hold only a bounded number of rows on every supported target.
    /// The caller receives a completion summary only after every delivered row has been handled.
    /// </summary>
    public Task<EventStoreRowReadResult> StreamRowsAsync(
        EventStoreQuery query,
        Func<EventReportRow, CancellationToken, Task> onRow,
        CancellationToken cancellationToken = default) {

        if (query == null) {
            throw new ArgumentNullException(nameof(query));
        }
        if (onRow == null) {
            throw new ArgumentNullException(nameof(onRow));
        }
        return StreamRowsCoreAsync(
            query.Snapshot(),
            async (row, context) => {
                EventReportEngine.NormalizeStoredRowCore(row, GetSchema(row, context), _serialization.ResolveType);
                await onRow(row, cancellationToken).ConfigureAwait(false);
                return true;
            },
            onSchemas: null,
            cancellationToken);
    }

    private static EventReportSectionSchema GetSchema(EventReportRow row, StoredSchemaContext context) =>
        context.ByName.TryGetValue(row.Type, out EventReportSectionSchema? schema)
            ? schema
            : throw new InvalidDataException($"Stored row type '{row.Type}' has no persisted schema.");

    /// <summary>
    /// Runs reads that see the same data. SQLite's deferred BEGIN stays read-only and lets others write meanwhile.
    /// The regular transaction helper of DbaClientX starts a write transaction and would hold them back.
    /// </summary>
    private static async Task<T> ReadSnapshotAsync<T>(
        SQLiteAsyncSession session,
        Func<Task<T>> read,
        CancellationToken cancellationToken) {

        await session.ExecuteNonQueryAsync(
            "BEGIN DEFERRED TRANSACTION;",
            cancellationToken: cancellationToken).ConfigureAwait(false);
        try {
            return await read().ConfigureAwait(false);
        } finally {
            await session.ExecuteNonQueryAsync("ROLLBACK;").ConfigureAwait(false);
        }
    }

    /// <summary>Reads the selected rows until <paramref name="onRow"/> returns false.</summary>
    private async Task<EventStoreRowReadResult> StreamRowsCoreAsync(
        EventStoreQuery snapshot,
        Func<EventReportRow, StoredSchemaContext, Task<bool>> onRow,
        Action<IReadOnlyList<EventReportSectionSchema>>? onSchemas,
        CancellationToken cancellationToken) {

        EnsureExisting();
        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        await using SQLiteAsyncSession session = await sqlite
            .OpenSessionAsync(Path, cancellationToken)
            .ConfigureAwait(false);
        return await ReadSnapshotAsync(session, async () => {
            StoredSchemaContext schemaContext = await ReadSchemaContextAsync(
                session,
                snapshot.ResolveDefinitionNames(),
                snapshot.DefinitionSchemas,
                cancellationToken).ConfigureAwait(false);
            snapshot.Predicate = NormalizeStoredPredicate(snapshot.Predicate, schemaContext.Schemas);
            Func<IReadOnlyDictionary<string, object?>, bool>? matches = snapshot.Predicate == null
                ? null
                : EventPredicateEvaluator.CompileFields(snapshot.Predicate);
            onSchemas?.Invoke(schemaContext.Schemas);
            int candidateLimit = BuildReadCommand(snapshot, schemaContext.Pushdown).CandidateLimit;
            string[] definitionNames = snapshot.ResolveDefinitionNames();
            bool filtersRows = matches != null || RequiresManagedTextMatching(snapshot);
            long scanned = 0;
            long delivered = 0;
            bool scanLimitReached = false;
            bool resultLimitReached = false;
            string? cursorTime = null;
            long? cursorRowId = null;
            bool continueReading = true;
            while (continueReading) {
                // Without a managed filter, the rows still wanted and one more, which tells whether others follow, are enough.
                int pageLimit = snapshot.MaxEvents > 0 && !filtersRows
                    ? (int)Math.Min(snapshot.MaxEvents - delivered, StoredReadPageSize - 1) + 1
                    : StoredReadPageSize;
                QueryCommand command = BuildReadCommand(
                    snapshot, schemaContext.Pushdown, cursorTime, cursorRowId, includeRowId: true);
                var parameters = new Dictionary<string, object?>(command.Parameters) {
                    ["$pageLimit"] = pageLimit
                };
                IReadOnlyList<(EventReportRow Row, string CursorTime, long CursorRowId)> page =
                    await session.QueryAsListAsync(
                        command.Sql + " LIMIT $pageLimit;",
                        record => (MapEventRow(record, schemaContext),
                            record.GetString(1), record.GetInt64(23)),
                        parameters,
                        cancellationToken: cancellationToken).ConfigureAwait(false);
                foreach ((EventReportRow row, string nextTime, long nextRowId) in page) {
                    cursorTime = nextTime;
                    cursorRowId = nextRowId;
                    if (!await ConsumeAsync(row).ConfigureAwait(false)) {
                        continueReading = false;
                        break;
                    }
                }
                if (page.Count < pageLimit) {
                    break;
                }
            }
            return new EventStoreRowReadResult(
                delivered,
                scanned,
                scanLimitReached || resultLimitReached,
                CreateReadCompletenessDiagnostic(snapshot.MaxEvents, scanLimitReached, resultLimitReached));

            async Task<bool> ConsumeAsync(EventReportRow row) {
                cancellationToken.ThrowIfCancellationRequested();
                if (candidateLimit > 0 && scanned >= candidateLimit) {
                    scanLimitReached = true;
                    return false;
                }
                scanned++;
                if (!MatchesDirectTextSelection(snapshot, definitionNames, row) ||
                    matches != null && !matches(row.ToPredicateDictionary())) {
                    return true;
                }
                if (snapshot.MaxEvents > 0 && delivered >= snapshot.MaxEvents) {
                    resultLimitReached = true;
                    return false;
                }
                delivered++;
                return await onRow(row, schemaContext).ConfigureAwait(false);
            }
        }, cancellationToken).ConfigureAwait(false);
    }
}

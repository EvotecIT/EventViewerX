using System.Security.Cryptography;
using System.Text.Json;
using DBAClientX;
using EventViewerX.Reporting;

namespace EventViewerX.Storage;

public sealed partial class EventStore {
    private static readonly HashSet<string> DerivedReportTypes = new(
        new[] {
            "EventStoreSummary",
            "EventAggregation",
            "EventOccurrence",
            "DetectionFinding",
            "IncidentTimeline",
            "DecisionMetric"
        },
        StringComparer.OrdinalIgnoreCase);

    /// <summary>Stores one normalized report and optional checkpoint in a single transaction.</summary>
    public Task<EventStoreWriteResult> WriteAsync(
        EventReport report,
        EventStoreCheckpoint? checkpoint = null,
        CancellationToken cancellationToken = default) =>
        WriteCoreAsync(
            report,
            checkpoint,
            expectedCheckpoint: null,
            compareExpectedCheckpoint: false,
            cancellationToken);

    /// <summary>
    /// Stores one normalized report and advances a checkpoint only when its
    /// current durable value still equals the value observed before querying.
    /// </summary>
    public Task<EventStoreWriteResult> WriteAsync(
        EventReport report,
        EventStoreCheckpoint checkpoint,
        EventStoreCheckpoint? expectedCheckpoint,
        CancellationToken cancellationToken = default) =>
        WriteCoreAsync(
            report,
            checkpoint,
            expectedCheckpoint,
            compareExpectedCheckpoint: true,
            cancellationToken);

    /// <param name="report">Report to store.</param>
    /// <param name="checkpoint">Checkpoint that is stored with it.</param>
    /// <param name="expectedCheckpoint">Checkpoint that the caller saw before it read the events.</param>
    /// <param name="compareExpectedCheckpoint">Refuse the write when the stored checkpoint is another one.</param>
    /// <param name="cancellationToken">Cancels the write.</param>
    /// <param name="normalized">This store already copied the rows and converted their values.</param>
    private async Task<EventStoreWriteResult> WriteCoreAsync(
        EventReport report,
        EventStoreCheckpoint? checkpoint,
        EventStoreCheckpoint? expectedCheckpoint,
        bool compareExpectedCheckpoint,
        CancellationToken cancellationToken,
        bool normalized = false) {

        if (report == null) {
            throw new ArgumentNullException(nameof(report));
        }
        EventStoreCheckpoint? checkpointSnapshot = SnapshotCheckpoint(checkpoint);
        EventStoreCheckpoint? expectedCheckpointSnapshot =
            SnapshotCheckpoint(expectedCheckpoint);
        EventReportRow[] rows = report.Rows.ToArray();
        EventReportSectionSchema[] incomingSchemas = report.Sections
            .Select(EventReportSectionSchema.FromSection)
            .ToArray();
        string? derivedReportType = rows.Select(static row => row.Type)
            .Concat(incomingSchemas.Select(static schema => schema.Name))
            .FirstOrDefault(DerivedReportTypes.Contains);
        if (derivedReportType != null) {
            throw new InvalidDataException(
                $"Derived {derivedReportType} reports cannot be written back into EventStore history. " +
                "Store source events and regenerate summaries from them.");
        }
        EventReportSectionSchema[] schemas = NormalizeIncomingSchemas(incomingSchemas);
        var schemaNames = new HashSet<string>(schemas.Select(static schema => schema.Name),
            StringComparer.OrdinalIgnoreCase);
        if (rows.Any(row => !schemaNames.Contains(row.Type) &&
                            !string.Equals(row.Type, "Generic", StringComparison.OrdinalIgnoreCase))) {
            throw new InvalidDataException("Every stored typed row must have a matching homogeneous report schema.");
        }
        if (!normalized) {
            rows = EventReportEngine.CreateStoredCore(_serialization.ResolveType, rows, schemas).Rows.ToArray();
        }
        EnsureWritable();

        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        await using SQLiteAsyncSession session = await sqlite
            .OpenSessionAsync(Path, cancellationToken)
            .ConfigureAwait(false);
        return await session.RunInTransactionAsync(async (transaction, token) => {
            string updatedAt = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            IReadOnlyList<StoredDefinitionSchema> storedDefinitions = await transaction.QueryAsListAsync(
                "SELECT definition_name, schema_hash, schema_json FROM evx_definitions;",
                static record => new StoredDefinitionSchema(
                    record.GetString(0),
                    record.GetString(1),
                    record.GetString(2)),
                cancellationToken: token).ConfigureAwait(false);
            string[] ambiguousDefinitions = storedDefinitions
                .GroupBy(static definition => definition.Name, StringComparer.OrdinalIgnoreCase)
                .Where(static group => group.Count() > 1)
                .Select(static group => group.Key)
                .ToArray();
            if (ambiguousDefinitions.Length > 0) {
                throw new InvalidDataException(
                    "Stored definitions contain Unicode case-equivalent names that cannot be selected unambiguously: " +
                    string.Join(", ", ambiguousDefinitions) + ".");
            }
            var canonicalNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var builtInNames = new HashSet<string>(
                schemas.Where(static schema => schema.Kind == EventReportSectionKind.Typed).Select(static schema => schema.Name),
                StringComparer.OrdinalIgnoreCase);
            foreach (EventReportSectionSchema incomingSchema in schemas) {
                string requestedName = incomingSchema.Name;
                StoredDefinitionSchema? existingDefinition = storedDefinitions.FirstOrDefault(definition =>
                    string.Equals(definition.Name, requestedName, StringComparison.OrdinalIgnoreCase));
                EventReportSectionSchema schema = incomingSchema;
                bool extended = false;
                if (existingDefinition != null) {
                    EventReportSectionSchema storedSchema = DeserializeStoredSchema(existingDefinition);
                    if (storedSchema.Kind != schema.Kind) {
                        throw new InvalidDataException(
                            $"Stored definition '{existingDefinition.Name}' cannot change from " +
                            $"{storedSchema.Kind} to {schema.Kind}.");
                    }
                    if (schema.Kind == EventReportSectionKind.Generic) {
                        schema = MergeGenericSchemas(storedSchema, schema);
                    } else if (ExtendsStoredSchema(schema, storedSchema)) {
                        schema = MergeBuiltInSchemas(schema, storedSchema);
                        extended = true;
                    }
                    schema.Name = existingDefinition.Name;
                }
                canonicalNames[requestedName] = schema.Name;
                string schemaHash = CreateSchemaHash(schema);
                if (existingDefinition != null && !extended &&
                    !string.Equals(existingDefinition.Hash, schemaHash, StringComparison.Ordinal) &&
                    !HasEquivalentSchema(existingDefinition.Json, schemaHash)) {
                    object? existingRows = await transaction.ExecuteScalarAsync(
                        "SELECT COUNT(*) FROM evx_events WHERE definition_name = $name;",
                        new Dictionary<string, object?> { ["$name"] = schema.Name },
                        token).ConfigureAwait(false);
                    if (Convert.ToInt64(existingRows, CultureInfo.InvariantCulture) > 0) {
                        throw new InvalidDataException(
                            $"Stored definition '{schema.Name}' has a different column schema. " +
                            "Prune its existing rows or use a new definition name before writing the revised schema.");
                    }
                }
                await transaction.ExecuteNonQueryAsync(
                    UpsertDefinitionSql,
                    new Dictionary<string, object?> {
                        ["$name"] = schema.Name,
                        ["$display"] = schema.DisplayName,
                        ["$description"] = schema.Description,
                        ["$kind"] = (int)schema.Kind,
                        ["$schemaHash"] = schemaHash,
                        ["$schema"] = EventJson.Serialize(schema, JsonOptions),
                        ["$updated"] = updatedAt
                    },
                    token).ConfigureAwait(false);
            }
            int inserted = 0;
            using SQLitePreparedCommand insert = transaction.Prepare(InsertEventSql, EventParameterNames);
            foreach (EventReportRow row in rows) {
                token.ThrowIfCancellationRequested();
                string definitionName = canonicalNames.TryGetValue(row.Type, out string? canonicalName)
                    ? canonicalName
                    : row.Type;
                inserted += await insert.ExecuteNonQueryAsync(
                    CreateEventParameters(row, definitionName, updatedAt, builtInNames.Contains(row.Type)),
                    token).ConfigureAwait(false);
            }
            EventStoreCheckpoint? committedCheckpoint = null;
            if (checkpointSnapshot != null) {
                EventStoreCheckpoint storedCheckpoint = await ResolveCheckpointIdentityAsync(
                    transaction,
                    checkpointSnapshot,
                    expectedCheckpointSnapshot,
                    compareExpectedCheckpoint,
                    token).ConfigureAwait(false);
                await transaction.ExecuteNonQueryAsync(
                    UpsertCheckpointSql,
                    new Dictionary<string, object?> {
                        ["$consumer"] = storedCheckpoint.Consumer,
                        ["$computer"] = storedCheckpoint.Computer,
                        ["$container"] = storedCheckpoint.Container,
                        ["$identityKey"] = CreateCheckpointIdentityKey(storedCheckpoint.Consumer, storedCheckpoint.Computer, storedCheckpoint.Container),
                        ["$recordId"] = storedCheckpoint.RecordId,
                        ["$bookmark"] = storedCheckpoint.BookmarkXml,
                        ["$boundary"] = storedCheckpoint.BoundaryIdentity,
                        ["$updated"] = updatedAt
                    },
                    token).ConfigureAwait(false);
                storedCheckpoint.UpdatedAtUtc = ParseUtc(updatedAt);
                committedCheckpoint = SnapshotCheckpoint(storedCheckpoint);
            }
            return new EventStoreWriteResult(rows.Length, inserted, checkpointSnapshot != null, committedCheckpoint);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Gets a detached durable checkpoint for one consumer and source, or null when there is none or no store yet.</summary>
    public async Task<EventStoreCheckpoint?> GetCheckpointAsync(
        string consumer,
        string computer,
        string container,
        CancellationToken cancellationToken = default) {

        if (string.IsNullOrWhiteSpace(consumer) || string.IsNullOrWhiteSpace(computer) ||
            string.IsNullOrWhiteSpace(container)) {
            throw new ArgumentException("Consumer, computer, and container are required.");
        }
        string normalizedConsumer = consumer.Trim();
        string normalizedComputer = computer.Trim();
        string normalizedContainer = container.Trim();
        // The first run of a consumer asks before there is a store.
        if (!_initialized && !File.Exists(Path)) {
            return null;
        }
        EnsureExisting();
        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        await using SQLiteAsyncSession session = await sqlite
            .OpenSessionAsync(Path, cancellationToken)
            .ConfigureAwait(false);
        StoredCheckpointRow[] rows = await FindCheckpointRowsAsync(session, normalizedConsumer,
            normalizedComputer, normalizedContainer, cancellationToken).ConfigureAwait(false);
        StoredCheckpointRow? row = rows.OrderByDescending(item => ParseUtc(item.UpdatedUtc)).FirstOrDefault();
        return row == null ? null : new EventStoreCheckpoint {
            Consumer = row.Consumer, Computer = row.Computer, Container = row.Container,
            RecordId = row.RecordId, BookmarkXml = row.BookmarkXml, BoundaryIdentity = row.BoundaryIdentity, UpdatedAtUtc = ParseUtc(row.UpdatedUtc)
        };
    }

    // The values of CreateEventParameters are in this order.
    private static readonly string[] EventParameterNames = {
        "$key",
        "$originalKey",
        "$transportKind",
        "$observationIdentity",
        "$definition",
        "$time",
        "$eventId",
        "$recordId",
        "$provider",
        "$sourceLog",
        "$containerLog",
        "$sourceComputer",
        "$collectorComputer",
        "$level",
        "$levelValue",
        "$activityId",
        "$relatedActivityId",
        "$processId",
        "$threadId",
        "$auditSucceeded",
        "$message",
        "$values",
        "$received",
        "$processed",
        "$inserted",
        "$builtIn"
    };

    private object?[] CreateEventParameters(
        EventReportRow row,
        string definitionName,
        string insertedAt,
        bool builtIn) {

        EventTransportKind transport = GetTransportKind(
            row.SourceKind,
            row.SourceLog,
            row.ContainerLog);
        string originalKey = CreateOriginalEventKey(row, definitionName);
        return new object?[] {
            CreateEventKey(originalKey, row),
            originalKey,
            (int)transport,
            row.ObservationIdentity ?? string.Empty,
            definitionName,
            row.TimeCreated.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            row.EventId,
            row.RecordId,
            row.Provider ?? string.Empty,
            row.SourceLog ?? string.Empty,
            row.ContainerLog ?? string.Empty,
            row.SourceComputer ?? string.Empty,
            row.CollectorComputer ?? string.Empty,
            row.Level ?? string.Empty,
            row.LevelValue,
            row.ActivityId?.ToString("D"),
            row.RelatedActivityId?.ToString("D"),
            row.ProcessId,
            row.ThreadId,
            row.AuditSucceeded.HasValue ? row.AuditSucceeded.Value ? 1 : 0 : null,
            row.Message ?? string.Empty,
            EventJson.Serialize(row.Values, JsonOptions),
            row.ReceivedTimeUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            row.ProcessedTimeUtc?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            insertedAt,
            builtIn ? 1 : 0
        };
    }

    private static string CreateEventKey(string originalKey, EventReportRow row) {
        string identity = string.Join("\0", new[] {
            originalKey,
            row.RecordId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            NormalizeSqliteNoCaseIdentity(row.ContainerLog),
            NormalizeSqliteNoCaseIdentity(row.CollectorComputer)
        });
        return CreateSha256(identity);
    }

    private static string CreateEventKey(
        StoredIdentityCandidate candidate,
        string definitionName,
        long? recordId) {

        string identity = string.Join("\0", new[] {
            CreateOriginalEventKey(candidate, definitionName, recordId),
            recordId?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
            NormalizeSqliteNoCaseIdentity(candidate.ContainerLog),
            NormalizeSqliteNoCaseIdentity(candidate.CollectorComputer)
        });
        return CreateSha256(identity);
    }

    private string CreateOriginalEventKey(EventReportRow row, string definitionName) {
        string identity = CreateOriginalEventIdentity(
            row.SourceComputer,
            row.SourceLog,
            row.EventId,
            row.Provider,
            row.TimeCreated.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            definitionName,
            row.RecordId,
            row.ActivityId?.ToString("D"),
            row.RelatedActivityId?.ToString("D"),
            CreateSemanticIdentity(row.Values));
        return CreateSha256(identity);
    }

    private static string CreateOriginalEventKey(
        StoredIdentityCandidate candidate,
        string definitionName,
        long? recordId) {

        string identity = CreateOriginalEventIdentity(
            candidate.SourceComputer,
            candidate.SourceLog,
            candidate.EventId,
            candidate.Provider,
            candidate.TimeCreatedUtc,
            definitionName,
            recordId,
            candidate.ActivityId,
            candidate.RelatedActivityId,
            CreateSemanticIdentity(candidate.Values));
        return CreateSha256(identity);
    }

    private static string CreateOriginalEventIdentity(
        string? sourceComputer,
        string? sourceLog,
        int eventId,
        string? provider,
        string timeCreatedUtc,
        string definitionName,
        long? recordId,
        string? activityId,
        string? relatedActivityId,
        string semanticIdentity) {

        var components = new List<string> {
            NormalizeSqliteNoCaseIdentity(sourceComputer),
            NormalizeSqliteNoCaseIdentity(sourceLog),
            eventId.ToString(CultureInfo.InvariantCulture),
            NormalizeSqliteNoCaseIdentity(provider),
            timeCreatedUtc,
            NormalizeSqliteNoCaseIdentity(definitionName)
        };
        if (!recordId.HasValue) {
            components.Add(activityId ?? string.Empty);
            components.Add(relatedActivityId ?? string.Empty);
        }
        components.Add(semanticIdentity);
        return string.Join("\0", components);
    }

    private static string CreateSha256(string identity) {
        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(identity));
        const string digits = "0123456789abcdef";
        var characters = new char[hash.Length * 2];
        for (int index = 0; index < hash.Length; index++) {
            characters[index * 2] = digits[hash[index] >> 4];
            characters[(index * 2) + 1] = digits[hash[index] & 15];
        }
        return new string(characters);
    }

    private string CreateSemanticIdentity(IReadOnlyDictionary<string, object?> values) {
        return string.Join(
            "\u001e",
            values
                .OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static item => item.Key, StringComparer.Ordinal)
                .Select(item =>
                    NormalizeSqliteNoCaseIdentity(item.Key) +
                    "\u001f" +
                    NormalizeLineEnds(EventJson.Serialize(item.Value, JsonOptions))));
    }

    // Windows gives the fields of an event with other line ends than a saved file has. It is still the same event.
    private static string NormalizeLineEnds(string json) => json.IndexOf("\\r", StringComparison.Ordinal) < 0
        ? json
        : System.Text.RegularExpressions.Regex.Replace(json, @"\G((?:[^\\]|\\[^r])*)\\r(?:\\n)?", "$1\\n");

    private static string CreateSemanticIdentity(IReadOnlyDictionary<string, JsonElement> values) {
        return string.Join(
            "\u001e",
            values
                .OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
                .ThenBy(static item => item.Key, StringComparer.Ordinal)
                .Select(static item =>
                    NormalizeSqliteNoCaseIdentity(item.Key) +
                    "\u001f" +
                    NormalizeLineEnds(item.Value.GetRawText())));
    }

    private static EventTransportKind GetTransportKind(
        EventLogQuerySourceKind sourceKind,
        string? sourceLog,
        string? containerLog) {

        if (sourceKind == EventLogQuerySourceKind.File ||
            sourceKind == EventLogQuerySourceKind.Auto &&
            !string.IsNullOrWhiteSpace(containerLog) &&
            containerLog!.EndsWith(".evtx", StringComparison.OrdinalIgnoreCase)) {
            return EventTransportKind.File;
        }
        bool differentContainer = !string.Equals(
            sourceLog,
            containerLog,
            StringComparison.OrdinalIgnoreCase);
        return differentContainer
            ? EventTransportKind.Collector
            : EventTransportKind.Direct;
    }

    private static string NormalizeSqliteNoCaseIdentity(string? value) {
        if (string.IsNullOrEmpty(value)) {
            return string.Empty;
        }
        char[] characters = value!.ToCharArray();
        for (int index = 0; index < characters.Length; index++) {
            if (characters[index] is >= 'a' and <= 'z') {
                characters[index] = (char)(characters[index] - ('a' - 'A'));
            }
        }
        return new string(characters);
    }

    private static void ValidateCheckpoint(EventStoreCheckpoint? checkpoint) {
        if (checkpoint == null) {
            return;
        }
        if (string.IsNullOrWhiteSpace(checkpoint.Consumer) ||
            string.IsNullOrWhiteSpace(checkpoint.Computer) ||
            string.IsNullOrWhiteSpace(checkpoint.Container)) {
            throw new ArgumentException("Checkpoint consumer, computer, and container are required.", nameof(checkpoint));
        }
        if (checkpoint.RecordId < 0) {
            throw new ArgumentOutOfRangeException(
                nameof(checkpoint),
                "Checkpoint record ID must be greater than or equal to zero.");
        }
    }

    private const string UpsertDefinitionSql = @"
INSERT INTO evx_definitions
    (definition_name, display_name, description, kind, schema_hash, schema_json, updated_utc)
VALUES ($name, $display, $description, $kind, $schemaHash, $schema, $updated)
ON CONFLICT(definition_name) DO UPDATE SET
    display_name = excluded.display_name,
    description = excluded.description,
    kind = excluded.kind,
    schema_hash = excluded.schema_hash,
    schema_json = excluded.schema_json,
    updated_utc = excluded.updated_utc;";

    // The key of a row covers its values. A built-in type that got a column gives the same event another key, so its rows are
    // also compared by the record they come from. Otherwise events of an earlier version would be stored a second time.
    private const string InsertEventSql = @"
INSERT OR IGNORE INTO evx_events
    (event_key, original_event_key, transport_kind, observation_identity,
     definition_name, event_time_utc, event_id, record_id, provider,
     source_log, container_log, source_computer, collector_computer, level,
     level_value, activity_id, related_activity_id, process_id, thread_id, audit_succeeded, message, values_json,
     received_time_utc, processed_time_utc, inserted_utc)
SELECT
    $key, $originalKey, $transportKind, $observationIdentity,
     $definition, $time, $eventId, $recordId, $provider,
     $sourceLog, $containerLog, $sourceComputer, $collectorComputer, $level,
     $levelValue, $activityId, $relatedActivityId, $processId, $threadId, $auditSucceeded, $message, $values,
     COALESCE($received, $inserted), COALESCE($processed, $inserted), $inserted
WHERE $builtIn = 0 OR $recordId IS NULL OR NOT EXISTS (
    SELECT 1 FROM evx_events
    WHERE definition_name = $definition AND event_time_utc = $time AND record_id = $recordId AND event_id = $eventId
      AND provider = $provider COLLATE NOCASE
      AND source_log = $sourceLog COLLATE NOCASE
      AND source_computer = $sourceComputer COLLATE NOCASE
      AND container_log = $containerLog COLLATE NOCASE
      AND collector_computer = $collectorComputer COLLATE NOCASE);";

    private const string UpsertCheckpointSql = @"
INSERT INTO evx_checkpoints
    (consumer, computer, container, record_id, bookmark_xml, updated_utc, identity_key, boundary_identity)
VALUES ($consumer, $computer, $container, $recordId, $bookmark, $updated, $identityKey, $boundary)
ON CONFLICT(consumer, computer, container) DO UPDATE SET
    record_id = excluded.record_id,
    bookmark_xml = excluded.bookmark_xml,
    updated_utc = excluded.updated_utc,
    identity_key = excluded.identity_key,
    boundary_identity = excluded.boundary_identity;";

    private sealed class StoredIdentityCandidate {
        internal StoredIdentityCandidate(
            string timeCreatedUtc,
            int eventId,
            string provider,
            string sourceLog,
            string containerLog,
            string sourceComputer,
            string collectorComputer,
            string? activityId,
            string? relatedActivityId,
            IReadOnlyDictionary<string, JsonElement> values) {

            TimeCreatedUtc = timeCreatedUtc;
            EventId = eventId;
            Provider = provider;
            SourceLog = sourceLog;
            ContainerLog = containerLog;
            SourceComputer = sourceComputer;
            CollectorComputer = collectorComputer;
            ActivityId = activityId;
            RelatedActivityId = relatedActivityId;
            Values = values;
        }

        internal string TimeCreatedUtc { get; }
        internal int EventId { get; }
        internal string Provider { get; }
        internal string SourceLog { get; }
        internal string ContainerLog { get; }
        internal string SourceComputer { get; }
        internal string CollectorComputer { get; }
        internal string? ActivityId { get; }
        internal string? RelatedActivityId { get; }
        internal IReadOnlyDictionary<string, JsonElement> Values { get; }
    }

    private enum EventTransportKind {
        Direct,
        Collector,
        File
    }

}

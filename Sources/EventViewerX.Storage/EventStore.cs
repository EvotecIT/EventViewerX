using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using DBAClientX;

namespace EventViewerX.Storage;

/// <summary>Optional local SQLite history store backed by the shared DbaClientX provider layer.</summary>
public sealed partial class EventStore {
    private const int SchemaVersion = 1;
    private const int IdentityMigrationPageSize = 256;
    private readonly object _initializationLock = new();
    private bool _initialized;
    private bool _hasWriterIndexes;

    /// <summary>Creates a local event store for one SQLite database path.</summary>
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Arbitrary stored CLR values require preserved JSON metadata. Supply generated value contracts to the EventStore constructor for Native AOT.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Arbitrary stored CLR values may require runtime JSON serialization code. Supply generated value contracts to the EventStore constructor for Native AOT.")]
#endif
    public EventStore(string path) : this(path, StoreSerialization.CreateReflection()) { }

    /// <summary>Absolute SQLite database path.</summary>
    public string Path { get; }

    /// <summary>Creates or validates the current storage schema.</summary>
    public void Initialize() => Initialize(create: true);

    private void Initialize(bool create) {
        lock (_initializationLock) {
            if (_initialized) {
                return;
            }
            string? directory = System.IO.Path.GetDirectoryName(Path);
            if (!string.IsNullOrWhiteSpace(directory)) {
                Directory.CreateDirectory(directory!);
            }
            using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
            using SQLiteSession session = sqlite.OpenSession(Path);
            object? metadataTable = session.ExecuteScalar(
                "SELECT 1 FROM sqlite_master " +
                "WHERE type = 'table' AND name = 'evx_store_metadata' LIMIT 1;");
            if (metadataTable != null) {
                ValidateSchemaVersion(session.ExecuteScalar(
                    "SELECT schema_version FROM evx_store_metadata WHERE singleton_id = 1;"));
            } else if (!create) {
                throw new InvalidDataException($"'{Path}' is not an EventViewerX event store.");
            }
            if (metadataTable != null && IsCurrent(session)) {
                _initialized = true;
                return;
            }
            session.ExecuteNonQuery("PRAGMA journal_mode=WAL;");
            session.ExecuteNonQuery("PRAGMA synchronous=NORMAL;");
            session.ExecuteNonQuery(SchemaSql);
            ValidateSchemaVersion(session.ExecuteScalar(
                "SELECT schema_version FROM evx_store_metadata WHERE singleton_id = 1;"));
            EnsureActivityMetadataSchema(session);
            EnsureExecutionMetadataSchema(session);
            EnsureAuditMetadataSchema(session);
            EnsureEventIdentitySchema(session);
            EnsureCheckpointIdentitySchema(session);
            EnsureFindingSchema(session);
            _initialized = true;
        }
    }

    /// <summary>
    /// Whether the store already has everything that this version needs. Reading such a store takes no write lock, so it
    /// works while another process writes a large batch.
    /// </summary>
    private static bool IsCurrent(SQLiteSession session) {
        if (!string.Equals(
                Convert.ToString(session.ExecuteScalar("PRAGMA journal_mode;"), CultureInfo.InvariantCulture),
                "wal",
                StringComparison.OrdinalIgnoreCase)) {
            return false;
        }
        foreach (StoreTableContract table in StoreSchemaContracts) {
            IReadOnlyList<string> columns = session.QueryAsList(
                $"PRAGMA table_info({table.TableName});",
                static record => record.GetString(1));
            if (table.Columns.Any(column => !columns.Contains(column.Name, StringComparer.OrdinalIgnoreCase))) {
                return false;
            }
        }
        IReadOnlyList<string> indexes = session.QueryAsList(
            "SELECT name FROM sqlite_master WHERE type = 'index';",
            static record => record.GetString(0));
        if (ReaderIndexes.Any(index => !indexes.Contains(index, StringComparer.OrdinalIgnoreCase))) {
            return false;
        }
        // An earlier version writes checkpoints without the key by which this one finds them.
        return session.ExecuteScalar(
            "SELECT 1 FROM evx_store_metadata WHERE singleton_id = 1 AND event_identity_version = 3 AND finding_schema_version = 2 " +
            "AND NOT EXISTS (SELECT 1 FROM evx_checkpoints WHERE identity_key = '');") is not (null or DBNull);
    }

    private static void ValidateSchemaVersion(object? version) {
        if (version == null || version == DBNull.Value ||
            Convert.ToInt32(version, CultureInfo.InvariantCulture) != SchemaVersion) {
            throw new InvalidDataException(
                $"Event store schema version '{version ?? "missing"}' is not supported by this EventViewerX build.");
        }
    }

    private void EnsureInitialized() {
        if (!_initialized) {
            Initialize();
        }
    }

    /// <summary>
    /// For everything that writes events or findings. Indexes that a store of an earlier version lacks are added here,
    /// because creating them takes time in a large store and a reader does not need them.
    /// </summary>
    private void EnsureWritable() {
        EnsureInitialized();
        lock (_initializationLock) {
            if (_hasWriterIndexes) {
                return;
            }
            using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
            using SQLiteSession session = sqlite.OpenSession(Path);
            session.ExecuteNonQuery(
                "CREATE INDEX IF NOT EXISTS ix_evx_events_record_id ON evx_events (record_id);" +
                "CREATE INDEX IF NOT EXISTS ix_evx_findings_end ON evx_findings (end_time_utc);");
            _hasWriterIndexes = true;
        }
    }

    /// <summary>For everything that needs what is already stored. A mistyped path must not look like an empty history.</summary>
    private void EnsureExisting() {
        if (!_initialized && !File.Exists(Path)) {
            throw new FileNotFoundException($"The event store '{Path}' does not exist.", Path);
        }
        if (_initialized) { return; }
        try {
            Initialize(create: false);
        } catch (Exception exception) when (exception is not InvalidDataException and not OperationCanceledException and not OutOfMemoryException) {
            string reason = exception.GetBaseException().Message;
            throw new InvalidDataException($"The event store '{Path}' can't be opened: {reason}", exception);
        }
    }

    private static JsonSerializerOptions CreateJsonOptions() {
        var options = new JsonSerializerOptions {
            PropertyNameCaseInsensitive = true
        };
        EventJson.AddStringEnumConverters(options);
        options.Converters.Add(new IPAddressJsonConverter());
        return options;
    }


    private void EnsureEventIdentitySchema(SQLiteSession session) {
        session.RunInTransaction(transaction => {
            // Acquire the database writer reservation before inspecting the legacy schema. Separate
            // EventStore instances and processes must not act on the same stale column snapshot.
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET schema_version = schema_version WHERE singleton_id = 1;");
            IReadOnlyList<string> metadataColumns = transaction.QueryAsList(
                "PRAGMA table_info(evx_store_metadata);",
                static record => record.GetString(1));
            if (!metadataColumns.Contains("event_identity_version", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery(
                    "ALTER TABLE evx_store_metadata ADD COLUMN event_identity_version INTEGER NOT NULL DEFAULT 1;");
            }
            IReadOnlyList<string> columns = transaction.QueryAsList(
                "PRAGMA table_info(evx_events);",
                static record => record.GetString(1));
            bool originalKeyMissing = !columns.Contains("original_event_key", StringComparer.OrdinalIgnoreCase);
            bool transportKindMissing = !columns.Contains("transport_kind", StringComparer.OrdinalIgnoreCase);
            if (originalKeyMissing) {
                transaction.ExecuteNonQuery(
                    "ALTER TABLE evx_events ADD COLUMN original_event_key TEXT NOT NULL DEFAULT ''; ");
            }
            if (transportKindMissing) {
                transaction.ExecuteNonQuery(
                    "ALTER TABLE evx_events ADD COLUMN transport_kind INTEGER NOT NULL DEFAULT 2;");
            }
            int identityVersion = Convert.ToInt32(
                transaction.ExecuteScalar(
                    "SELECT event_identity_version FROM evx_store_metadata WHERE singleton_id = 1;"),
                CultureInfo.InvariantCulture);
            if (identityVersion > 3) {
                throw new InvalidDataException(
                    $"Event identity schema version '{identityVersion}' is newer than this EventViewerX build supports.");
            }
            if (originalKeyMissing || transportKindMissing || identityVersion < 2) {
                MigrateEventIdentity(transaction);
                transaction.ExecuteNonQuery(
                    "UPDATE evx_store_metadata SET event_identity_version = 2 WHERE singleton_id = 1;");
            }
            if (!columns.Contains("observation_identity", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery(
                    "ALTER TABLE evx_events ADD COLUMN observation_identity TEXT NOT NULL DEFAULT ''; ");
            }
            if (!columns.Contains("received_time_utc", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN received_time_utc TEXT NULL;");
            }
            if (!columns.Contains("processed_time_utc", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN processed_time_utc TEXT NULL;");
            }
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET event_identity_version = 3 WHERE singleton_id = 1;");
        });
        session.ExecuteNonQuery(
            "CREATE INDEX IF NOT EXISTS ix_evx_events_original_transport " +
            "ON evx_events (original_event_key, transport_kind);");
    }

    private static void EnsureActivityMetadataSchema(SQLiteSession session) {
        session.RunInTransaction(transaction => {
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET schema_version = schema_version WHERE singleton_id = 1;");
            IReadOnlyList<string> columns = transaction.QueryAsList(
                "PRAGMA table_info(evx_events);",
                static record => record.GetString(1));
            if (!columns.Contains("activity_id", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN activity_id TEXT NULL;");
            }
            if (!columns.Contains("related_activity_id", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN related_activity_id TEXT NULL;");
            }
        });
    }

    private static void EnsureExecutionMetadataSchema(SQLiteSession session) {
        session.RunInTransaction(transaction => {
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET schema_version = schema_version WHERE singleton_id = 1;");
            IReadOnlyList<string> columns = transaction.QueryAsList(
                "PRAGMA table_info(evx_events);",
                static record => record.GetString(1));
            if (!columns.Contains("process_id", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN process_id INTEGER NULL;");
            }
            if (!columns.Contains("thread_id", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN thread_id INTEGER NULL;");
            }
        });
    }

    private static void EnsureAuditMetadataSchema(SQLiteSession session) {
        session.RunInTransaction(transaction => {
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET schema_version = schema_version WHERE singleton_id = 1;");
            IReadOnlyList<string> columns = transaction.QueryAsList(
                "PRAGMA table_info(evx_events);",
                static record => record.GetString(1));
            if (!columns.Contains("audit_succeeded", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery("ALTER TABLE evx_events ADD COLUMN audit_succeeded INTEGER NULL;");
            }
        });
    }

    private static void EnsureFindingSchema(SQLiteSession session) {
        session.RunInTransaction(transaction => {
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET schema_version = schema_version WHERE singleton_id = 1;");
            IReadOnlyList<string> columns = transaction.QueryAsList(
                "PRAGMA table_info(evx_store_metadata);",
                static record => record.GetString(1));
            if (!columns.Contains("finding_schema_version", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery(
                    "ALTER TABLE evx_store_metadata ADD COLUMN finding_schema_version INTEGER NOT NULL DEFAULT 0;");
            }
            int version = Convert.ToInt32(
                transaction.ExecuteScalar(
                    "SELECT finding_schema_version FROM evx_store_metadata WHERE singleton_id = 1;"),
                CultureInfo.InvariantCulture);
            if (version > 2) {
                throw new InvalidDataException(
                    $"Finding store schema version '{version}' is newer than this EventViewerX build supports.");
            }
            transaction.ExecuteNonQuery(FindingSchemaSql);
            IReadOnlyList<string> findingColumns = transaction.QueryAsList(
                "PRAGMA table_info(evx_findings);",
                static record => record.GetString(1));
            if (!findingColumns.Contains("coverage_json", StringComparer.OrdinalIgnoreCase)) {
                transaction.ExecuteNonQuery(
                    "ALTER TABLE evx_findings ADD COLUMN coverage_json TEXT NOT NULL DEFAULT ''; ");
            }
            transaction.ExecuteNonQuery(
                "UPDATE evx_store_metadata SET finding_schema_version = 2 WHERE singleton_id = 1;");
        });
    }

    private void MigrateEventIdentity(SQLiteSession session) {
        long lastRowId = 0;
        while (true) {
            IReadOnlyList<LegacyIdentityRow> rows = session.QueryAsList(
                @"SELECT rowid, definition_name, event_time_utc, event_id, record_id, provider,
                         source_log, container_log, source_computer, collector_computer,
                         activity_id, related_activity_id, values_json
                  FROM evx_events
                  WHERE rowid > $lastRowId
                  ORDER BY rowid
                  LIMIT $pageSize;",
                record => new LegacyIdentityRow(
                    record.GetInt64(0),
                    record.GetString(1),
                    record.GetString(2),
                    record.GetInt32(3),
                    record.IsDBNull(4) ? null : record.GetInt64(4),
                    record.GetString(5),
                    record.GetString(6),
                    record.GetString(7),
                    record.GetString(8),
                    record.GetString(9),
                    record.IsDBNull(10) ? null : record.GetString(10),
                    record.IsDBNull(11) ? null : record.GetString(11),
                    EventJson.Deserialize<Dictionary<string, JsonElement>>(record.GetString(12), JsonOptions) ??
                        new Dictionary<string, JsonElement>()),
                new Dictionary<string, object?> {
                    ["$lastRowId"] = lastRowId,
                    ["$pageSize"] = IdentityMigrationPageSize
                });
            if (rows.Count == 0) {
                break;
            }
            foreach (LegacyIdentityRow row in rows) {
                var candidate = new StoredIdentityCandidate(
                    row.TimeCreatedUtc,
                    row.EventId,
                    row.Provider,
                    row.SourceLog,
                    row.ContainerLog,
                    row.SourceComputer,
                    row.CollectorComputer,
                    row.ActivityId,
                    row.RelatedActivityId,
                    row.Values);
                string originalKey = CreateOriginalEventKey(candidate, row.DefinitionName, row.RecordId);
                EventTransportKind transport = GetTransportKind(
                    EventLogQuerySourceKind.Auto,
                    row.SourceLog,
                    row.ContainerLog);
                session.ExecuteNonQuery(
                    @"UPDATE evx_events
                      SET event_key = $newKey,
                          original_event_key = $originalKey,
                          transport_kind = $transportKind
                      WHERE rowid = $rowId;",
                    new Dictionary<string, object?> {
                        ["$newKey"] = CreateEventKey(candidate, row.DefinitionName, row.RecordId),
                        ["$originalKey"] = originalKey,
                        ["$transportKind"] = (int)transport,
                        ["$rowId"] = row.RowId
                    });
            }
            lastRowId = rows[rows.Count - 1].RowId;
        }
    }

    private sealed class IPAddressJsonConverter : JsonConverter<IPAddress> {
        public override IPAddress Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) {
            string? value = reader.GetString();
            if (string.IsNullOrWhiteSpace(value) || !IPAddress.TryParse(value, out IPAddress? address)) {
                throw new JsonException($"'{value}' is not a valid IP address.");
            }
            return address;
        }

        public override void Write(Utf8JsonWriter writer, IPAddress value, JsonSerializerOptions options) {
            writer.WriteStringValue(value.ToString());
        }
    }

    private const string SchemaSql = @"
CREATE TABLE IF NOT EXISTS evx_store_metadata (
    singleton_id INTEGER NOT NULL PRIMARY KEY CHECK (singleton_id = 1),
    schema_version INTEGER NOT NULL,
    event_identity_version INTEGER NOT NULL DEFAULT 3,
    created_utc TEXT NOT NULL
);
INSERT OR IGNORE INTO evx_store_metadata (singleton_id, schema_version, created_utc)
VALUES (1, 1, strftime('%Y-%m-%dT%H:%M:%fZ', 'now'));

CREATE TABLE IF NOT EXISTS evx_definitions (
    definition_name TEXT NOT NULL PRIMARY KEY COLLATE NOCASE,
    display_name TEXT NOT NULL,
    description TEXT NOT NULL,
    kind INTEGER NOT NULL,
    schema_hash TEXT NOT NULL,
    schema_json TEXT NOT NULL,
    updated_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS evx_events (
    event_key TEXT NOT NULL PRIMARY KEY,
    original_event_key TEXT NOT NULL,
    transport_kind INTEGER NOT NULL,
    observation_identity TEXT NOT NULL DEFAULT '',
    definition_name TEXT NOT NULL COLLATE NOCASE,
    event_time_utc TEXT NOT NULL,
    event_id INTEGER NOT NULL,
    record_id INTEGER NULL,
    provider TEXT NOT NULL,
    source_log TEXT NOT NULL,
    container_log TEXT NOT NULL,
    source_computer TEXT NOT NULL,
    collector_computer TEXT NOT NULL,
    level TEXT NOT NULL,
    level_value INTEGER NULL,
    activity_id TEXT NULL,
    related_activity_id TEXT NULL,
    process_id INTEGER NULL,
    thread_id INTEGER NULL,
    audit_succeeded INTEGER NULL,
    message TEXT NOT NULL,
    values_json TEXT NOT NULL,
    received_time_utc TEXT NULL,
    processed_time_utc TEXT NULL,
    inserted_utc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_evx_events_time ON evx_events (event_time_utc);
CREATE INDEX IF NOT EXISTS ix_evx_events_definition_time ON evx_events (definition_name, event_time_utc);
CREATE INDEX IF NOT EXISTS ix_evx_events_source_time ON evx_events (source_computer, source_log, event_time_utc);
CREATE INDEX IF NOT EXISTS ix_evx_events_source_nocase_time ON evx_events (
    source_computer COLLATE NOCASE,
    source_log COLLATE NOCASE,
    event_time_utc
);
CREATE INDEX IF NOT EXISTS ix_evx_events_provider_nocase_time ON evx_events (
    provider COLLATE NOCASE,
    event_time_utc
);
CREATE INDEX IF NOT EXISTS ix_evx_events_event_id_time ON evx_events (event_id, event_time_utc);

CREATE TABLE IF NOT EXISTS evx_checkpoints (
    consumer TEXT NOT NULL COLLATE NOCASE,
    computer TEXT NOT NULL COLLATE NOCASE,
    container TEXT NOT NULL COLLATE NOCASE,
    record_id INTEGER NULL,
    bookmark_xml TEXT NULL,
    updated_utc TEXT NOT NULL,
    PRIMARY KEY (consumer, computer, container)
);";

    private const string FindingSchemaSql = @"
CREATE TABLE IF NOT EXISTS evx_findings (
    finding_key TEXT NOT NULL PRIMARY KEY,
    rule_id TEXT NOT NULL COLLATE NOCASE,
    rule_version TEXT NOT NULL,
    pack_id TEXT NOT NULL COLLATE NOCASE,
    pack_version TEXT NOT NULL,
    source_kind TEXT NOT NULL COLLATE NOCASE,
    source_id TEXT NOT NULL COLLATE NOCASE,
    source_status TEXT NOT NULL,
    source_hash TEXT NOT NULL,
    content_license TEXT NOT NULL,
    title TEXT NOT NULL,
    severity INTEGER NOT NULL,
    confidence INTEGER NOT NULL,
    finding_status INTEGER NOT NULL,
    start_time_utc TEXT NOT NULL,
    end_time_utc TEXT NOT NULL,
    tags_json TEXT NOT NULL,
    false_positives_json TEXT NOT NULL,
    references_json TEXT NOT NULL,
    explanation TEXT NOT NULL,
    completeness_diagnostic TEXT NULL,
    coverage_json TEXT NOT NULL DEFAULT '',
    inserted_utc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS ix_evx_findings_start ON evx_findings (start_time_utc);
CREATE INDEX IF NOT EXISTS ix_evx_findings_rule_start ON evx_findings (rule_id, start_time_utc);
CREATE INDEX IF NOT EXISTS ix_evx_findings_pack_start ON evx_findings (pack_id, start_time_utc);
CREATE INDEX IF NOT EXISTS ix_evx_findings_status_severity_start
    ON evx_findings (finding_status, severity, start_time_utc);

CREATE TABLE IF NOT EXISTS evx_finding_evidence (
    finding_key TEXT NOT NULL,
    ordinal INTEGER NOT NULL,
    evidence_identity TEXT NOT NULL,
    type_name TEXT NOT NULL,
    event_id INTEGER NOT NULL,
    record_id INTEGER NULL,
    provider TEXT NOT NULL,
    source_log TEXT NOT NULL,
    container_log TEXT NOT NULL,
    source_computer TEXT NOT NULL,
    collector_computer TEXT NOT NULL,
    event_time_utc TEXT NOT NULL,
    received_time_utc TEXT NOT NULL,
    processed_time_utc TEXT NOT NULL,
    PRIMARY KEY (finding_key, ordinal),
    FOREIGN KEY (finding_key) REFERENCES evx_findings(finding_key) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_evx_finding_evidence_identity
    ON evx_finding_evidence (evidence_identity);

CREATE TABLE IF NOT EXISTS evx_finding_entities (
    finding_key TEXT NOT NULL,
    field_name TEXT NOT NULL COLLATE NOCASE,
    field_value TEXT NOT NULL COLLATE NOCASE,
    PRIMARY KEY (finding_key, field_name),
    FOREIGN KEY (finding_key) REFERENCES evx_findings(finding_key) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS ix_evx_finding_entities_field_value
    ON evx_finding_entities (field_name, field_value, finding_key);";

    // Taken from the statements that create them. The indexes that only a writer adds are not among them.
    private static readonly string[] ReaderIndexes = System.Text.RegularExpressions.Regex
        .Matches(SchemaSql + FindingSchemaSql, @"CREATE INDEX IF NOT EXISTS (\w+)")
        .Cast<System.Text.RegularExpressions.Match>()
        .Select(static match => match.Groups[1].Value)
        .Concat(new[] { "ix_evx_events_original_transport", "ix_evx_checkpoint_identity" })
        .ToArray();

    private sealed class LegacyIdentityRow {
        internal LegacyIdentityRow(
            long rowId,
            string definitionName,
            string timeCreatedUtc,
            int eventId,
            long? recordId,
            string provider,
            string sourceLog,
            string containerLog,
            string sourceComputer,
            string collectorComputer,
            string? activityId,
            string? relatedActivityId,
            IReadOnlyDictionary<string, JsonElement> values) {

            RowId = rowId;
            DefinitionName = definitionName;
            TimeCreatedUtc = timeCreatedUtc;
            EventId = eventId;
            RecordId = recordId;
            Provider = provider;
            SourceLog = sourceLog;
            ContainerLog = containerLog;
            SourceComputer = sourceComputer;
            CollectorComputer = collectorComputer;
            ActivityId = activityId;
            RelatedActivityId = relatedActivityId;
            Values = values;
        }

        internal long RowId { get; }
        internal string DefinitionName { get; }
        internal string TimeCreatedUtc { get; }
        internal int EventId { get; }
        internal long? RecordId { get; }
        internal string Provider { get; }
        internal string SourceLog { get; }
        internal string ContainerLog { get; }
        internal string SourceComputer { get; }
        internal string CollectorComputer { get; }
        internal string? ActivityId { get; }
        internal string? RelatedActivityId { get; }
        internal IReadOnlyDictionary<string, JsonElement> Values { get; }
    }
}

using System.Security.Cryptography;
using System.Diagnostics;
using DBAClientX;

namespace EventViewerX.Storage;

public sealed partial class EventStore {
    private static readonly TimeSpan MaintenanceLockTimeout = TimeSpan.FromSeconds(30);

    /// <summary>Runs SQLite integrity validation and reports supported schema and size evidence.</summary>
    public async Task<EventStoreIntegrityResult> CheckIntegrityAsync(
        CancellationToken cancellationToken = default) {

        long databaseBytes = GetDatabaseBytes(Path);
        if (!File.Exists(Path)) {
            return CreateUnhealthyIntegrityResult(
                "The EventStore database file does not exist.",
                databaseBytes);
        }
        if (databaseBytes == 0) {
            return CreateUnhealthyIntegrityResult(
                "The EventStore database file is empty.",
                databaseBytes);
        }

        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        try {
            IReadOnlyList<string> checks = await sqlite.QueryReadOnlyAsListAsync(
                Path,
                "PRAGMA integrity_check;",
                static record => record.GetString(0),
                cancellationToken: cancellationToken,
                busyTimeoutMs: 10000).ConfigureAwait(false);
            var diagnostics = checks
                .Where(static value => !string.Equals(value, "ok", StringComparison.OrdinalIgnoreCase))
                .ToList();
            IReadOnlyList<string> tables = await sqlite.QueryReadOnlyAsListAsync(
                Path,
                "SELECT name FROM sqlite_master WHERE type = 'table' AND name IN (" +
                "'evx_store_metadata', 'evx_definitions', 'evx_events', 'evx_checkpoints', " +
                "'evx_findings', 'evx_finding_evidence', 'evx_finding_entities');",
                static record => record.GetString(0),
                cancellationToken: cancellationToken,
                busyTimeoutMs: 10000).ConfigureAwait(false);
            var availableTables = new HashSet<string>(tables, StringComparer.OrdinalIgnoreCase);
            string[] requiredTables = StoreSchemaContracts
                .Select(static contract => contract.TableName)
                .ToArray();
            foreach (string requiredTable in requiredTables.Where(table => !availableTables.Contains(table))) {
                diagnostics.Add($"Required EventStore table '{requiredTable}' is missing.");
            }
            if (diagnostics.Count > 0) {
                return new EventStoreIntegrityResult(
                    false,
                    diagnostics,
                    0,
                    0,
                    0,
                    0,
                    0,
                    databaseBytes);
            }
            await ValidateStoreSchemaAsync(
                sqlite,
                diagnostics,
                cancellationToken).ConfigureAwait(false);
            if (diagnostics.Count > 0) {
                return new EventStoreIntegrityResult(
                    false,
                    diagnostics,
                    0,
                    0,
                    0,
                    0,
                    0,
                    databaseBytes);
            }

            IReadOnlyList<StoreVersionRow> versions = await sqlite.QueryReadOnlyAsListAsync(
                Path,
                "SELECT schema_version, event_identity_version, finding_schema_version FROM evx_store_metadata WHERE singleton_id = 1;",
                static record => new StoreVersionRow(record.GetInt32(0), record.GetInt32(1), record.GetInt32(2)),
                cancellationToken: cancellationToken,
                busyTimeoutMs: 10000).ConfigureAwait(false);
            if (versions.Count != 1) {
                diagnostics.Add(
                    $"EventStore metadata must contain exactly one singleton row; observed {versions.Count}.");
                return new EventStoreIntegrityResult(
                    false,
                    diagnostics,
                    0,
                    0,
                    0,
                    0,
                    0,
                    databaseBytes);
            }

            StoreVersionRow version = versions[0];
            if (version.SchemaVersion != SchemaVersion) {
                diagnostics.Add($"Unsupported base schema version {version.SchemaVersion}.");
            }
            if (version.EventIdentityVersion != 3) {
                diagnostics.Add($"Unsupported event identity version {version.EventIdentityVersion}.");
            }
            if (version.FindingSchemaVersion != 2) {
                diagnostics.Add($"Unsupported finding schema version {version.FindingSchemaVersion}.");
            }
            IReadOnlyList<StoredDefinitionSchema> definitions = await sqlite.QueryReadOnlyAsListAsync(
                Path,
                "SELECT definition_name, schema_hash, schema_json FROM evx_definitions;",
                static record => new StoredDefinitionSchema(record.GetString(0), record.GetString(1), record.GetString(2)),
                cancellationToken: cancellationToken,
                busyTimeoutMs: 10000).ConfigureAwait(false);
            foreach (StoredDefinitionSchema definition in definitions) {
                try {
                    _ = DeserializeStoredSchema(definition);
                } catch (InvalidDataException exception) {
                    // A read that does not name the types it wants fails on such a definition.
                    diagnostics.Add($"Stored definition '{definition.Name}' can't be read: {exception.Message}");
                }
            }
            long events = (await sqlite.QueryReadOnlyAsListAsync(
                Path,
                "SELECT COUNT(*) FROM evx_events;",
                static record => Convert.ToInt64(record.GetValue(0), CultureInfo.InvariantCulture),
                cancellationToken: cancellationToken,
                busyTimeoutMs: 10000).ConfigureAwait(false)).Single();
            long findings = (await sqlite.QueryReadOnlyAsListAsync(
                Path,
                "SELECT COUNT(*) FROM evx_findings;",
                static record => Convert.ToInt64(record.GetValue(0), CultureInfo.InvariantCulture),
                cancellationToken: cancellationToken,
                busyTimeoutMs: 10000).ConfigureAwait(false)).Single();
            return new EventStoreIntegrityResult(
                diagnostics.Count == 0,
                diagnostics,
                version.SchemaVersion,
                version.EventIdentityVersion,
                version.FindingSchemaVersion,
                events,
                findings,
                databaseBytes);
        } catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) {
            throw;
        } catch (Exception exception) when (exception is not OutOfMemoryException and not StackOverflowException) {
            return CreateUnhealthyIntegrityResult(
                $"The EventStore database could not be validated read-only: {exception.Message}",
                databaseBytes);
        }
    }

    /// <summary>Creates a transactionally consistent, integrity-checked SQLite backup with a checksum.</summary>
    public async Task<EventStoreBackupResult> BackupAsync(
        string destinationPath,
        bool overwrite = false,
        CancellationToken cancellationToken = default) {

        if (string.IsNullOrWhiteSpace(destinationPath)) {
            throw new ArgumentException("Backup destination cannot be empty.", nameof(destinationPath));
        }
        EventStoreIntegrityResult sourceIntegrity = await CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
        if (!sourceIntegrity.IsHealthy) {
            throw new InvalidDataException(
                "Source EventStore failed integrity validation: " + string.Join(" ", sourceIntegrity.Diagnostics));
        }
        string destination = System.IO.Path.GetFullPath(destinationPath);
        if (FileSystemPathIdentity.IsSameFile(destination, Path)) {
            throw new ArgumentException("Backup destination must differ from the live store.", nameof(destinationPath));
        }
        string? directory = System.IO.Path.GetDirectoryName(destination);
        if (!string.IsNullOrWhiteSpace(directory)) {
            Directory.CreateDirectory(directory!);
        }
        if (File.Exists(destination) && !overwrite) {
            throw new IOException($"Backup destination '{destination}' already exists.");
        }
        string pending = destination + ".pending-" + Guid.NewGuid().ToString("N");
        try {
            using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
            await using (SQLiteAsyncSession session = await sqlite
                    .OpenSessionAsync(Path, cancellationToken)
                    .ConfigureAwait(false)) {
                await session.ExecuteNonQueryAsync(
                    "VACUUM INTO $destination;",
                    new Dictionary<string, object?> { ["$destination"] = pending },
                    cancellationToken).ConfigureAwait(false);
            }
            EventStoreIntegrityResult integrity = await new EventStore(pending, _serialization)
                .CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
            if (!integrity.IsHealthy) {
                throw new InvalidDataException(
                    "Generated EventStore backup failed integrity validation: " + string.Join(" ", integrity.Diagnostics));
            }
            if (!overwrite) {
                File.Move(pending, destination);
            } else {
                ReplaceDatabaseWithoutSidecars(pending, destination);
            }
            return new EventStoreBackupResult(
                destination,
                GetDatabaseBytes(destination),
                ComputeSha256(destination),
                DateTime.UtcNow);
        } finally {
            if (File.Exists(pending)) {
                File.Delete(pending);
            }
        }
    }

    /// <summary>
    /// Replaces this store from an integrity-checked backup. Callers must stop active readers and writers first;
    /// the original database is restored automatically if post-replacement validation fails. A damaged store is renamed
    /// rather than deleted, and <see cref="EventStoreIntegrityResult.DamagedStorePath"/> names it.
    /// </summary>
    public async Task<EventStoreIntegrityResult> RestoreAsync(
        string backupPath,
        CancellationToken cancellationToken = default) {

        if (string.IsNullOrWhiteSpace(backupPath)) {
            throw new ArgumentException("Backup path cannot be empty.", nameof(backupPath));
        }
        string backup = System.IO.Path.GetFullPath(backupPath);
        if (!File.Exists(backup)) {
            throw new FileNotFoundException("EventStore backup was not found.", backup);
        }
        if (FileSystemPathIdentity.IsSameFile(backup, Path)) {
            throw new ArgumentException("Backup path must differ from the live store.", nameof(backupPath));
        }
        string? targetDirectory = System.IO.Path.GetDirectoryName(Path);
        if (!string.IsNullOrWhiteSpace(targetDirectory)) {
            Directory.CreateDirectory(targetDirectory!);
        }
        using FileStream maintenance = await AcquireMaintenanceLockAsync(cancellationToken).ConfigureAwait(false);
        string pending = Path + ".restore-pending-" + Guid.NewGuid().ToString("N");
        string recovery = Path + ".restore-recovery-" + Guid.NewGuid().ToString("N");
        // A damaged store can't be copied first, so it is moved out of the way instead.
        string? damaged = File.Exists(Path) && !(await CheckIntegrityAsync(cancellationToken).ConfigureAwait(false)).IsHealthy
            ? $"{Path}.damaged-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}"
            : null;
        bool liveStoreExisted = File.Exists(Path) && damaged == null;
        bool damagedMoved = false;
        bool mutationStarted = false;
        bool preserveRecovery = false;
        try {
            await CreateConsistentSnapshotAsync(
                backup,
                pending,
                cancellationToken).ConfigureAwait(false);
            EventStoreIntegrityResult backupIntegrity = await new EventStore(pending, _serialization)
                .CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
            if (!backupIntegrity.IsHealthy) {
                throw new InvalidDataException(
                    "EventStore backup failed integrity validation: " + string.Join(" ", backupIntegrity.Diagnostics));
            }
            if (liveStoreExisted) {
                await CreateConsistentSnapshotAsync(
                    Path,
                    recovery,
                    cancellationToken).ConfigureAwait(false);
                EventStoreIntegrityResult recoveryIntegrity = await new EventStore(recovery, _serialization)
                    .CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
                if (!recoveryIntegrity.IsHealthy) {
                    throw new InvalidDataException(
                        "Live EventStore recovery snapshot failed integrity validation: " +
                        string.Join(" ", recoveryIntegrity.Diagnostics));
                }
                cancellationToken.ThrowIfCancellationRequested();
                mutationStarted = true;
                DeleteSidecar(Path + "-wal");
                DeleteSidecar(Path + "-shm");
                FilePublication.Promote(pending, Path, overwrite: true);
            } else {
                cancellationToken.ThrowIfCancellationRequested();
                if (damaged != null) {
                    File.Move(Path, damaged);
                    damagedMoved = true;
                    MoveSidecars(Path, damaged);
                }
                // Set after the move: when it fails because another process created a store, that store must stay.
                File.Move(pending, Path);
                mutationStarted = true;
            }
            lock (_initializationLock) {
                _initialized = false;
                _hasWriterIndexes = false;
            }
            EventStoreIntegrityResult restored = await CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
            if (!restored.IsHealthy) {
                throw new InvalidDataException(
                    "Restored EventStore failed integrity validation: " + string.Join(" ", restored.Diagnostics));
            }
            restored.DamagedStorePath = damaged;
            return restored;
        } catch (Exception restoreError) {
            try {
                if (mutationStarted && liveStoreExisted) {
                    if (!File.Exists(recovery)) {
                        throw new FileNotFoundException(
                            "The validated recovery snapshot is missing; automatic rollback cannot proceed.",
                            recovery);
                    }
                    DeleteSidecar(Path + "-wal");
                    DeleteSidecar(Path + "-shm");
                    ReplaceFromRecoverySnapshot(recovery, Path);
                    EventStoreIntegrityResult rollbackIntegrity = await CheckIntegrityAsync(
                        CancellationToken.None).ConfigureAwait(false);
                    if (!rollbackIntegrity.IsHealthy) {
                        throw new InvalidDataException(
                            "Automatic rollback failed integrity validation: " +
                            string.Join(" ", rollbackIntegrity.Diagnostics));
                    }
                } else if (mutationStarted && !liveStoreExisted) {
                    DeleteSidecar(Path + "-wal");
                    DeleteSidecar(Path + "-shm");
                    DeleteSidecar(Path);
                }
                if (damagedMoved) {
                    File.Move(damaged!, Path);
                    MoveSidecars(damaged!, Path);
                }
            } catch (Exception rollbackError) {
                if (damagedMoved) {
                    throw new IOException(
                        $"EventStore restore failed, and the damaged store could not be moved back. It is at '{(File.Exists(damaged!) ? damaged : Path)}'.",
                        new AggregateException(restoreError, rollbackError));
                }
                preserveRecovery = true;
                string recoveryStatus = File.Exists(recovery)
                    ? $"The recovery snapshot is at '{recovery}'."
                    : $"The recovery snapshot is missing from '{recovery}'.";
                throw new IOException(
                    $"EventStore restore failed and automatic rollback also failed. {recoveryStatus} Stop readers and writers before recovering the live store.",
                    new AggregateException(restoreError, rollbackError));
            } finally {
                if (mutationStarted) {
                    lock (_initializationLock) {
                        _initialized = false;
                        _hasWriterIndexes = false;
                    }
                }
            }
            throw;
        } finally {
            if (!preserveRecovery) {
                foreach (string file in new[] { pending, recovery }) {
                    DeleteSidecar(file);
                    DeleteSidecar(file + "-wal");
                    DeleteSidecar(file + "-shm");
                }
            }
        }
    }

    /// <summary>Applies a recovery copy so the validated snapshot survives replacement failure.</summary>
    internal static void ReplaceFromRecoverySnapshot(string recovery, string destination) {
        string candidate = destination + ".restore-rollback-" + Guid.NewGuid().ToString("N");
        try {
            File.Copy(recovery, candidate);
            FilePublication.Promote(candidate, destination, overwrite: true);
        } finally {
            if (File.Exists(candidate)) {
                try {
                    File.Delete(candidate);
                } catch (IOException) {
                    // The validated recovery snapshot remains available for manual recovery.
                }
            }
        }
    }

    /// <summary>
    /// Creates a standalone SQLite snapshot that includes committed WAL state and can be moved without sidecars.
    /// </summary>
    internal static async Task CreateConsistentSnapshotAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken cancellationToken = default) {

        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        await sqlite.BackupDatabaseIncrementalAsync(
            sourcePath,
            destinationPath,
            cancellationToken: cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Applies explicit event and finding retention with optional SQLite compaction.</summary>
    public async Task<EventStoreRetentionResult> ApplyRetentionAsync(
        EventStoreRetentionPolicy policy,
        DateTime? nowUtc = null,
        CancellationToken cancellationToken = default) {

        if (policy == null) {
            throw new ArgumentNullException(nameof(policy));
        }
        EventStoreRetentionPolicy snapshot = policy.Snapshot();
        DateTime now = (nowUtc ?? DateTime.UtcNow).ToUniversalTime();
        long beforeBytes = GetDatabaseBytes(Path);
        int deletedEvents = snapshot.EventRetention.HasValue
            ? await PruneBeforeAsync(now - snapshot.EventRetention.Value, cancellationToken: cancellationToken)
                .ConfigureAwait(false)
            : 0;
        int deletedFindings = snapshot.FindingRetention.HasValue
            ? await PruneFindingsBeforeAsync(now - snapshot.FindingRetention.Value, cancellationToken)
                .ConfigureAwait(false)
            : 0;
        if (snapshot.VacuumAfterPrune && (deletedEvents > 0 || deletedFindings > 0)) {
            using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
            await using SQLiteAsyncSession session = await sqlite
                .OpenSessionAsync(Path, cancellationToken)
                .ConfigureAwait(false);
            await session.ExecuteNonQueryAsync("VACUUM;", cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
        return new EventStoreRetentionResult(
            deletedEvents,
            deletedFindings,
            beforeBytes,
            GetDatabaseBytes(Path),
            snapshot.VacuumAfterPrune && (deletedEvents > 0 || deletedFindings > 0),
            DateTime.UtcNow);
    }

    private async Task<int> PruneFindingsBeforeAsync(DateTime before, CancellationToken cancellationToken) {
        EnsureExisting();
        EnsureWritable();
        using var sqlite = new SQLite { BusyTimeoutMs = 10000 };
        await using SQLiteAsyncSession session = await sqlite
            .OpenSessionAsync(Path, cancellationToken)
            .ConfigureAwait(false);
        return await session.ExecuteNonQueryAsync(
            "DELETE FROM evx_findings WHERE end_time_utc < $before;",
            new Dictionary<string, object?> {
                ["$before"] = before.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture)
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task<FileStream> AcquireMaintenanceLockAsync(CancellationToken cancellationToken) {
        string lockPath = Path + ".maintenance.lock";
        Stopwatch stopwatch = Stopwatch.StartNew();
        while (true) {
            cancellationToken.ThrowIfCancellationRequested();
            try {
                return new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            } catch (IOException) when (stopwatch.Elapsed < MaintenanceLockTimeout) {
                await Task.Delay(100, cancellationToken).ConfigureAwait(false);
            }
        }
    }

    private static long GetDatabaseBytes(string path) => File.Exists(path) ? new FileInfo(path).Length : 0;

    private static EventStoreIntegrityResult CreateUnhealthyIntegrityResult(
        string diagnostic,
        long databaseBytes) => new(
            false,
            new[] { diagnostic },
            0,
            0,
            0,
            0,
            0,
            databaseBytes);

    private static string ComputeSha256(string path) {
        using SHA256 sha256 = SHA256.Create();
        using FileStream stream = File.OpenRead(path);
        return BitConverter.ToString(sha256.ComputeHash(stream)).Replace("-", string.Empty);
    }

    private static void ReplaceDatabaseWithoutSidecars(string source, string destination) {
        string quarantineSuffix = ".replace-quarantine-" + Guid.NewGuid().ToString("N");
        var quarantined = new List<(string Original, string Quarantine)>();
        bool published = false;
        try {
            foreach (string sidecar in new[] { destination + "-wal", destination + "-shm" }) {
                if (!File.Exists(sidecar)) {
                    continue;
                }
                string quarantine = sidecar + quarantineSuffix;
                File.Move(sidecar, quarantine);
                quarantined.Add((sidecar, quarantine));
            }
            FilePublication.Promote(source, destination, overwrite: true);
            published = true;
        } finally {
            foreach ((string original, string quarantine) in quarantined) {
                if (!published && !File.Exists(original) && File.Exists(quarantine)) {
                    File.Move(quarantine, original);
                } else {
                    DeleteSidecar(quarantine);
                }
            }
        }
    }

    private static void MoveSidecars(string from, string to) {
        foreach (string suffix in new[] { "-wal", "-shm" }) {
            if (File.Exists(from + suffix)) { File.Move(from + suffix, to + suffix); }
        }
    }

    private static void DeleteSidecar(string path) {
        if (File.Exists(path)) {
            File.Delete(path);
        }
    }

    private sealed class StoreVersionRow {
        internal StoreVersionRow(int schemaVersion, int eventIdentityVersion, int findingSchemaVersion) {
            SchemaVersion = schemaVersion;
            EventIdentityVersion = eventIdentityVersion;
            FindingSchemaVersion = findingSchemaVersion;
        }

        internal int SchemaVersion { get; }
        internal int EventIdentityVersion { get; }
        internal int FindingSchemaVersion { get; }
    }
}

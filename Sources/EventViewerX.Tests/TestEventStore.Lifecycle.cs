using EventViewerX.Storage;
using EventViewerX.Reporting;
using DBAClientX;
using Xunit;

namespace EventViewerX.Tests;

public sealed partial class TestEventStore {
    [Fact]
    public async Task ReadingAStoreThatDoesNotExistCreatesNoFile() {
        string path = CreateStorePath();
        try {
            await Assert.ThrowsAsync<FileNotFoundException>(() => new EventStore(path).ReadReportAsync(new EventStoreQuery()));
            Assert.False(File.Exists(path));
        } finally { DeleteStore(path); }
    }

    [Fact]
    public async Task ReadingAnUnrelatedFileLeavesItUntouched() {
        string path = CreateStorePath();
        try {
            new SQLite().ExecuteNonQuery(path, "CREATE TABLE customers (name TEXT); INSERT INTO customers VALUES ('alice');");
            byte[] before = File.ReadAllBytes(path);
            await Assert.ThrowsAsync<InvalidDataException>(() => new EventStore(path).ReadReportAsync(new EventStoreQuery()));
            Assert.Equal(before, File.ReadAllBytes(path));
        } finally { DeleteStore(path); }
    }

    [Fact]
    public async Task RestoreReplacesADamagedStoreAndKeepsTheDamagedFile() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        string? damaged = null;
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc), 1, "alice")));
            await store.BackupAsync(backup);
            DeleteStore(path);
            byte[] rubbish = System.Text.Encoding.ASCII.GetBytes(new string('x', 8192));
            File.WriteAllBytes(path, rubbish);

            EventStoreIntegrityResult restored = await new EventStore(path).RestoreAsync(backup);

            damaged = restored.DamagedStorePath;
            Assert.True(restored.IsHealthy);
            Assert.Equal(rubbish, File.ReadAllBytes(damaged!));
            Assert.Single((await new EventStore(path).ReadReportAsync(new EventStoreQuery { Oldest = true })).Rows);
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
            if (damaged != null) { DeleteStore(damaged); }
        }
    }

    [Fact]
    public async Task BackupAndRestoreAcceptStoresFromBeforeTheLaterColumns() {
        string path = CreateStorePath();
        string copy = CreateStorePath();
        string backup = CreateStorePath();
        string target = CreateStorePath();
        try {
            var source = new EventStore(path);
            await source.WriteAsync(CreateReport((new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc), 1, "alice")));
            await source.BackupAsync(backup);
            var sqlite = new SQLite();
            sqlite.ExecuteNonQuery(backup, "DROP INDEX ix_evx_checkpoint_identity; ALTER TABLE evx_checkpoints DROP COLUMN identity_key; ALTER TABLE evx_checkpoints DROP COLUMN boundary_identity; ALTER TABLE evx_events DROP COLUMN audit_succeeded;");
            await new EventStore(backup).BackupAsync(copy);
            var restored = new EventStore(target);
            Assert.True((await restored.RestoreAsync(copy)).IsHealthy);
            Assert.Single((await restored.ReadReportAsync(new EventStoreQuery { Oldest = true })).Rows);
            using SQLiteSession verification = sqlite.OpenSession(target);
            Assert.Equal(1L, Convert.ToInt64(verification.ExecuteScalar("SELECT COUNT(*) FROM pragma_table_info('evx_checkpoints') WHERE name = 'identity_key';")));
            Assert.Equal(1L, Convert.ToInt64(verification.ExecuteScalar("SELECT COUNT(*) FROM pragma_table_info('evx_checkpoints') WHERE name = 'boundary_identity';")));
            Assert.Equal(1L, Convert.ToInt64(verification.ExecuteScalar("SELECT COUNT(*) FROM pragma_table_info('evx_events') WHERE name = 'audit_succeeded';")));
        } finally { DeleteStore(path); DeleteStore(copy); DeleteStore(backup); DeleteStore(target); }
    }

    [Fact]
    public async Task IntegrityValidationRejectsMissingEmptyAndUnrelatedFilesWithoutMutatingThem() {
        string missing = CreateStorePath();
        string empty = CreateStorePath();
        string unrelated = CreateStorePath();
        try {
            File.WriteAllBytes(empty, Array.Empty<byte>());
            new SQLite().ExecuteNonQuery(unrelated, "CREATE TABLE unrelated (value INTEGER NOT NULL);");
            long unrelatedBytes = new FileInfo(unrelated).Length;

            EventStoreIntegrityResult missingResult = await new EventStore(missing).CheckIntegrityAsync();
            EventStoreIntegrityResult emptyResult = await new EventStore(empty).CheckIntegrityAsync();
            EventStoreIntegrityResult unrelatedResult = await new EventStore(unrelated).CheckIntegrityAsync();

            Assert.False(missingResult.IsHealthy);
            Assert.False(File.Exists(missing));
            Assert.False(emptyResult.IsHealthy);
            Assert.Equal(0, new FileInfo(empty).Length);
            Assert.False(unrelatedResult.IsHealthy);
            Assert.Contains(unrelatedResult.Diagnostics, static diagnostic =>
                diagnostic.Contains("evx_store_metadata", StringComparison.Ordinal));
            Assert.Equal(unrelatedBytes, new FileInfo(unrelated).Length);
        } finally {
            DeleteStore(missing);
            DeleteStore(empty);
            DeleteStore(unrelated);
        }
    }

    [Fact]
    public async Task BackupRejectsMissingAndUnrelatedSourcesWithoutInitializingThem() {
        string missing = CreateStorePath();
        string unrelated = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var sqlite = new SQLite();
            sqlite.ExecuteNonQuery(unrelated, "CREATE TABLE unrelated (value INTEGER NOT NULL);");

            await Assert.ThrowsAsync<InvalidDataException>(() =>
                new EventStore(missing).BackupAsync(backup, overwrite: true));
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                new EventStore(unrelated).BackupAsync(backup, overwrite: true));

            Assert.False(File.Exists(missing));
            Assert.False(File.Exists(backup));
            using SQLiteSession verification = sqlite.OpenSession(unrelated);
            Assert.Equal(0L, Convert.ToInt64(verification.ExecuteScalar(
                "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name LIKE 'evx_%';")));
        } finally {
            DeleteStore(missing);
            DeleteStore(unrelated);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task RestoreCreatesANestedTargetDirectoryForANewStore() {
        string sourcePath = CreateStorePath();
        string root = Path.Combine(Path.GetTempPath(), $"eventviewerx-restore-{Guid.NewGuid():N}");
        string backup = Path.Combine(root, "source-backup.db");
        string target = Path.Combine(root, "nested", "restored.db");
        try {
            var source = new EventStore(sourcePath);
            await source.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "alice")));
            await source.BackupAsync(backup);

            EventStoreIntegrityResult restored = await new EventStore(target).RestoreAsync(backup);

            Assert.True(restored.IsHealthy);
            Assert.True(File.Exists(target));
            Assert.Equal(1, restored.EventCount);
        } finally {
            DeleteStore(sourcePath);
            if (Directory.Exists(root)) {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public async Task RestoreRejectsAnEmptyBackupWithoutReplacingLiveHistory() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "alice")));
            File.WriteAllBytes(backup, Array.Empty<byte>());

            await Assert.ThrowsAsync<InvalidDataException>(() => store.RestoreAsync(backup));
            EventReport report = await store.ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.Single(report.Rows);
            Assert.Equal("alice", report.Rows[0].Values["User"]);
            Assert.Equal(0, new FileInfo(backup).Length);
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task IntegrityValidationRejectsMissingColumnsAndPrimaryKeyConstraintsReadOnly() {
        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            store.Initialize();
            var sqlite = new SQLite();
            sqlite.ExecuteNonQuery(path, @"
DROP TABLE evx_checkpoints;
CREATE TABLE evx_checkpoints (
    consumer TEXT NOT NULL,
    computer TEXT NOT NULL,
    container TEXT NOT NULL,
    record_id INTEGER NULL,
    bookmark_xml TEXT NULL
);");

            EventStoreIntegrityResult integrity = await store.CheckIntegrityAsync();
            using SQLiteSession verification = sqlite.OpenSession(path);
            IReadOnlyList<string> columns = verification.QueryAsList(
                "PRAGMA table_info(evx_checkpoints);",
                static record => record.GetString(1));

            Assert.False(integrity.IsHealthy);
            Assert.Contains(integrity.Diagnostics, static diagnostic =>
                diagnostic.Contains("updated_utc", StringComparison.Ordinal));
            Assert.Contains(integrity.Diagnostics, static diagnostic =>
                diagnostic.Contains("primary-key contract", StringComparison.Ordinal));
            Assert.DoesNotContain("updated_utc", columns);
        } finally {
            DeleteStore(path);
        }
    }

    [Fact]
    public async Task RestoreRejectsBackupMissingSecondaryTablesWithoutReplacingLiveHistory() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "alice")));
            var incompleteBackup = new EventStore(backup);
            incompleteBackup.Initialize();
            new SQLite().ExecuteNonQuery(backup, "DROP TABLE evx_finding_entities;");

            InvalidDataException exception = await Assert.ThrowsAsync<InvalidDataException>(
                () => store.RestoreAsync(backup));
            EventReport report = await store.ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.Contains("evx_finding_entities", exception.Message, StringComparison.Ordinal);
            Assert.Single(report.Rows);
            Assert.Equal("alice", report.Rows[0].Values["User"]);
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task BackupIsIntegrityCheckedAndRestoreReplacesLaterState() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "alice")));

            EventStoreBackupResult artifact = await store.BackupAsync(backup);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 5, 0, DateTimeKind.Utc),
                2,
                "bob")));
            EventStoreIntegrityResult beforeRestore = await store.CheckIntegrityAsync();
            EventStoreIntegrityResult restored = await store.RestoreAsync(backup);
            EventReport report = await store.ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.True(beforeRestore.IsHealthy);
            Assert.Equal(2, beforeRestore.EventCount);
            Assert.Equal(64, artifact.Sha256.Length);
            Assert.True(artifact.Bytes > 0);
            Assert.True(restored.IsHealthy);
            Assert.Equal(1, restored.EventCount);
            Assert.Single(report.Rows);
            Assert.Equal("alice", report.Rows[0].Values["User"]);
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task OverwrittenBackupDoesNotRetainDestinationWalSidecars() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var source = new EventStore(path);
            await source.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "source")));
            var destination = new EventStore(backup);
            await destination.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 9, 0, 0, DateTimeKind.Utc),
                99,
                "stale")));
            File.WriteAllBytes(backup + "-wal", new byte[] { 1, 2, 3, 4 });
            File.WriteAllBytes(backup + "-shm", new byte[] { 5, 6, 7, 8 });

            await source.BackupAsync(backup, overwrite: true);
            EventStoreIntegrityResult integrity = await new EventStore(backup).CheckIntegrityAsync();
            EventReport report = await new EventStore(backup).ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.True(integrity.IsHealthy);
            Assert.Equal("source", Assert.Single(report.Rows).Values["User"]);
            Assert.False(File.Exists(backup + "-wal"));
            Assert.False(File.Exists(backup + "-shm"));
            Assert.Empty(Directory.GetFiles(
                Path.GetDirectoryName(backup)!,
                Path.GetFileName(backup) + "-*.replace-quarantine-*"));
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task ConcurrentNonOverwriteBackupsPublishExactlyOneDestination() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "source")));

            Task<EventStoreBackupResult>[] attempts = Enumerable.Range(0, 2)
                .Select(_ => store.BackupAsync(backup, overwrite: false))
                .ToArray();
            try {
                await Task.WhenAll(attempts);
            } catch (IOException) {
                // Exactly one atomic no-replace publication must lose the destination race.
            }

            Task<EventStoreBackupResult> completed = Assert.Single(
                attempts,
                static attempt => attempt.Status == TaskStatus.RanToCompletion);
            Task<EventStoreBackupResult> failed = Assert.Single(
                attempts,
                static attempt => attempt.IsFaulted &&
                attempt.Exception!.GetBaseException() is IOException);
            Assert.True(completed.IsCompletedSuccessfully);
            Assert.True(failed.IsFaulted);
            Assert.True((await new EventStore(backup).CheckIntegrityAsync()).IsHealthy);
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task ARestoreThatCannotPlaceTheStoreDeletesNothingAtTheTarget() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            await new EventStore(backup).WriteAsync(CreateReport((new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc), 1, "main")));
            // Something takes the name after the check for an existing store. A folder does that without a race.
            Directory.CreateDirectory(path);
            File.WriteAllText(path + "-wal", "of another process");

            await Assert.ThrowsAnyAsync<IOException>(() => new EventStore(path).RestoreAsync(backup));

            Assert.Equal("of another process", File.ReadAllText(path + "-wal"));
        } finally {
            if (Directory.Exists(path)) { Directory.Delete(path); }
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task RestoreSnapshotsCommittedWalChangesIntoTheReplacementDatabase() {
        string path = CreateStorePath();
        string backup = CreateStorePath();
        try {
            var targetStore = new EventStore(path);
            await targetStore.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 9, 0, 0, DateTimeKind.Utc),
                99,
                "target-only")));
            var backupStore = new EventStore(backup);
            await backupStore.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "main")));

            var sqlite = new SQLite();
            using SQLiteSession pinnedReader = sqlite.OpenSession(backup);
            pinnedReader.ExecuteNonQuery("PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;");
            pinnedReader.ExecuteNonQuery("BEGIN;");
            Assert.Equal(1L, Convert.ToInt64(
                pinnedReader.ExecuteScalar("SELECT COUNT(*) FROM evx_events;"),
                System.Globalization.CultureInfo.InvariantCulture));
            await backupStore.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 5, 0, DateTimeKind.Utc),
                2,
                "wal")));

            Assert.True(File.Exists(backup + "-wal"));
            EventStoreIntegrityResult restored = await targetStore.RestoreAsync(backup);
            EventReport report = await targetStore.ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.True(restored.IsHealthy);
            Assert.Equal(2, restored.EventCount);
            Assert.Equal(new[] { "main", "wal" }, report.Rows.Select(static row => row.Values["User"]));
        } finally {
            DeleteStore(path);
            DeleteStore(backup);
        }
    }

    [Fact]
    public async Task RecoverySnapshotIncludesCommittedLiveWalChangesWithoutSidecars() {
        string path = CreateStorePath();
        string recovery = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "main")));

            var sqlite = new SQLite();
            using SQLiteSession pinnedReader = sqlite.OpenSession(path);
            pinnedReader.ExecuteNonQuery("PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;");
            pinnedReader.ExecuteNonQuery("BEGIN;");
            Assert.Equal(1L, Convert.ToInt64(
                pinnedReader.ExecuteScalar("SELECT COUNT(*) FROM evx_events;"),
                System.Globalization.CultureInfo.InvariantCulture));
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 5, 0, DateTimeKind.Utc),
                2,
                "wal")));

            Assert.True(File.Exists(path + "-wal"));
            await EventStore.CreateConsistentSnapshotAsync(path, recovery);
            EventStoreIntegrityResult integrity = await new EventStore(recovery).CheckIntegrityAsync();
            EventReport report = await new EventStore(recovery).ReadReportAsync(new EventStoreQuery { Oldest = true });

            Assert.True(integrity.IsHealthy);
            Assert.Equal(2, integrity.EventCount);
            Assert.Equal(new[] { "main", "wal" }, report.Rows.Select(static row => row.Values["User"]));
            Assert.False(File.Exists(recovery + "-wal"));
            Assert.False(File.Exists(recovery + "-shm"));
        } finally {
            DeleteStore(path);
            DeleteStore(recovery);
        }
    }

    [Fact]
    public async Task FailedRecoveryReplacementLeavesValidatedSnapshotAvailableForRetry() {
        string source = CreateStorePath();
        string recovery = CreateStorePath();
        string destination = CreateStorePath();
        try {
            var store = new EventStore(source);
            await store.WriteAsync(CreateReport((
                new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc),
                1,
                "recoverable")));
            await EventStore.CreateConsistentSnapshotAsync(source, recovery);
            Directory.CreateDirectory(destination);

            Assert.ThrowsAny<IOException>(() => EventStore.ReplaceFromRecoverySnapshot(recovery, destination));
            Assert.True((await new EventStore(recovery).CheckIntegrityAsync()).IsHealthy);

            Directory.Delete(destination);
            EventStore.ReplaceFromRecoverySnapshot(recovery, destination);
            Assert.True(File.Exists(recovery));
            Assert.Equal("recoverable", Assert.Single((await new EventStore(destination)
                .ReadReportAsync(new EventStoreQuery())).Rows).Values["User"]);
        } finally {
            DeleteStore(source);
            DeleteStore(recovery);
            if (Directory.Exists(destination)) {
                Directory.Delete(destination);
            } else {
                DeleteStore(destination);
            }
        }
    }

    [Fact]
    public async Task RetentionPrunesEventsAndFindingsIndependentlyAndReportsCompaction() {
        string path = CreateStorePath();
        try {
            var store = new EventStore(path);
            await store.WriteAsync(CreateReport(
                (new DateTime(2026, 8, 28, 10, 0, 0, DateTimeKind.Utc), 1, "alice"),
                (new DateTime(2026, 8, 28, 10, 5, 0, DateTimeKind.Utc), 2, "bob")));
            await store.WriteFindingsAsync(new[] {
                CreateDetectionFinding("EVX-RETENTION-OLD", "alice", minute: 0),
                CreateDetectionFinding("EVX-RETENTION-NEW", "bob", minute: 5)
            });

            EventStoreRetentionResult result = await store.ApplyRetentionAsync(
                new EventStoreRetentionPolicy {
                    EventRetention = TimeSpan.FromMinutes(3),
                    FindingRetention = TimeSpan.FromMinutes(3),
                    VacuumAfterPrune = true
                },
                new DateTime(2026, 8, 28, 10, 6, 0, DateTimeKind.Utc));
            EventStoreIntegrityResult integrity = await store.CheckIntegrityAsync();

            Assert.Equal(1, result.DeletedEvents);
            Assert.Equal(1, result.DeletedFindings);
            Assert.True(result.Vacuumed);
            Assert.True(integrity.IsHealthy);
            Assert.Equal(1, integrity.EventCount);
            Assert.Equal(1, integrity.FindingCount);
        } finally {
            DeleteStore(path);
        }
    }
}

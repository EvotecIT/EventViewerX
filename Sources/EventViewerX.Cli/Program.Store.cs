using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> StoreAsync(CliArguments options, CancellationToken token) {
        if (options.Subcommand == "integrity") {
            EventStoreIntegrityResult result = await new EventStore(options.Require("path"))
                .CheckIntegrityAsync(token).ConfigureAwait(false);
            WriteJson(result);
            return result.IsHealthy ? 0 : 2;
        }
        if (options.Subcommand == "backup") {
            EventStoreBackupResult result = await new EventStore(options.Require("path"))
                .BackupAsync(options.Require("output"), options.Has("force"), token)
                .ConfigureAwait(false);
            return WriteJson(result);
        }
        if (options.Subcommand == "restore") {
            EventStoreIntegrityResult result = await new EventStore(options.Require("path"))
                .RestoreAsync(options.Require("backup"), token)
                .ConfigureAwait(false);
            return WriteJson(result);
        }
        if (options.Subcommand == "retention") {
            TimeSpan? eventRetention = options.GetDuration("events-for");
            TimeSpan? findingRetention = options.GetDuration("findings-for");
            EventStoreRetentionResult result = await new EventStore(options.Require("path"))
                .ApplyRetentionAsync(new EventStoreRetentionPolicy {
                    EventRetention = eventRetention,
                    FindingRetention = findingRetention,
                    VacuumAfterPrune = options.Has("vacuum")
                }, cancellationToken: token).ConfigureAwait(false);
            return WriteJson(result);
        }
        if (options.Subcommand == "checkpoints") {
            IReadOnlyList<EventStoreCheckpoint> saved = await new EventStore(options.Require("path"))
                .GetCheckpointsAsync(token).ConfigureAwait(false);
            return WriteJson(saved.Select(static checkpoint => new {
                checkpoint.Consumer,
                checkpoint.Computer,
                Log = GetCheckpointLog(checkpoint),
                checkpoint.Container,
                checkpoint.RecordId,
                checkpoint.UpdatedAtUtc
            }));
        }
        if (options.Subcommand == "reset-checkpoint") {
            return await ResetCheckpointsAsync(options, token).ConfigureAwait(false);
        }
        DateTime before = options.GetTime("before")!.Value;
        int deleted = await new EventStore(options.Require("path"))
            .PruneBeforeAsync(before, NullWhenEmpty(options.GetMany("definition-name")), token)
            .ConfigureAwait(false);
        return WriteJson(new { Deleted = deleted, Before = before.ToUniversalTime() });
    }

    private static async Task<int> ResetCheckpointsAsync(CliArguments options, CancellationToken token) {
        var store = new EventStore(options.Require("path"));
        string consumer = options.Require("consumer").Trim();
        string computer = NormalizeCheckpointComputer(options.Require("computer"));
        string container = options.Require("container").Trim();
        int removed = 0;
        foreach (EventStoreCheckpoint saved in await store.GetCheckpointsAsync(token).ConfigureAwait(false)) {
            if (Same(saved.Consumer, consumer) && Same(NormalizeCheckpointComputer(saved.Computer), computer) &&
                (Same(saved.Container, container) || Same(GetCheckpointLog(saved), container)) &&
                await store.DeleteCheckpointAsync(saved.Consumer, saved.Computer, saved.Container, token).ConfigureAwait(false)) {
                removed++;
            }
        }
        WriteJson(new { Removed = removed > 0, Count = removed });
        if (removed == 0) {
            Console.Error.WriteLine("No saved position matches. 'evx store checkpoints' lists them.");
            return 1;
        }
        return 0;

        static bool Same(string first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>watch and forward add a hash of the filter to the name of the log.</summary>
    private static string GetCheckpointLog(EventStoreCheckpoint checkpoint) {
        int separator = checkpoint.Container.LastIndexOf('|');
        return separator < 0 ? checkpoint.Container : checkpoint.Container[..separator];
    }

    private static EventStoreQuery CreateStoreQuery(CliArguments options) {
        EventType[] types = ParseTypes(options.GetMany("type"));
        EventMonitoringPresetDefinition? preset = ParsePreset(options.Get("preset"));
        if (preset != null) {
            if (types.Length > 0 || options.Get("definition") != null || options.GetMany("definition-name").Length > 0) {
                throw new ArgumentException("--preset is mutually exclusive with --type, --definition, and --definition-name.");
            }
            types = preset.Types.ToArray();
        }
        EventDefinition? definition = options.Get("definition") is string definitionPath
            ? EventDefinition.Load(definitionPath)
            : null;
        EventStoreQuery query = preset == null
            ? new EventStoreQuery()
            : EventStoreQuery.ForPreset(preset.Preset);
        EventPredicate? predicate = CombinePredicates(query.Predicate, ParsePredicate(options.Get("where")));
        if (predicate != null) {
            predicate = definition != null
                ? EventPredicateBuilder.ForDefinition(definition).Normalize(predicate)
                : types.Length > 0
                    ? EventStoreQuery.IsEnrichedGroupPolicySelection(types)
                        ? EventReportSectionSchema.FromGroupPolicyAudit().CreatePredicateBuilder().Normalize(predicate)
                        : EventPredicateBuilder.ForTypes(types).Normalize(predicate)
                    : predicate;
        }
        query.Types = types.Length == 0 ? null : types;
        query.DefinitionNames = definition == null
            ? NullWhenEmpty(options.GetMany("definition-name"))
            : new[] { definition.Name };
        query.DefinitionSchemas = definition == null
            ? null
            : new[] { EventReportSectionSchema.FromDefinition(definition) };
        query.StartTime = options.GetStart();
        query.EndTime = options.GetTime("end");
        query.EventIds = ParseInts(options.GetMany("event-id"));
        query.RecordIds = ParseLongs(options.GetMany("record-id"));
        query.SourceComputers = NullWhenEmpty(options.GetMany("source"));
        query.SourceLogs = NullWhenEmpty(options.GetMany("log"));
        query.Providers = NullWhenEmpty(options.GetMany("provider"));
        query.Predicate = predicate;
        query.MaxEvents = options.GetLong("max");
        query.MaxCandidates = options.GetLong("max-candidates", 100000);
        query.Oldest = options.Has("oldest");
        return query;
    }

    private static async Task WriteStoreIfRequestedAsync(
        EventReport report,
        CliArguments options,
        CancellationToken cancellationToken = default) {
        cancellationToken.ThrowIfCancellationRequested();
        if (options.Get("write-store") is not string path) {
            return;
        }
        if (options.GetEnum("read-mode", EventReadMode.StructuredDataAndMessage) is EventReadMode.Metadata or EventReadMode.Message) {
            Console.Error.WriteLine("Warning: The events were read without their fields, so the store keeps them without fields too, and storing the same events again with fields adds them twice. Leave out --read-mode.");
        }
        EventStoreWriteResult result = await new EventStore(path).WriteAsync(report, cancellationToken: cancellationToken).ConfigureAwait(false);
        Console.Error.WriteLine(
            $"Stored {result.Inserted} new rows; skipped {result.Duplicates} duplicates in {Path.GetFullPath(path)}.");
    }
}

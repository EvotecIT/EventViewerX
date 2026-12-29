using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static async Task<int> StoreAsync(CliArguments options) {
        if (options.Subcommand == "integrity") {
            EventStoreIntegrityResult result = await new EventStore(options.Require("path"))
                .CheckIntegrityAsync().ConfigureAwait(false);
            WriteJson(result);
            return result.IsHealthy ? 0 : 2;
        }
        if (options.Subcommand == "backup") {
            EventStoreBackupResult result = await new EventStore(options.Require("path"))
                .BackupAsync(options.Require("output"), options.Has("force"))
                .ConfigureAwait(false);
            return WriteJson(result);
        }
        if (options.Subcommand == "restore") {
            EventStoreIntegrityResult result = await new EventStore(options.Require("path"))
                .RestoreAsync(options.Require("backup"))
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
                }).ConfigureAwait(false);
            return WriteJson(result);
        }
        if (options.Subcommand == "reset-checkpoint") {
            bool removed = await new EventStore(options.Require("path"))
                .DeleteCheckpointAsync(
                    options.Require("consumer"),
                    NormalizeCheckpointComputer(options.Require("computer")),
                    options.Require("container"))
                .ConfigureAwait(false);
            return WriteJson(new { Removed = removed });
        }
        DateTime before = options.GetTime("before")!.Value;
        int deleted = await new EventStore(options.Require("path"))
            .PruneBeforeAsync(before, NullWhenEmpty(options.GetMany("definition-name")))
            .ConfigureAwait(false);
        return WriteJson(new { Deleted = deleted, Before = before.ToUniversalTime() });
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
        EventStoreWriteResult result = await new EventStore(path).WriteAsync(report, cancellationToken: cancellationToken).ConfigureAwait(false);
        Console.Error.WriteLine(
            $"Stored {result.Inserted} new rows; skipped {result.Duplicates} duplicates in {Path.GetFullPath(path)}.");
    }
}

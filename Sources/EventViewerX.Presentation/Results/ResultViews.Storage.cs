using EventViewerX.Reporting;
using EventViewerX.Storage;

namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddStorage() {
        Add(static () => new ResultView<EventStoreIntegrityResult>("Event store").AsList()
            .Verdict("Result", static x => ResultState.Of(x.IsHealthy, "Healthy", "Damaged"))
            .Counting(static x => new ResultProblem[] { new(ResultTone.Bad, x.Diagnostics.Count, "problem") })
            .Number("Events", x => x.EventCount)
            .Number("Findings", x => x.FindingCount)
            .Size("Size", static x => x.DatabaseBytes)
            .Detail("Schema", static x => x.SchemaVersion)
            .Because(static x => x.Diagnostics));
        Add(static () => new ResultView<EventStoreBackupResult>("Store backup").AsList()
            .Text("Path", x => x.Path, wide: true)
            .Size("Size", static x => x.Bytes)
            .Time("Created", static x => x.CreatedAtUtc)
            .Detail("SHA-256", static x => x.Sha256));
        Add(static () => new ResultView<EventStoreRetentionResult>("Store cleanup").AsList()
            .Number("Deleted events", x => x.DeletedEvents)
            .Number("Deleted findings", x => x.DeletedFindings)
            .Size("Size before", static x => x.BytesBefore)
            .Size("Size after", static x => x.BytesAfter)
            .Text("File", static x => x.Vacuumed ? "compacted" : "not compacted, the space is used again")
            .Time("Finished", static x => x.CompletedAtUtc));
        Add(static () => new ResultView<EventStoreAggregationPlan>("Query plan").AsList()
            .Detail("Runs in", static x => x.ExecutionMode == EventAggregationExecutionMode.SqlitePushdown ? "the database" : "memory, after reading the events")
            .Detail("Reason", static x => x.Reason));
        Add(static () => new ResultView<EventEmailPackage>("Email").AsList()
            .Text("Subject", x => x.Subject, wide: true)
            .Size("Size", static x => x.EstimatedSizeBytes)
            .Size("HTML", static x => System.Text.Encoding.UTF8.GetByteCount(x.Html))
            .Size("Plain text", static x => System.Text.Encoding.UTF8.GetByteCount(x.PlainText))
            .Number("Images", static x => x.InlineResources.Count)
            .Number("Attachments", static x => x.Attachments.Count));
    }
}

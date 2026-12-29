using System.Globalization;
using EventViewerX.Forwarding;

namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddQueries() {
        // The console has a view of its own for the next five; these describe the redirected output.
        Add(static () => new ResultView<EventReportRow>("Stored event").Long()
            .Time("Time", static x => x.TimeCreated)
            .Text("Id", static x => EventViewText.Number(x.EventId), width: 6)
            .Text("Level", static x => EventViewText.LevelName(x), width: 11)
            .Computer(static x => EventViewText.ShortName(x.SourceComputer))
            .Text("Message", static x => EventConsoleViews.Description(x), wide: true));
        Add(static () => new ResultView<EventTypeDefinition>("Event type").AsList()
            .Text("Name", x => x.Name)
            .Text("Shows", x => x.DisplayName, wide: true)
            .Text("About", x => x.Description, wide: true)
            .Text("Not available", x => x.UnavailableReason, wide: true)
            .Text("Logs", static x => Logs(x.Sources).Distinct())
            .Text("Event IDs", static x => ResultText.Names(x.Sources.SelectMany(static source => source.EventIds).Cast<object?>(), 20))
            .Text("Fields", static x => ResultText.Names(EventPredicateBuilder.ForType(x.Type).Fields.Select(static field => field.Name), 60), wide: true));
        Add(static () => new ResultView<EventDefinition>("Event type").AsList()
            .Text("Name", x => x.Name)
            .Text("Shows", x => x.DisplayName, wide: true)
            .Text("About", x => x.Description, wide: true)
            .Text("Logs", static x => x.Sources.Select(static source => source.LogName).Distinct())
            .Text("Event IDs", static x => ResultText.Names(x.Sources.SelectMany(static source => source.EventIds).Cast<object?>(), 20))
            .Text("Fields", static x => ResultText.Names(EventPredicateBuilder.ForDefinition(x).Fields.Select(static field => field.Name), 60), wide: true));
        Add(static () => new ResultView<EventAggregationResult>("Measures").AsList()
            .Number("Events", x => x.InputRows)
            .Verdict("Result", static x => x.IsComplete ? ResultState.Good("Complete") : ResultState.Warning("Incomplete"))
            .Text("Groups", static x => x.Definition.GroupBy.Select(EventViewColumns.Heading))
            .Section("Rows", static x => x.Rows, "No events found.")
            .Because(static x => new[] { x.Diagnostic }, "Incomplete because"));
        Add(static () => new ResultView<EventAggregationRow>("Measure")
            .Text("Period", x => x.BucketLabel)
            .Text("Group", static x => Pairs(x.Group), wide: true)
            .Text("Measures", static x => Pairs(x.Measures)));
        Add(static () => new ResultView<KerberosRc4ImpactReport>("Kerberos RC4").AsList()
            .Verdict("Result", static x => !x.SelectedWindowComplete ? ResultState.Warning("Incomplete") : x.Groups.Count > 0 ? ResultState.Warning("RC4 in use") : ResultState.Quiet("No RC4 events found"))
            .Number("Events", x => x.EventsObserved)
            .Section("Accounts and services", static x => x.Groups, "No RC4 events found.")
            .Text("Coverage", x => x.CoverageStatement, wide: true)
            .Because(static x => new[] { x.CompletenessDiagnostic }, "Incomplete because"));
        Add(static () => new ResultView<KerberosRc4ImpactGroup>("Account")
            .Text("Account", x => x.AccountName)
            .Text("Service", x => x.ServiceName)
            .Text("Impact", static x => x.Impact)
            .Text("Issue", static x => x.Issue)
            .Number("Events", x => x.EventCount)
            .Time("Latest", static x => x.LatestEventUtc)
            .Text("Domain controller", x => x.DomainController));

        Add(static () => new ResultView<EventQueryExplanation>("Query plan").AsList()
            .Verdict("Result", static x => x.PredicatePlan == null
                    ? x.ManagedStages.Count > 0 ? new ResultState("Partly filtered after reading", ResultTone.Plain) : ResultState.Good("Filtered by Windows")
                : x.IsFullyNative ? ResultState.Good("Checked by Windows") : x.HasNativeFilter ? new ResultState("Part of the condition is checked after reading", ResultTone.Plain) : ResultState.Warning("The condition is checked after reading"))
            .Text("Order", static x => x.Oldest ? "oldest first" : "newest first")
            .Text("Limit", static x => x.ResultLimit > 0 ? DisplayCount(x.ResultLimit, "event") : "none")
            .Text("Filtered here", x => x.ManagedStages, wide: true)
            .Detail("Read at most", static x => NotZero(x.CandidateLimit))
            .Detail("At once", static x => DisplayCount(x.MaxConcurrency, "log"))
            .Detail("On error", static x => x.ContinueOnError ? "continue with the other logs" : "stop")
            .Section("Sources", static x => x.Sources, "No sources.")
            .Section("Steps", static x => x.Steps));
        Add(static () => new ResultView<EventQuerySourceExplanation>("Source")
            .Text("Source", x => x.Source)
            .Text("Computer", static x => x.SourceKind == EventLogQuerySourceKind.File ? null : x.MachineName ?? "this computer")
            .Text("Filter", static x => XPath(x.NativeFilter), wide: true)
            .Text("Reads", static x => x.ReadMode));
        Add(static () => new ResultView<EventPredicatePlanStep>("Step")
            .Text("Where", static x => x.Stage)
            .Text("Condition", x => x.Expression, wide: true)
            .Text("Reason", x => x.Reason, wide: true));
        Add(static () => new ResultView<EventQueryExecutionInfo>("Query").AsList()
            .Verdict("Result", static x => x.Canceled ? ResultState.Warning("Canceled") : x.SourceFailures > 0 ? ResultState.Bad("Some logs failed") : x.Completed ? ResultState.Good("Complete") : ResultState.Quiet("Stopped early"))
            .Number("Returned", x => x.EventsEmitted)
            .Number("Read", x => x.NativeEventsRead)
            .Number("Left out", x => x.ManagedRejections)
            .Number("Failed logs", static x => NotZero(x.SourceFailures))
            .Detail("Took", static x => x.Duration)
            .Detail("Most in memory", static x => x.PeakBufferedEvents));
        Add(static () => new ResultView<EventExportResult>("Export").AsList()
            .Text("Path", x => x.Path, wide: true)
            .Text("Format", static x => x.Format)
            .Number("Events", x => x.EventCount)
            .Size("Size", static x => x.Bytes)
            .Detail("SHA-256", static x => x.Sha256));
        Add(static () => new ResultView<EventForwardStatistics>("Forwarding").AsList()
            .Text("Target", x => x.Target, wide: true)
            .Verdict("Result", static x => ResultState.Of(x.IsComplete, "All delivered", "Not all delivered"))
            .Number("Accepted", x => x.Accepted)
            .Number("Delivered", x => x.Delivered)
            .Number("Rejected", static x => NotZero(x.Rejected))
            .Number("Shortened", static x => NotZero(x.Reduced))
            .Number("Retries", static x => NotZero(x.Retries))
            .Size("Sent", static x => x.Bytes));
        Add(static () => new ResultView<EventOccurrenceResult>("Distinct events").AsList()
            .Verdict("Result", static x => x.IsComplete ? ResultState.Good("Complete") : ResultState.Warning("Incomplete"))
            .Number("Read", x => x.ObservationsEvaluated)
            .Number("Distinct", static x => x.Groups.Count)
            .Section("Events", static x => x.Groups, "No events found.")
            .Because(static x => new[] { x.Diagnostic }, "Incomplete because"));
        Add(static () => new ResultView<EventOccurrenceGroup>("Distinct event")
            .Time("Time", static x => x.Representative.TimeCreated)
            .Text("Id", static x => EventViewText.Number(x.Representative.EventId))
            .Number("Seen", x => x.ObservationCount)
            .Text("Event", static x => EventConsoleViews.Description(x.Representative), wide: true)
            .Text("Computers", x => x.SourceComputers)
            .Detail("Same because", static x => x.MatchReason));
        Add(static () => new ResultView<EventCheckpointSnapshot>("Checkpoint").AsList()
            .Text("Path", x => x.CheckpointPath, wide: true)
            .Section("Positions", static x => x.Checkpoints.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)
                .Select(static item => new CheckpointPosition(item.Key, item.Value.RecordId)), "Reading starts from the beginning."));
        Add(static () => new ResultView<CheckpointPosition>("Position")
            .Text("Key", static x => x.Key, wide: true)
            .Text("Last record", static x => x.RecordId is long record ? EventViewText.Number(record) : "none"));
    }

    /// <summary>The conditions of a query list. The rest repeats the source.</summary>
    private static string XPath(string filter) {
        if (!filter.StartsWith("<QueryList", StringComparison.Ordinal)) { return filter; }
        try {
            return string.Join(" | ", System.Xml.Linq.XElement.Parse(filter).Descendants("Select").Select(static select => select.Value.Trim()).Distinct());
        } catch (System.Xml.XmlException) {
            return filter;
        }
    }

    private static string DisplayCount(long count, string noun) => count.ToString("N0", CultureInfo.CurrentCulture) + " " + noun + (count == 1 ? string.Empty : "s");

    private static string Pairs(IReadOnlyDictionary<string, object?> values) =>
        string.Join(", ", values.Select(static item => EventViewColumns.Heading(item.Key) + " " + ((item.Value is int or long ? EventViewText.Number(Convert.ToInt64(item.Value, CultureInfo.InvariantCulture)) : ResultText.Value(item.Value)) is { Length: > 0 } text ? text : "(none)")));

    private sealed class CheckpointPosition {
        internal CheckpointPosition(string key, long? recordId) {
            Key = key;
            RecordId = recordId;
        }

        internal string Key { get; }
        internal long? RecordId { get; }
    }
}

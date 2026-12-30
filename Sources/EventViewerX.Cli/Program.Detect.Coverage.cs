
namespace EventViewerX.Cli;

internal static partial class Program {
    /// <summary>Finds the logs to read on each computer, with the filter for each of them.</summary>
    private static (string Target, string Log, EventFilter Filter)[] ResolveDetectionLogs(
        string[] logNames, string[] targets, bool isCollector, EventFilter filter, Action<string, Exception> failed) {

        if (isCollector && (HasPattern(logNames) || HasPattern(filter.ProviderNames ?? []))) {
            throw new ArgumentException("--collector needs full names in --log and --provider, because forwarded events come from other computers.");
        }
        var sources = new List<(string, string, EventFilter)>();
        foreach (string target in targets.Length == 0 ? [string.Empty] : targets) {
            try {
                (string[] logs, string[]? providers) = EventLogCatalog.ResolveNames(
                    logNames, filter.ProviderNames, target, credential: null, EventLogAuthentication.Default, CancellationToken.None);
                EventFilter targetFilter = filter.Clone();
                targetFilter.ProviderNames = providers;
                sources.AddRange(logs.Distinct(StringComparer.OrdinalIgnoreCase).Select(log => (target, log, targetFilter)));
            } catch (Exception exception) when (targets.Length > 1 && exception is not OperationCanceledException) {
                // The other computers can still have these logs.
                failed(target, exception);
            }
        }
        return sources.ToArray();
    }

    private static EventDetectionCoverage CreateDetectionCoverage(
        IReadOnlyList<EventType> selectedTypes,
        IReadOnlyList<string> logNames,
        IReadOnlyCollection<string> readLogs,
        IReadOnlyCollection<string> readProviders,
        IReadOnlyList<string> paths,
        EventDetectionInput input,
        EventDetectionPlan plan,
        CliArguments options,
        IReadOnlyList<string> sourceFailures) {

        string[] requestedTargets = options.GetMany("collector").Concat(options.GetMany("machine"))
            .Where(static value => !string.IsNullOrWhiteSpace(value))
            .ToArray();
        if (requestedTargets.Length == 0) {
            requestedTargets = paths.Count > 0 ? paths.ToArray() : new[] { Environment.MachineName };
        }
        EventType[] expectedTypes = plan.RequiredEventTypes.ToArray();
        EventSourceDefinition[] selectedSources = selectedTypes.Count > 0
            ? EventTypeCatalog.GetSources(selectedTypes).ToArray()
            : Array.Empty<EventSourceDefinition>();
        string[] expectedChannels = GetRequiredChannels(plan);
        IReadOnlyList<string> successfulChannels = selectedTypes.Count > 0
            ? selectedSources.Select(static source => source.LogName).ToArray()
            : logNames.Count > 0
                // Patterns name no log, so the logs that were read count for them, also those without a matching event.
                ? logNames.Where(static name => !HasPattern([name])).Concat(readLogs).Concat(input.SourceLogs).Distinct(StringComparer.OrdinalIgnoreCase).ToArray()
                : input.SourceLogs;
        string[] expectedProviders = plan.Rules.SelectMany(static rule => rule.Providers
                .Concat(rule.Steps.SelectMany(static step => step.Providers)))
            .Concat(EventTypeCatalog.GetSources(expectedTypes)
                .SelectMany(static source => source.ProviderNames))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        string[] requestedProviders = options.GetMany("provider").Concat(readProviders).ToArray();
        IReadOnlyList<string> successfulProviders = expectedProviders.Length == 0
            ? input.ProviderNames
            : requestedProviders.Length == 0
                ? expectedProviders
                : expectedProviders.Where(provider => requestedProviders.Contains(
                    provider,
                    StringComparer.OrdinalIgnoreCase)).ToArray();
        int[] expectedEventIds = GetRequiredEventIds(plan);
        int[] requestedEventIds = ParseInts(options.GetMany("event-id")) ?? Array.Empty<int>();
        int[] successfulEventIds = selectedTypes.Count > 0
            ? selectedSources.SelectMany(static source => source.EventIds).Distinct().ToArray()
            : requestedEventIds.Length == 0
                ? expectedEventIds
                : expectedEventIds.Where(requestedEventIds.Contains).ToArray();
        // A type without an event was still checked when everything that could hold one was read.
        EventType[] successfulTypes = selectedTypes.Count > 0
            ? EventTypeCatalog.Expand(selectedTypes).Where(expectedTypes.Contains).ToArray()
            : expectedTypes.Where(type => input.TypeNames.Contains(type.ToString(), StringComparer.OrdinalIgnoreCase)
                || EventTypeCatalog.GetSources(new[] { type }).All(source =>
                    successfulChannels.Contains(source.LogName, StringComparer.OrdinalIgnoreCase)
                    && source.EventIds.All(successfulEventIds.Contains)
                    // A provider filter leaves out events of a type that names no provider, so only an event proves it was read.
                    && (source.ProviderNames.Count > 0 || requestedProviders.Length == 0)
                    && source.ProviderNames.All(provider => successfulProviders.Contains(provider, StringComparer.OrdinalIgnoreCase)))).ToArray();
        return EventDetectionCoverage.Create(
            expectedTargets: requestedTargets,
            observedTargets: requestedTargets,
            expectedChannels: expectedChannels,
            observedChannels: successfulChannels,
            expectedProviders: expectedProviders,
            observedProviders: successfulProviders,
            expectedEventIds: expectedEventIds,
            observedEventIds: successfulEventIds,
            expectedEventTypes: expectedTypes,
            observedEventTypes: successfulTypes,
            failures: sourceFailures);
    }

    // An empty result reads every event. One rule without an event ID needs that, whatever the others name.
    private static int[] GetEventIdQueryScope(EventDetectionPlan plan) =>
        plan.Rules.Any(static rule =>
            rule.EventIds.Count == 0 &&
            rule.EventTypes.Count == 0 &&
            (rule.Steps.Count == 0 || rule.Steps.Any(static step =>
                step.EventIds.Count == 0 && step.EventTypes.Count == 0)))
            ? Array.Empty<int>()
            : GetRequiredEventIds(plan);

    private static int[] GetRequiredEventIds(EventDetectionPlan plan) {
        EventType[] eventTypes = plan.RequiredEventTypes.ToArray();
        return plan.Rules.SelectMany(static rule => rule.EventIds
                .Concat(rule.Steps.SelectMany(static step => step.EventIds)))
            .Concat(EventTypeCatalog.GetSources(eventTypes).SelectMany(static source => source.EventIds))
            .Distinct()
            .ToArray();
    }

    private static string[] GetRequiredChannels(EventDetectionPlan plan) =>
        plan.Rules.SelectMany(static rule => rule.Channels
                .Concat(rule.Steps.SelectMany(static step => step.Channels)))
            .Concat(EventTypeCatalog.GetSources(plan.RequiredEventTypes)
                .Select(static source => source.LogName))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

    private static string[] CreateTypedSourceFailures(EventTypeQueryExecutionInfo execution) {
        var failures = new List<string>();
        if (execution.ResultLimitReached) {
            failures.Add(
                $"The typed source result limit was reached after {execution.EventsEmitted} observations; later matching events were not evaluated.");
        }
        if (execution.ScanLimitReached) {
            failures.Add(
                $"The typed source candidate scan limit of {execution.MaxEventsScanned} was reached after {execution.EventsScanned} candidates; detection coverage is incomplete.");
        }
        failures.AddRange(execution.TargetFailures.Select(static failure =>
            $"Typed source '{failure.LogName}' on '{failure.MachineName}' failed with {failure.Kind}: {failure.Message}"));
        return failures.ToArray();
    }
}

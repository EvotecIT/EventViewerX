using System.Collections;
using System.Net;

namespace PSEventViewer;

public sealed partial class CmdletGetEVXEvent {
    private void ConfigureBatch(EventLogBatchQuery batch) {
        batch.MaxEvents = GetNativeCandidateLimit();
        batch.MaxConcurrency = DisableParallel.IsPresent
            ? 1
            : MaxConcurrency;
        batch.ContinueOnError = ReportsUnreadableLogs;
        batch.FailureHandler = failure => WriteError(EventReadError.ForSource(failure.Exception, "EVXEventQuerySourceFailed", failure.Source, failure.MachineName));
    }

    /// <summary>
    /// A log that nobody named, but that a pattern or a provider brought in, must not keep the others from being read.
    /// Neither must one of several logs, computers or files, also when the pipeline gives the files one by one.
    /// </summary>
    private bool ReportsUnreadableLogs => ContinueOnError.IsPresent || _findsLogs || _readsSeveralFiles || (MachineName?.Count ?? 0) > 1 ||
        ParameterSetName == "Provider" || (ParameterSetName == "Channel" && (LogName.Length > 1 || ContainsWildcard(LogName)));

    private Action<EventLogQueryFailure>? FileFailureHandler => ContinueOnError.IsPresent || _readsSeveralFiles
        ? failure => WriteError(EventReadError.ForSource(failure.Exception, "EVXEventQuerySourceFailed", failure.Source, failure.MachineName))
        : null;

    private bool _findsLogs;
    private bool _readsSeveralFiles;
    private int _requestedFiles;
    private readonly HashSet<string> _missingFiles = new(FileSystemPathIdentity.Comparer);

    private EventFilter CreateCommandFilter() {
        EventFilter? nativeFilter = ResolveNativeFilter();
        if (nativeFilter != null) {
            string[] conflicting = new[] {
                    nameof(EventId),
                    nameof(EventRecordId),
                    ParameterSetName == "Provider" || ProviderName == null ? null : nameof(ProviderName),
                    nameof(Keywords),
                    nameof(Level),
                    nameof(StartTime),
                    nameof(EndTime),
                    nameof(TimePeriod),
                    nameof(UserId),
                    nameof(NamedDataFilter),
                    nameof(NamedDataExcludeFilter)
                }
                .Where(name => name != null && MyInvocation.BoundParameters.ContainsKey(name))
                .Select(static name => name!)
                .ToArray();
            if (conflicting.Length > 0) {
                throw new PSArgumentException(
                    "Filter cannot be combined with individual filter parameters: " +
                    string.Join(", ", conflicting) + ".");
            }
            if (ParameterSetName == "Provider" &&
                (nativeFilter.ProviderNames?.Count ?? 0) > 0) {
                throw new PSArgumentException(
                    "ProviderName already defines the provider source in the Provider parameter set; Filter.ProviderNames must be empty.");
            }
            return nativeFilter;
        }
        (DateTime? resolvedStart, DateTime? resolvedEnd) =
            EventTimeRange.Resolve(StartTime, EndTime, TimePeriod);
        return new EventFilter {
            EventIds = EventId,
            RecordIds = EventRecordId,
            // With FilterXPath, the names select the logs and the planner adds them to the expression.
            ProviderNames = ParameterSetName == "Provider" && FilterXPath != null ? null : ProviderName,
            Levels = Level?.Select(static value => (byte)value).ToArray(),
            Keywords = Keywords,
            StartTime = resolvedStart,
            EndTime = resolvedEnd,
            UserIds = UserId,
            NamedData = ConvertNamedData(NamedDataFilter),
            ExcludedNamedData = ConvertNamedData(NamedDataExcludeFilter)
        };
    }

    private EventFilter? ResolveNativeFilter() {
        object? value = PowerShellEventInput.Unwrap(Filter);
        if (value == null) {
            return null;
        }
        return value as EventFilter ?? throw new PSArgumentException(
            "Native Channel, Path, and Provider queries require an EventFilter from New-EVXFilter without Type or Definition.",
            nameof(Filter));
    }

    private EventFilter CopyFilterWithCheckpoint(
        EventFilter source,
        string? machineName,
        string sourceName,
        bool sourceIsFile = false) {

        long? checkpointMinimum = GetCheckpointLowerBound(
            machineName,
            sourceName,
            sourceIsFile);
        return source.WithMinimumRecordIdExclusive(
            checkpointMinimum);
    }

    private static EventFilter WithProviders(
        EventFilter source,
        IReadOnlyList<string> providerNames) {

        EventFilter copy = source.Clone();
        copy.ProviderNames = providerNames.ToArray();
        return copy;
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>>?
        ConvertNamedData(Hashtable? table) {

        if (table == null || table.Count == 0) {
            return null;
        }
        var converted = new Dictionary<string, IReadOnlyList<string>>(
            StringComparer.Ordinal);
        foreach (DictionaryEntry entry in table) {
            string key = ConvertNamedDataValue(entry.Key);
            if (key.Length == 0) {
                throw new PSArgumentException(
                    "Named-data filter keys cannot be empty.");
            }
            IEnumerable values =
                entry.Value is string || entry.Value is not IEnumerable enumerable
                    ? new[] { entry.Value }
                    : enumerable;
            converted[key] = values
                .Cast<object?>()
                .Select(static value => ConvertNamedDataValue(value))
                .ToArray();
        }
        return converted;
    }

    private static string ConvertNamedDataValue(object? value) {
        if (value is PSObject psObject) {
            value = psObject.BaseObject;
        }
        return EventFilterValueConverter.ToInvariantString(value);
    }

    private static string[] NormalizeRequiredValues(
        IEnumerable<string> values,
        string parameterName,
        StringComparer? comparer = null) {

        string[] normalized = values
            .Select(static value => value?.Trim() ?? string.Empty)
            .Where(static value => value.Length > 0)
            .Distinct(comparer ?? StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (normalized.Length == 0) {
            throw new PSArgumentException(
                $"Parameter '{parameterName}' requires at least one non-empty value.");
        }
        return normalized;
    }

    private IReadOnlyList<string> ExpandFilePaths(IEnumerable<string> values, string parameterName) {
        string[] files = PowerShellEventFiles.Expand(SessionState, values, parameterName);
        _readsSeveralFiles = files.Length > 1 || MyInvocation.ExpectingInput;
        _requestedFiles = files.Length;
        string[] missing = files.Where(static file => !File.Exists(file) && !Directory.Exists(file)).ToArray();
        // When nothing is left to read, the reader reports the missing file itself.
        if (missing.Length == 0 || missing.Length == files.Length) { return files; }
        foreach (string file in missing.Where(_missingFiles.Add)) {
            WriteError(EventReadError.ForSource(new FileNotFoundException($"Event log file '{file}' was not found.", file), "EVXEventQuerySourceFailed", file, null));
        }
        return files.Except(missing).ToArray();
    }

    private IReadOnlyList<string> ExpandChannelPatterns(
        IReadOnlyList<string> values,
        string? machineName) {

        if (!values.Any(WildcardPattern.ContainsWildcardCharacters)) {
            return values;
        }
        var query = new EventLogCatalogQuery {
            MachineName = machineName,
            Credential = Credential?.GetNetworkCredential(),
            Authentication = Authentication,
            ConnectionTimeoutMilliseconds =
                EffectiveRemoteConnectionTimeoutMilliseconds,
            Culture = MessageCulture
        };
        IReadOnlyList<string> channels =
            EventLogCatalog.GetChannelNames(
                query,
                values,
                includeAnalyticDebug: Force.IsPresent,
                cancellationToken: CancelToken);
        if (channels.Count == 0) {
            throw new ItemNotFoundException(
                $"No event channels match pattern(s) '{string.Join(", ", values)}' on '{machineName ?? Environment.MachineName}'.");
        }
        return EventLogCatalog.WithMissingNames(channels, values);
    }

    private void ValidateRawXPathCombination(
        string? rawXPath,
        EventFilter filter) {

        if (string.IsNullOrWhiteSpace(rawXPath)) {
            return;
        }
        if (filter.HasAny) {
            throw new PSArgumentException(
                "FilterXPath cannot be combined with EventId, EventRecordId, ProviderName, Keywords, Level, StartTime, EndTime, TimePeriod, UserId, or named-data filters.");
        }
        if (UsesCheckpoint) {
            throw new PSArgumentException(
                "FilterXPath cannot be combined with RecordIdFile because an opaque XPath cannot be safely rewritten. Use BookmarkXml or include the record boundary in FilterXPath.");
        }
    }

    private void ValidateRemoteCredentialTargets(
        IReadOnlyList<string?> machines) {

        if (Credential == null) {
            return;
        }
        if (machines.Any(static machine =>
                EventLogTarget.IsLocalMachine(machine))) {
            throw new PSArgumentException(
                "Credential can only be used when every MachineName is remote.");
        }
    }

    private void ValidateBookmarkFanOut(int sourceCount) {
        if (string.IsNullOrWhiteSpace(BookmarkXml)) {
            if (MyInvocation.BoundParameters.ContainsKey(
                    nameof(BookmarkOffset)) ||
                IgnoreStaleBookmark) {
                throw new PSArgumentException(
                    "BookmarkOffset and IgnoreStaleBookmark require BookmarkXml.");
            }
            return;
        }
        if (UsesCheckpoint) {
            throw new PSArgumentException(
                "BookmarkXml and RecordIdFile are separate resume models and cannot be combined.");
        }
        if (sourceCount != 1) {
            throw new PSArgumentException(
                "BookmarkXml can target exactly one independent query source.");
        }
    }

    private EventLogBatchQuery ConsolidateAndValidateBookmarkFanOut(
        EventLogBatchQuery batch) {

        EventLogBatchQuery consolidated =
            EventLogBatchConsolidator.Consolidate(batch);
        int sourceCount = checked(
            consolidated.ChannelQueries.Count +
            consolidated.FileQueries.Count +
            consolidated.StructuredQueries.Sum(
                static query =>
                    query.GetIndependentSourceCount()));
        ValidateBookmarkFanOut(sourceCount);
        return consolidated;
    }

    private long GetNativeCandidateLimit() {
        if (MaxEventsScanned > 0) {
            return MaxEventsScanned;
        }
        return HasManagedPostReadFilter ? 0 : MaxEvents;
    }
}

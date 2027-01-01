using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using EventViewerX.Native;

namespace PSEventViewer;

public sealed partial class CmdletGetEVXEvent {
    /// <summary>
    /// Initializes logging and loads persisted checkpoint state.
    /// </summary>
    protected override Task BeginProcessingAsync() {
        _eventsOutput = 0;
        _hasProviderNameArgument = MyInvocation.BoundParameters.ContainsKey(nameof(ProviderName));
        if (PortableEvtx.IsPresent && !string.IsNullOrWhiteSpace(PortableEvtxExecutable)) {
            throw new PSArgumentException(
                "PortableEvtx and PortableEvtxExecutable are mutually exclusive. Select one portable EVTX engine.");
        }
        if (PortableEvtx.IsPresent || !string.IsNullOrWhiteSpace(PortableEvtxExecutable)) {
            // Files from the pipeline are not known yet.
            if (!MyInvocation.ExpectingInput) { RequirePortablePath(); }
            _resolvedSavedEventReader = string.IsNullOrWhiteSpace(PortableEvtxExecutable)
                ? _portableSavedEventReader
                : new EvtxDumpSavedEventReader(PortableEvtxExecutable!);
            if (MessageRegex != null && MessageFile == null) {
                WriteWarning("The portable reader has no message texts, so -MessageRegex finds only events that carry their own text. Add -MessageFile, or leave out the portable reader on Windows.");
            }
        }
        // Initialize the logger to be able to see verbose, warning, debug, error, progress, and information messages.
        var internalLogger = new InternalLogger(false);
        var internalLoggerPowerShell = new InternalLoggerPowerShell(internalLogger, this.WriteVerbose, this.WriteWarning, this.WriteDebug, this.WriteError, this.WriteProgress, this.WriteInformation);
        SetEventViewerLogger(internalLogger);
        ValidateCheckpointFile();
        return Task.CompletedTask;
    }

    /// <summary>Loads the saved positions of a key. No other run can use the key until this one has saved its own.</summary>
    private void LoadCheckpoints(string recordIdKey) {
        if (_checkpointReservations.ContainsKey(recordIdKey)) {
            return;
        }
        // An explanation reads and saves nothing.
        _checkpointReservations.Add(recordIdKey, Explain.IsPresent ? null : EventCheckpointStore.Reserve(RecordIdFile!, recordIdKey));
        EventCheckpointSnapshot checkpointSnapshot = EventCheckpointStore.Load(RecordIdFile!);
        // Files from the pipeline can each have a key. What is known about the earlier ones stays.
        string[] earlier = _checkpointReservations.Keys.Where(key => !EventCheckpointKeyComparer.Instance.Equals(key, recordIdKey)).ToArray();
        // The store already combined keys that differ only in case or in spaces around their parts.
        foreach (KeyValuePair<string, EventCheckpointValue> checkpoint in checkpointSnapshot.Checkpoints) {
            string key = checkpoint.Key.Trim();
            if (earlier.Any(known => EventCheckpointKeyComparer.Instance.Equals(key, known) || EventCheckpointKeyComparer.IsDerived(key, known))) {
                continue;
            }
            _checkpointGenerations[key] = checkpoint.Value.GenerationId;
            if (checkpoint.Value.RecordId is long recordId) { _recordMap[key] = recordId; } else { _recordMap.Remove(key); }
            if (string.IsNullOrWhiteSpace(checkpoint.Value.BoundaryIdentity)) { _checkpointBoundaries.Remove(key); } else { _checkpointBoundaries[key] = checkpoint.Value.BoundaryIdentity!; }
        }
    }

    private void ReleaseCheckpoints() {
        foreach (IDisposable? reservation in _checkpointReservations.Values) { reservation?.Dispose(); }
        _checkpointReservations.Clear();
    }

    /// <summary>Lets other runs use the checkpoints, also when this one failed or was stopped.</summary>
    public override void Dispose() {
        base.Dispose();
        ReleaseCheckpoints();
    }

    private void RequirePortablePath() {
        if (Path.Length == 0) {
            throw new PSArgumentException(
                "Portable EVTX parsing requires at least one -Path source.",
                nameof(Path));
        }
    }

    private void ValidateCheckpointFile() {
        if (!UsesCheckpoint) {
            return;
        }
        string[] filterPaths = FilterHashtable == null ? Array.Empty<string>() : GetFilterHashtables()
            .SelectMany(static filter => PowerShellEventFilterAdapter.Bind(filter).Paths).ToArray();
        // Missing files count too, so that none of them is created as the state file.
        new OutputFileGuard()
            .Input("-Path", Path.Length == 0 ? null : PowerShellEventFiles.Expand(SessionState, Path, nameof(Path)))
            .Input("-FilterHashtable", filterPaths.Length == 0 ? null : PowerShellEventFiles.Expand(SessionState, filterPaths, nameof(FilterHashtable)))
            .QueryInput("-FilterXml", FilterXml?.OuterXml)
            .Input("-Definition", PowerShellEventPredicateAdapter.GetFile(Definition))
            .Input("-Where", PowerShellEventPredicateAdapter.GetFile(Where))
            .Input("-MessageFile", MessageFile)
            .Store("-RecordIdFile", RecordIdFile)
            .Store("-RecordIdFile (state file)", EventCheckpointStore.GetStateFilePath(RecordIdFile!))
            .Validate();
    }

    private void InitializeCheckpointKey(EventPredicate? typedPredicate) {
        if (!UsesCheckpoint) {
            _recordIdKey = string.Empty;
            return;
        }
        _usesDerivedCheckpointKeys = null;
        _recordIdKey = !string.IsNullOrWhiteSpace(RecordIdKey)
            ? RecordIdKey!.Trim()
            : BuildDefaultCheckpointKey(typedPredicate);
        LoadCheckpoints(_recordIdKey);
        if (!string.IsNullOrWhiteSpace(RecordIdKey) || _typedFilter != null ||
            typedPredicate != null && (UsesBuiltInTypeQuery || UsesCustomDefinitionQuery)) {
            return;
        }
        string legacyKey = BuildLegacyCheckpointKey();
        if (!_checkpointGenerations.ContainsKey(_recordIdKey) &&
            !_recordMap.ContainsKey(_recordIdKey) &&
            _recordMap.TryGetValue(
                legacyKey,
                out long legacyRecordId)) {
            _recordMap[_recordIdKey] = legacyRecordId;
            if (_checkpointBoundaries.TryGetValue(
                    legacyKey,
                    out string? legacyBoundary)) {
                _checkpointBoundaries[_recordIdKey] =
                    legacyBoundary;
            }
        }
    }

    private string BuildDefaultCheckpointKey(EventPredicate? typedPredicate) {
        IReadOnlyList<string?> checkpointMachines = GetEffectiveCheckpointMachines();
        string sourceIdentity = ParameterSetName switch {
            "Type" or "Preset" => "Named:" +
                             string.Join(",", Type.OrderBy(static value => value)) +
                             "|Log:" +
                             string.Join(",", LogName
                                 .Select(static log => log.Trim().ToUpperInvariant())
                                 .OrderBy(static log => log, StringComparer.OrdinalIgnoreCase)),
            "Definition" => "Definition:" + JsonSerializer.Serialize(ResolveEventDefinition()) +
                            "|Path:" + string.Join(",", Path
                                .Select(NormalizeCheckpointPath)
                                .OrderBy(static path => path, CheckpointPathComparer)),
            "Path" => "Path:" + string.Join(",", Path
                .Select(NormalizeCheckpointPath)
                .OrderBy(static path => path, CheckpointPathComparer)),
            "Hashtable" => "Hashtable",
            "Xml" =>
                "Xml:" + FilterXml?.OuterXml,
            "Provider" => "Provider:" + string.Join(
                ",",
                (ProviderName ?? Array.Empty<string>())
                    .Select(static provider => provider.Trim().ToUpperInvariant())
                    .OrderBy(static provider => provider, StringComparer.OrdinalIgnoreCase)),
            _ => "Log:" + string.Join(",", LogName
                .Select(static log => log.Trim().ToUpperInvariant())
                .OrderBy(static log => log, StringComparer.OrdinalIgnoreCase))
        };

        var identity = new List<string> {
            ParameterSetName,
            sourceIdentity,
            "Machines",
            string.Join(",", checkpointMachines
                .Select(static machine => string.IsNullOrWhiteSpace(machine) ? "<LOCAL>" : machine!.Trim().ToUpperInvariant())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(static machine => machine, StringComparer.OrdinalIgnoreCase)),
            "EventIds",
            string.Join(",", (EventId ?? Array.Empty<int>()).Distinct().OrderBy(static value => value)),
            "RecordIds",
            string.Join(",", (EventRecordId ?? Array.Empty<long>()).Distinct().OrderBy(static value => value)),
            "Provider",
            string.Join(",", (ProviderName ?? Array.Empty<string>())
                .Select(static value => value.Trim().ToUpperInvariant())
                .OrderBy(static value => value, StringComparer.OrdinalIgnoreCase)),
            "Keywords",
            string.Join(",", (Keywords ?? Array.Empty<long>())
                .Distinct()
                .OrderBy(static value => value)),
            "Level",
            string.Join(",", (Level ?? Array.Empty<EventViewerX.Level>())
                .Select(static value => (int)value)
                .Distinct()
                .OrderBy(static value => value)),
            "StartTimeUtc",
            StartTime?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            "EndTimeUtc",
            EndTime?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture) ?? string.Empty,
            "TimePeriod",
            TimePeriod?.ToString() ?? string.Empty,
            "UserId",
            string.Join(",", (UserId ?? Array.Empty<string>())
                .Select(static value => value.Trim().ToUpperInvariant())
                .OrderBy(static value => value, StringComparer.OrdinalIgnoreCase)),
            "MessageRegex",
            MessageRegex?.ToString() ?? string.Empty,
            "MessageRegexOptions",
            MessageRegex == null ? string.Empty : ((int)MessageRegex.Options).ToString(CultureInfo.InvariantCulture),
            "MessageRegexCulture",
            MessageRegex == null ? string.Empty : CultureInfo.CurrentCulture.Name,
            "MessageCulture",
            MessageCulture?.Name ?? string.Empty,
            "FallbackMessageCulture",
            FallbackMessageCulture?.Name ?? string.Empty,
            "Oldest",
            EffectiveOldest.ToString(CultureInfo.InvariantCulture)
        };
        AddHashtableIdentity(identity, "NamedDataFilter", NamedDataFilter);
        AddHashtableIdentity(identity, "NamedDataExcludeFilter", NamedDataExcludeFilter);
        AddHashtableIdentity(identity, "FilterHashtable", FilterHashtable);
        if (_typedFilter != null) {
            AddTypedFilterIdentity(identity, _typedFilter);
        } else if (UsesBuiltInTypeQuery || UsesCustomDefinitionQuery) {
            AddTypedPredicateIdentity(identity, typedPredicate);
        } else {
            AddFilterIdentity(identity, ResolveNativeFilter());
        }

        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(identity)));
        string fingerprint = BitConverter.ToString(hash).Replace("-", string.Empty);
        return $"{sourceIdentity}|q:{fingerprint}";
    }

    private static StringComparer CheckpointPathComparer =>
        RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

    private static string NormalizeCheckpointPath(string path) {
        string fullPath = System.IO.Path.GetFullPath(path)
            .TrimEnd(System.IO.Path.DirectorySeparatorChar, System.IO.Path.AltDirectorySeparatorChar);
        return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
            ? fullPath.ToUpperInvariant()
            : fullPath;
    }

    private static void AddHashtableIdentity(
        List<string> identity,
        string name,
        object? table) {
        identity.Add(name);
        AddCheckpointIdentityValue(identity, table);
    }

    private static void AddFilterIdentity(
        List<string> identity,
        EventFilter? filter) {

        identity.Add("TypedFilter");
        if (filter == null) {
            identity.Add("null");
            return;
        }
        AddCheckpointIdentityValue(identity, filter.EventIds);
        AddCheckpointIdentityValue(identity, filter.RecordIds);
        AddCheckpointIdentityValue(identity, filter.MinimumRecordIdExclusive);
        AddCheckpointIdentityValue(identity, filter.MaximumRecordIdExclusive);
        AddCheckpointIdentityValue(identity, filter.ProviderNames);
        AddCheckpointIdentityValue(identity, filter.Levels);
        AddCheckpointIdentityValue(identity, filter.Keywords);
        AddCheckpointIdentityValue(identity, filter.StartTime);
        AddCheckpointIdentityValue(identity, filter.EndTime);
        AddCheckpointIdentityValue(identity, filter.UserIds);
        AddCheckpointIdentityValue(identity, filter.Data);
        AddCheckpointIdentityValue(identity, filter.NamedData);
        AddCheckpointIdentityValue(identity, filter.ExcludedNamedData);
        AddCheckpointIdentityValue(identity, filter.ExcludedEventIds);
    }

    private static void AddTypedFilterIdentity(
        List<string> identity,
        PowerShellEventPredicateBuilder filter) {

        identity.Add("TypedPredicateFilter");
        identity.Add(filter.Type.HasValue
            ? "Type:" + filter.Type.Value
            : "Definition:" + JsonSerializer.Serialize(filter.Definition));
        identity.Add(filter.Predicate == null
            ? "Predicate:null"
            : "Predicate:" + filter.Predicate.ToJson(indented: false));
    }

    private static void AddTypedPredicateIdentity(
        List<string> identity,
        EventPredicate? predicate) {

        identity.Add("InlineTypedPredicate");
        identity.Add(predicate == null
            ? "Predicate:null"
            : "Predicate:" + predicate.ToJson(indented: false));
    }

    private static void AddCheckpointIdentityValue(
        List<string> identity,
        object? value) {

        if (value is PSObject psObject) {
            value = psObject.BaseObject;
        }
        if (value == null) {
            identity.Add("null");
            return;
        }
        if (value is IDictionary dictionary) {
            identity.Add("map:{");
            var entries = dictionary.Keys
                .Cast<object>()
                .Select(key => new {
                    Key = EventFilterValueConverter.ToInvariantString(key is PSObject wrapped ? wrapped.BaseObject : key),
                    Value = dictionary[key]
                })
                .OrderBy(
                    static entry => entry.Key,
                    StringComparer.OrdinalIgnoreCase)
                .ToArray();
            foreach (var entry in entries) {
                identity.Add("key:" + entry.Key.ToUpperInvariant());
                AddCheckpointIdentityValue(identity, entry.Value);
            }
            identity.Add("}");
            return;
        }
        if (value is IEnumerable enumerable &&
            value is not string) {
            var items = new List<string>();
            foreach (object? item in enumerable) {
                var itemIdentity = new List<string>();
                AddCheckpointIdentityValue(itemIdentity, item);
                items.Add(JsonSerializer.Serialize(itemIdentity));
            }
            identity.Add("list:[");
            identity.AddRange(items.OrderBy(
                static item => item,
                StringComparer.Ordinal));
            identity.Add("]");
            return;
        }
        if (value is DateTime) {
            identity.Add(
                "datetime:" +
                EventFilterValueConverter.ToInvariantString(value));
            return;
        }
        if (value is DateTimeOffset) {
            identity.Add(
                "datetimeoffset:" +
                EventFilterValueConverter.ToInvariantString(value));
            return;
        }
        string text = EventFilterValueConverter.ToInvariantString(value);
        identity.Add(
            value.GetType().FullName + ":" + text);
    }

    private string BuildLegacyCheckpointKey() {
        string queryIdentity = LogName.Length > 0
            ? string.Join(",", LogName)
            : Path.Length > 0
                ? string.Join(",", Path)
                : ParameterSetName == "Definition"
                    ? ResolveEventDefinition().Name
                    : "unknown";
        string machines = string.Join(",", Collector ?? MachineName ?? new List<string?>());
        return $"{queryIdentity}|{machines}";
    }

    /// <summary>
    /// Executes the event query based on provided parameters.
    /// </summary>
    private void ValidateRecordOptions(EventPredicate? predicate) {
        if ((UsesBuiltInTypeQuery || UsesCustomDefinitionQuery) &&
            Collector != null &&
            MachineName != null) {
            throw new PSArgumentException(
                "-Collector and -MachineName cannot be used together. Use -Collector for ForwardedEvents or -MachineName for direct source queries.");
        }
        RequireReadMode(ReadMode, ExpandData, MessageRegex != null, UsesBuiltInTypeQuery || UsesCustomDefinitionQuery);
        RequireMessage(ReadMode, predicate, UsesCustomDefinitionQuery ? ResolveEventDefinition() : null);
    }

    /// <summary>Refuses a condition on the message when the read mode leaves it out.</summary>
    internal static void RequireMessage(EventReadMode mode, EventPredicate? predicate, EventDefinition? definition) {
        if (EventReadModeValidation.FindUnreadMessageField(predicate, mode, definition) is string field) {
            throw new PSArgumentException($"The condition on '{field}' needs the message, so -ReadMode must be StructuredDataAndMessage or Full.");
        }
    }

    /// <summary>Refuses a read mode that leaves out what the other parameters need.</summary>
    internal static void RequireReadMode(EventReadMode mode, bool expandsData, bool searchesMessage, bool typed = false) {
        bool fields = EventReadModeValidation.HasFields(mode);
        if (expandsData && !fields) {
            throw new PSArgumentException("-ExpandData requires -ReadMode StructuredData, StructuredDataAndMessage, or Full.");
        }
        if (searchesMessage && mode is not (EventReadMode.Message or EventReadMode.StructuredDataAndMessage or EventReadMode.Full)) {
            throw new PSArgumentException("-MessageRegex requires -ReadMode Message, StructuredDataAndMessage, or Full.");
        }
        if (typed && !fields) {
            throw new PSArgumentException("Typed events need their fields, so -ReadMode must be StructuredData, StructuredDataAndMessage, or Full.");
        }
    }

    private void PrepareRecordProcessing(CancellationToken token) {
        if (!Explain.IsPresent) {
            PrepareCheckpointBounds(token);
        }
    }

    private bool? _usesDerivedCheckpointKeys;
    private readonly HashSet<string> _uncheckedCheckpointKeys = new(EventCheckpointKeyComparer.Instance);
    private readonly Dictionary<string, string> _checkpointFiles = new(EventCheckpointKeyComparer.Instance);

    private bool TrackCheckpointProgress(EventObject eventObject) {
        if (!UsesCheckpoint || EventCheckpointBoundaryIdentity.GetPosition(eventObject) is not long recordId) {
            return true;
        }

        string checkpointKey = GetCheckpointKey(eventObject);
        bool hasCheckpoint = _recordMap.TryGetValue(checkpointKey, out long previousRecordId);
        if (hasCheckpoint && recordId <= previousRecordId) {
            return false;
        }
        bool isFirst = !_highestRecordIds.TryGetValue(checkpointKey, out long highestRecordId);
        if (isFirst && !_checkpointFiles.ContainsKey(checkpointKey) && FindCheckpointFile(eventObject) is string path) {
            _checkpointFiles[checkpointKey] = path;
        }
        if (isFirst || recordId > highestRecordId) {
            _highestRecordIds[checkpointKey] = recordId;
            _highestCheckpointEvents[checkpointKey] = eventObject;
        }
        return true;
    }

    private string GetCheckpointKey(EventObject eventObject) {
        if (!UsesDerivedCheckpointKeys()) {
            return _recordIdKey;
        }

        string source = string.IsNullOrWhiteSpace(eventObject.QueriedMachine)
            ? eventObject.MachineName
            : eventObject.QueriedMachine;
        return $"{_recordIdKey}|{source}|{eventObject.ContainerLog}";
    }

    private long? GetCheckpointLowerBound(
        string? machineName,
        string logName) {

        return GetCheckpointLowerBound(
            machineName,
            logName,
            sourceIsFile: false);
    }

    private long? GetCheckpointLowerBound(
        string? machineName,
        string logName,
        bool sourceIsFile) {

        if (!UsesCheckpoint || !sourceIsFile && ForwardedEventsQuerySafety.IsForwardedLog(logName)) {
            return null;
        }

        string? sourceIdentity =
            sourceIsFile
                ? logName
                : machineName;
        return TryGetCheckpoint(
                sourceIdentity,
                logName,
                out _,
                out long checkpoint)
            ? checkpoint
            : null;
    }

    /// <summary>Continues ForwardedEvents after the saved arrival, because its record IDs belong to the source computers.</summary>
    private string? GetCheckpointBookmark(string? machineName, string logName) =>
        UsesCheckpoint && ForwardedEventsQuerySafety.IsForwardedLog(logName) &&
        TryGetCheckpoint(machineName, logName, out _, out long position)
            ? EventBookmarkXml.Create(logName, position)
            : null;

    private bool TryGetCheckpoint(string? machineName, string logName, out string checkpointKey, out long checkpoint) {
        checkpointKey = _recordIdKey;
        checkpoint = 0;

        if (!UsesDerivedCheckpointKeys()) {
            return _recordMap.TryGetValue(_recordIdKey, out checkpoint);
        }

        HashSet<string> sourceNames = GetCheckpointSourceNames(machineName);
        foreach (string sourceName in sourceNames) {
            string sourceKey = $"{_recordIdKey}|{sourceName}|{logName}";
            if (_recordMap.TryGetValue(sourceKey, out checkpoint)) {
                checkpointKey = sourceKey;
                return true;
            }
        }

        return false;
    }

    // Kept for the whole read, because a position that is reset must not change the names of the others.
    private bool UsesDerivedCheckpointKeys() => _usesDerivedCheckpointKeys ??= FindOutDerivedCheckpointKeys();

    private bool FindOutDerivedCheckpointKeys() {
        return ParameterSetName == "Type" ||
               ParameterSetName == "Preset" ||
               ParameterSetName == "Definition" ||
               ParameterSetName == "TypedFilter" ||
               GetCheckpointSourceCount() > 1 || _requestedFiles > 1 ||
               // A folder or pattern can hold fewer files than last time. The positions of the others still count.
               _recordMap.Keys.Any(IsDerivedCheckpointKey) ||
               GetEffectiveCheckpointMachines().Count > 1 ||
               (ParameterSetName == "Channel" &&
                MyInvocation.ExpectingInput);
    }

    // Another job can be called "Daily|Other". Only the source and the log after the name make it a position of this job.
    private bool IsDerivedCheckpointKey(string key) =>
        key.StartsWith(_recordIdKey + "|", StringComparison.OrdinalIgnoreCase) &&
        key.Substring(_recordIdKey.Length + 1).Split('|').Length == 2;

    private static HashSet<string> GetCheckpointSourceNames(string? machineName) {
        var sourceNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(machineName)) {
            sourceNames.Add(machineName!.Trim());
        } else {
            sourceNames.Add(Environment.MachineName);
            sourceNames.Add(
                EventLogTarget.LocalMachineName);
        }
        return sourceNames;
    }

    private IReadOnlyList<string?> GetEffectiveCheckpointMachines()
        => EventLogTarget.NormalizeMachineNames(Collector ?? MachineName);

    private void PrepareCheckpointBounds(CancellationToken cancellationToken) {
        if (string.IsNullOrWhiteSpace(RecordIdFile) || _recordMap.Count == 0) {
            return;
        }

        IReadOnlyList<CheckpointSource> checkpointSources =
            GetCheckpointSources();
        foreach (CheckpointSource source in checkpointSources
                     .Where(static item => item.IsFile)) {
            string path = source.Name;
            if (!TryGetCheckpoint(
                    path,
                    path,
                    out string checkpointKey,
                    out long checkpoint)) {
                continue;
            }
            EventObject? boundaryEvent;
            bool unordered = false;
            try {
                boundaryEvent = checkpoint > 0 ? FindLastUpTo(path, checkpoint, WriteSavedEventDiagnostic, cancellationToken) : null;
                _checkpointBoundaries.TryGetValue(checkpointKey, out string? saved);
                if (boundaryEvent != null && !IsSavedEvent(boundaryEvent, checkpoint, saved)) {
                    if (ReadFileForCheckpoint(path, new EventFilter { RecordIds = new[] { checkpoint } }, maxEvents: 0, WriteSavedEventDiagnostic, cancellationToken)
                        .Any(item => IsSavedEvent(item, checkpoint, saved))) {
                        unordered = true;
                    }
                    boundaryEvent = null;
                }
            } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
                // Reading the file reports the same problem. Its position stays as it is, even if the file can be read by then,
                // because nobody knows yet whether it is still the same file.
                _uncheckedCheckpointKeys.Add(checkpointKey);
                WriteVerbose($"The saved position in '{path}' could not be checked. {exception.Message}");
                continue;
            }
            if (unordered) {
                throw new PSInvalidOperationException(DescribeUnorderedFile(path));
            }
            EvaluateCheckpointBoundary(
                checkpointKey,
                checkpoint,
                boundaryEvent,
                path);
        }

        IReadOnlyList<string?> machines = GetEffectiveCheckpointMachines();

        foreach (CheckpointSource source in checkpointSources
                     .Where(static item => !item.IsFile)) {
            string log = source.Name;
            foreach (string? machine in machines) {
                cancellationToken.ThrowIfCancellationRequested();
                if (!TryGetCheckpoint(machine, log, out string checkpointKey, out long checkpoint)) {
                    continue;
                }

                try {
                    bool forwarded = ForwardedEventsQuerySafety.IsForwardedLog(log);
                    EventObject? boundaryEvent = null;
                    if (checkpoint > 0) {
                        var query = new EventLogChannelQuery(log) {
                            MachineName = machine,
                            Credential = Credential?.GetNetworkCredential(),
                            Authentication = Authentication,
                            RemoteConnectionTimeoutMilliseconds = EffectiveRemoteConnectionTimeoutMilliseconds,
                            RemoteReadTimeoutMilliseconds = EffectiveRemoteReadTimeoutMilliseconds,
                            BufferCapacity = BufferCapacity > 0 ? BufferCapacity : 64,
                            IncludeBookmark = true,
                            ReadMode = EventReadMode.Metadata
                        };
                        _checkpointBoundaries.TryGetValue(checkpointKey, out string? saved);
                        if (forwarded && !EventCheckpointBoundaryIdentity.IsArrival(saved)) {
                            query.MaxEvents = MaxEventsScanned > 0 ? MaxEventsScanned : 100_000;
                            UpgradeForwardedCheckpoint(checkpointKey, checkpoint, saved, EventLogEngine.ReadChannel(query, cancellationToken));
                            continue;
                        }
                        if (forwarded) {
                            boundaryEvent = EventCheckpointBoundary.Find(query, checkpoint, cancellationToken);
                        } else {
                            query.XPath = EventFilterCompiler.BuildXPath(new EventFilter { RecordIds = new[] { checkpoint } });
                            query.Oldest = true;
                            query.MaxEvents = 1;
                            boundaryEvent = EventLogEngine.ReadChannel(query, cancellationToken).FirstOrDefault();
                            if (boundaryEvent != null && EventCheckpointBoundary.GetPosition(boundaryEvent) is long position && position != checkpoint) {
                                throw new PSInvalidOperationException(
                                    $"'{log}' holds events of several computers, and their record IDs are not in the order in which they arrived. " +
                                    "-RecordIdFile can't continue it without skipping or repeating events. Read it without -RecordIdFile.");
                            }
                        }
                    }
                    EvaluateCheckpointBoundary(
                        checkpointKey,
                        checkpoint,
                        boundaryEvent,
                        string.IsNullOrWhiteSpace(machine) ? log : $"{log} on {machine}");
                } catch (Exception ex) when (EventLogRemoteQueryFailureClassifier.TryClassify(machine, ex, out _)) {
                    ResetCheckpointForSafeReplay(
                        checkpointKey,
                        $"Checkpoint boundary {checkpoint} for '{checkpointKey}' could not be validated on " +
                        $"'{(string.IsNullOrWhiteSpace(machine) ? log : $"{log} on {machine}")}'. " +
                        $"Replaying this source without the saved lower bound to avoid event loss. {ex.GetType().Name}: {ex.Message}");
                }
            }
        }
    }

    /// <summary>Returns the last event of a file whose record ID is not above the saved one. In a file of one log this is the saved event.</summary>
    private EventObject? FindLastUpTo(string path, long recordId, Action<SavedEventReadDiagnostic>? diagnosticHandler, CancellationToken cancellationToken) =>
        ReadFileForCheckpoint(
            path, recordId == long.MaxValue ? new EventFilter() : new EventFilter { MaximumRecordIdExclusive = recordId + 1 },
            maxEvents: 1, diagnosticHandler, cancellationToken).FirstOrDefault();

    private IEnumerable<EventObject> ReadFileForCheckpoint(
        string path, EventFilter filter, long maxEvents, Action<SavedEventReadDiagnostic>? diagnosticHandler, CancellationToken cancellationToken) =>
        EventLogEngine.ReadFile(new EventLogFileQuery(path) {
            XPath = EventFilterCompiler.BuildXPath(filter),
            MaxEvents = maxEvents,
            SavedEventReader = _resolvedSavedEventReader,
            SavedEventDiagnosticHandler = _resolvedSavedEventReader != null ? diagnosticHandler : null,
            ReadMode = EventReadMode.Metadata
        }, cancellationToken);

    private static bool IsSavedEvent(EventObject item, long recordId, string? identity) =>
        item.RecordId == recordId &&
        (identity == null || string.Equals(identity, EventCheckpointBoundaryIdentity.CreateForPosition(item), StringComparison.Ordinal));

    private static string DescribeUnorderedFile(string path) =>
        $"'{path}' has events of several computers or logs, as a saved ForwardedEvents log does. Their record IDs are not in the order of the file, " +
        "so -RecordIdFile can't continue it without skipping events. Read the file without -RecordIdFile, or read the collector itself with -Collector.";

    private string? FindCheckpointFile(EventObject item) {
        CheckpointSource[] files = GetCheckpointSources().Where(static source => source.IsFile).ToArray();
        return files.Where(source => string.Equals(source.Name, item.ContainerLog, StringComparison.OrdinalIgnoreCase))
            .Select(static source => source.Name).FirstOrDefault() ?? (files.Length == 1 ? files[0].Name : null);
    }

    /// <summary>
    /// Returns what is wrong with the position that would be saved for a file, or null. Later events of the file must all have
    /// higher record IDs, because the next run finds them by that.
    /// </summary>
    private string? FindFileProblem(string checkpointKey) {
        if (!_checkpointFiles.TryGetValue(checkpointKey, out string? path) ||
            !_highestCheckpointEvents.TryGetValue(checkpointKey, out EventObject? highest) || highest.RecordId is not long recordId) {
            return null;
        }
        try {
            EventObject? last = FindLastUpTo(path, recordId, diagnosticHandler: null, CancelToken);
            return last != null && IsSavedEvent(last, recordId, EventCheckpointBoundaryIdentity.CreateForPosition(highest))
                ? null
                : DescribeUnorderedFile(path);
        } catch (Exception exception) when (exception is not (OperationCanceledException or PipelineStoppedException)) {
            return $"The position in '{path}' was not saved, because the file could not be checked. {exception.Message}";
        }
    }

    /// <summary>Replaces the record ID that versions before 5.1.1 saved for ForwardedEvents with the arrival of that event.</summary>
    private void UpgradeForwardedCheckpoint(string checkpointKey, long recordId, string? identity, IEnumerable<EventObject> newestFirst) {
        EventObject? saved = identity == null ? null : newestFirst.FirstOrDefault(item =>
            item.RecordId == recordId && EventCheckpointBoundaryIdentity.Create(item) == identity);
        ResetCheckpointForSafeReplay(checkpointKey, saved == null
            ? $"Checkpoint {recordId} for '{checkpointKey}' is a record ID of a source computer and its event was not found in ForwardedEvents. Restarting from the oldest event."
            : $"Checkpoint {recordId} for '{checkpointKey}' was a record ID of a source computer. It now follows the arrival in ForwardedEvents, so events that arrived after that one are returned once more.");
        if (saved != null && EventCheckpointBoundaryIdentity.GetPosition(saved) is long position) {
            _recordMap[checkpointKey] = position;
            _highestRecordIds[checkpointKey] = position;
            _highestCheckpointEvents[checkpointKey] = saved;
        }
    }

    private void EvaluateCheckpointBoundary(
        string checkpointKey,
        long checkpoint,
        EventObject? boundaryEvent,
        string target) {

        if (checkpoint <= 0) {
            return;
        }

        string? actualBoundary = boundaryEvent == null
            ? null
            : EventCheckpointBoundaryIdentity.CreateForPosition(boundaryEvent);
        if (!_checkpointBoundaries.TryGetValue(checkpointKey, out string? expectedBoundary)) {
            if (actualBoundary != null) {
                _checkpointBoundaryMigrations[checkpointKey] = actualBoundary;
                return;
            }
        } else if (string.Equals(expectedBoundary, actualBoundary, StringComparison.Ordinal)) {
            return;
        }

        ResetCheckpointForSafeReplay(
            checkpointKey,
            $"Checkpoint boundary {checkpoint} for '{checkpointKey}' no longer identifies the same record in '{target}'. " +
            "The source was cleared, replaced, or aged past that boundary; restarting from its oldest available matching record.");
    }

    private void ResetCheckpointForSafeReplay(string checkpointKey, string warning) {
        _recordMap.Remove(checkpointKey);
        _highestRecordIds.Remove(checkpointKey);
        _highestCheckpointEvents.Remove(checkpointKey);
        _checkpointBoundaryMigrations.Remove(checkpointKey);
        _resetCheckpointKeys.Add(checkpointKey);
        WriteWarning(warning);
    }

    private bool OutputLimitReached => MaxEvents > 0 && _eventsOutput >= MaxEvents;

    /// <summary>What MaxEvents leaves for this input. Files from the pipeline share one limit.</summary>
    private long RemainingEvents => MaxEvents > 0 ? MaxEvents - _eventsOutput : MaxEvents;

    private bool UsesCheckpoint => !string.IsNullOrWhiteSpace(RecordIdFile);

    /// <summary>A bookmark continues with the newer events, unless <c>-Oldest:$false</c> asks for the older ones.</summary>
    private bool EffectiveOldest => Oldest.IsPresent || UsesCheckpoint ||
        !string.IsNullOrWhiteSpace(BookmarkXml) && !MyInvocation.BoundParameters.ContainsKey(nameof(Oldest));

    /// <summary>
    /// Saves the highest contiguously processed record ID to <see cref="RecordIdFile"/> when processing completes.
    /// </summary>
    protected override async Task EndProcessingAsync() {
        await ReadPipedProvidersAsync();
        SaveCheckpoints();
        ReleaseCheckpoints();
    }

    private void SaveCheckpoints() {
        if (Explain.IsPresent) {
            return;
        }
        var problems = new List<string>();
        if (UsesCheckpoint) {
            foreach (string key in _highestRecordIds.Keys.ToArray()) {
                if (!_uncheckedCheckpointKeys.Contains(key) && FindFileProblem(key) is string problem) {
                    problems.Add(problem);
                    // What was saved before stays as it is.
                    _highestRecordIds.Remove(key);
                    _resetCheckpointKeys.Remove(key);
                    _checkpointBoundaryMigrations.Remove(key);
                }
            }
        }
        if (!string.IsNullOrEmpty(RecordIdFile) &&
            (_highestRecordIds.Count > 0 || _resetCheckpointKeys.Count > 0 || _checkpointBoundaryMigrations.Count > 0)) {
            var updates = new List<EventCheckpointUpdate>(
                _highestRecordIds.Count + _resetCheckpointKeys.Count + _checkpointBoundaryMigrations.Count);
            foreach (string resetKey in _resetCheckpointKeys) {
                updates.Add(new EventCheckpointUpdate(
                    resetKey,
                    _highestRecordIds.TryGetValue(resetKey, out long resetValue) ? resetValue : null,
                    GetInitialCheckpointGeneration(resetKey),
                    startsNewGeneration: true,
                    boundaryIdentity: _highestCheckpointEvents.TryGetValue(resetKey, out EventObject? resetBoundaryEvent)
                        ? EventCheckpointBoundaryIdentity.CreateForPosition(resetBoundaryEvent)
                        : null));
            }
            foreach (KeyValuePair<string, long> checkpoint in _highestRecordIds) {
                if (_resetCheckpointKeys.Contains(checkpoint.Key) || _uncheckedCheckpointKeys.Contains(checkpoint.Key)) {
                    continue;
                }
                updates.Add(new EventCheckpointUpdate(
                    checkpoint.Key,
                    checkpoint.Value,
                    GetInitialCheckpointGeneration(checkpoint.Key),
                    boundaryIdentity: _highestCheckpointEvents.TryGetValue(checkpoint.Key, out EventObject? boundaryEvent)
                        ? EventCheckpointBoundaryIdentity.CreateForPosition(boundaryEvent)
                        : null));
            }
            foreach (KeyValuePair<string, string> migration in _checkpointBoundaryMigrations) {
                if (_resetCheckpointKeys.Contains(migration.Key) || _highestRecordIds.ContainsKey(migration.Key) ||
                    !_recordMap.TryGetValue(migration.Key, out long recordId)) {
                    continue;
                }
                updates.Add(new EventCheckpointUpdate(
                    migration.Key,
                    recordId,
                    GetInitialCheckpointGeneration(migration.Key),
                    boundaryIdentity: migration.Value));
            }

            EventCheckpointSnapshot persisted = EventCheckpointStore.Update(RecordIdFile!, updates);
            _recordMap = persisted.Records.ToDictionary(
                static entry => entry.Key,
                static entry => entry.Value,
                EventCheckpointKeyComparer.Instance);
        }
        if (problems.Count > 0) {
            throw new PSInvalidOperationException(string.Join(" ", problems));
        }
    }

    private Guid GetInitialCheckpointGeneration(string checkpointKey)
        => _checkpointGenerations.TryGetValue(checkpointKey, out Guid generationId)
            ? generationId
            : Guid.Empty;
}

using System.Globalization;
using EventViewerX.Evtx;
using EventViewerX.Native;
using EventViewerX.Reporting;

namespace EventViewerX.Cli;

internal static partial class Program {
    private static void ValidateQuerySource(CliArguments options) {
        bool stored = options.Get("store") != null;
        if (options.Has("stream")) {
            if (options.Has("explain") || options.Get("write-store") != null || options.Get("context-store") != null || options.Get("checkpoint") != null) {
                throw new ArgumentException("--stream cannot be combined with --explain, --write-store, --checkpoint, or --context-store.");
            }
            if (options.GetEnum("duplicates", EventDuplicateMode.None) != EventDuplicateMode.None) {
                throw new ArgumentException("--stream requires --duplicates None because occurrence grouping retains the selected window.");
            }
            if (options.Get("portable-evtx-executable") != null && !options.Has("oldest")) {
                throw new ArgumentException("--stream with --portable-evtx-executable requires --oldest because that reader buffers newest-first events before delivering rows.");
            }
        }
        if (options.GetMany("machine").Length > 0 && options.GetMany("collector").Length > 0) {
            throw new ArgumentException("--machine and --collector are mutually exclusive target modes.");
        }
        if (options.Has("explain") && options.Get("write-store") != null) {
            throw new ArgumentException(
                "--explain cannot be combined with --write-store because explanation does not read or persist events.");
        }
        if (stored && (options.GetMany("path").Length > 0 ||
                       options.GetMany("machine").Length > 0 || options.GetMany("collector").Length > 0)) {
            throw new ArgumentException(
                "--store cannot be combined with --path, --machine, or --collector. " +
                "Use --type, --definition, --definition-name, --log, --source, and --provider to filter stored rows.");
        }
        if (options.Get("context-store") != null) {
            if (options.Has("explain")) {
                throw new ArgumentException(
                    "--explain cannot be combined with --context-store because contextual Group Policy queries update persistent context while reading the complete timeline.");
            }
            EventType[] contextTypes = ParseTypes(options.GetMany("type"));
            if (stored || contextTypes.Length != 1 || contextTypes[0] != EventType.GroupPolicyDirectoryAudit) {
                throw new ArgumentException("--context-store requires exactly --type GroupPolicyDirectoryAudit and a live or offline source.");
            }
            if (options.Get("preset") != null || options.Get("definition") != null || options.Get("log") != null ||
                options.Get("where") != null || options.GetMany("event-id").Length > 0 ||
                options.GetMany("record-id").Length > 0 || options.Has("resolve-dns") || options.Has("read-mode") || options.Get("checkpoint") != null ||
                options.Has("portable-evtx") || options.Get("portable-evtx-executable") != null) {
                throw new ArgumentException(
                    "--context-store cannot be combined with --preset, --definition, --log, --where, --event-id, --record-id, --resolve-dns, --read-mode, --checkpoint, --portable-evtx, or --portable-evtx-executable.");
            }
        } else if (options.Get("context-authorization") != null) {
            throw new ArgumentException("--context-authorization requires --context-store.");
        }
        if (stored && options.Get("definition") != null && options.GetMany("type").Length > 0) {
            throw new ArgumentException("--store accepts either --type or --definition metadata, not both.");
        }
        if (stored && options.Get("definition") != null && options.GetMany("definition-name").Length > 0) {
            throw new ArgumentException(
                "--definition selects its own stored definition and cannot be combined with --definition-name.");
        }
        if (stored && options.GetMany("type").Length > 0 &&
            options.GetMany("definition-name").Length > 0) {
            throw new ArgumentException(
                "--type and --definition-name are mutually exclusive stored definition selectors.");
        }
        if (options.Get("preset") != null &&
            (options.GetMany("type").Length > 0 || options.Get("definition") != null ||
             options.GetMany("definition-name").Length > 0 || options.Get("log") != null)) {
            throw new ArgumentException("--preset is mutually exclusive with --type, --definition, --definition-name, and --log.");
        }
        if (stored && options.Get("write-store") != null) {
            throw new ArgumentException("--write-store is only valid for live or offline event-log ingestion.");
        }
        if (stored && options.Get("checkpoint") != null) {
            throw new ArgumentException(
                "--checkpoint is only valid for live collector ingestion with --write-store.");
        }
        if (stored && (options.Has("resolve-dns") || options.Has("concurrency") || options.Has("read-mode") || options.Has("remote-message-text") || options.Has("language"))) {
            throw new ArgumentException(
                "--resolve-dns, --concurrency, --read-mode, --language, and --remote-message-text are live event-source options and cannot be combined with --store.");
        }
        if (stored && (options.Has("messages") || options.Has("portable-evtx") || options.Has("portable-evtx-executable"))) {
            throw new ArgumentException("--messages, --portable-evtx, and --portable-evtx-executable are for reading event logs and cannot be combined with --store.");
        }
        if (!stored && (options.Get("definition-name") != null || options.Get("source") != null ||
                        options.Get("summary") != null)) {
            throw new ArgumentException(
                "--definition-name, --source, and --summary require --store.");
        }
        if (stored && options.Has("level")) {
            throw new ArgumentException("--level is for --log and --path. Use --where to filter stored events by their Level field.");
        }
        bool typedSource = options.Get("definition") != null || options.GetMany("type").Length > 0 || options.Get("preset") != null;
        if (!stored && !typedSource && options.Get("where") != null) {
            throw new ArgumentException(
                "--where requires --type or --definition for live and offline event-log queries. " +
                "Use --event-id and --record-id for generic --log or standalone --path queries.");
        }
        if (!stored && typedSource && options.GetMany("event-id").Length > 0) {
            throw new ArgumentException(
                "--event-id is available only for generic --log or standalone --path queries because typed sources own event IDs. " +
                "Use a typed EventId --where predicate to further restrict typed events.");
        }
        if (!stored && typedSource && (options.Has("provider") || options.Has("level"))) {
            throw new ArgumentException(
                "--provider and --level are for --log and for --path without an event type. " +
                "Event types choose their own providers. Use --where to restrict them further.");
        }
        if (options.GetMany("path").Length > 0 && HasPattern(options.GetMany("provider"))) {
            throw new ArgumentException("--provider needs full names with --path. * and ? work with --log.");
        }
        if (options.Get("summary") != null &&
            options.GetEnum("duplicates", EventDuplicateMode.None) != EventDuplicateMode.None) {
            throw new ArgumentException(
                "--summary cannot be combined with --duplicates because stored summary rows are already derived data.");
        }
    }

    private static EventReportRequest CreateRequest(CliArguments options) {
        if (options.Has("portable-evtx") && options.Get("portable-evtx-executable") != null) {
            throw new ArgumentException(
                "--portable-evtx and --portable-evtx-executable are mutually exclusive. Select one portable EVTX engine.");
        }
        bool hasDefinition = options.Get("definition") != null;
        bool hasTypes = options.GetMany("type").Length > 0;
        bool hasPreset = options.Get("preset") != null;
        bool hasPaths = options.GetMany("path").Length > 0;
        bool hasLog = options.Get("log") != null;
        int logicalDefinitions = new[] { hasDefinition, hasTypes, hasPreset, hasLog }.Count(static value => value);
        if (logicalDefinitions > 1 || hasLog && hasPaths) {
            string[] given = new[] { "preset", "type", "definition", "log" }.Where(name => options.GetMany(name).Length > 0 || options.Get(name) != null).Concat(hasPaths && logicalDefinitions == 1 ? new[] { "path" } : Array.Empty<string>()).Select(static name => "--" + name).ToArray();
            throw new ArgumentException($"{string.Join(" and ", given)} can't be combined. Use only one of them.");
        }
        if (logicalDefinitions == 0 && !hasPaths) {
            throw new ArgumentException("query, report, and measure require one of --preset, --type, --definition, --log, or standalone --path; --path may accompany a typed selection.");
        }
        EventReportRequest request;
        EventMonitoringPresetDefinition? preset = ParsePreset(options.Get("preset"));
        if (options.Get("definition") is string path) {
            request = EventReportRequest.ForDefinition(EventDefinition.Load(path));
        } else if (preset != null) {
            request = EventReportRequest.ForTypes(preset.Types.ToArray());
        } else if (options.GetMany("type").Length > 0) {
            request = EventReportRequest.ForTypes(ParseTypes(options.GetMany("type")));
        } else if (options.GetMany("path").Length > 0) {
            request = EventReportRequest.ForFiles(options.GetMany("path"));
        } else {
            string[] logs = options.GetMany("log");
            request = EventReportRequest.ForLog(logs[0]);
            if (logs.Length > 1 || HasPattern(logs)) { request.LogNames = logs; }
        }
        request.ProviderNames = NullWhenEmpty(options.GetMany("provider"));
        request.Levels = ParseLevels(options);
        if (hasPaths && (hasTypes || hasDefinition || hasPreset)) {
            request.Paths = options.GetMany("path");
        }
        if (options.Has("portable-evtx") || options.Get("portable-evtx-executable") != null) {
            if (!hasPaths) {
                throw new ArgumentException("--portable-evtx requires at least one --path source.");
            }
            request.SavedEventReader = options.Get("portable-evtx-executable") is string executable
                ? new EvtxDumpSavedEventReader(executable)
                : new EvtxSavedEventReader();
            request.SavedEventDiagnosticHandler = WriteSavedEventDiagnostic;
        }
        request.EventIds = ParseInts(options.GetMany("event-id"));
        request.RecordIds = ParseLongs(options.GetMany("record-id"));
        request.MachineNames = NullWhenEmpty(options.GetMany("machine"));
        request.Collectors = NullWhenEmpty(options.GetMany("collector"));
        request.StartTime = options.GetStart();
        request.EndTime = options.GetTime("end");
        request.MaxEvents = options.GetLong("max");
        request.MaxCandidates = options.GetLong("max-candidates");
        request.MaxConcurrency = options.GetInt("concurrency", 8);
        request.Oldest = options.Has("oldest");
        request.ReadMode = options.GetEnum("read-mode", EventReadMode.StructuredDataAndMessage);
        request.RemoteMessageText = options.Has("remote-message-text");
        (request.MessageCulture, request.FallbackMessageCulture) = ParseLanguage(options.Get("language"));
        request.MessageFile = OpenMessages(options.Get("messages"));
        request.ResolveDns = options.Has("resolve-dns");
        request.Title = options.Get("title");
        request.Predicate = CombinePredicates(preset?.Predicate, ParsePredicate(options.Get("where")));
        return request;
    }

    private static bool HasPattern(IEnumerable<string> names) => names.Any(static name => name.IndexOfAny(['*', '?']) >= 0);

    private static byte[]? ParseLevels(CliArguments options) => options.GetMany("level") is { Length: > 0 } levels
        ? levels.Select(static level => (byte)Enum.Parse<Level>(level)).Distinct().ToArray()
        : null;

    /// <summary>Events without a text in the language come in the one of this program, or in English.</summary>
    private static EventMessageFile? OpenMessages(string? path) => path == null ? null : EventMessageFile.Open(path);

    private static (CultureInfo? Language, CultureInfo? Fallback) ParseLanguage(string? value) {
        if (value == null) { return default; }
        try {
            CultureInfo language = CultureInfo.GetCultureInfo(value.Trim(), predefinedOnly: true);
            if (language.Name.Length > 0 && WindowsMessageLanguage.Number(language) != WindowsMessageLanguage.NoNumber) {
                CultureInfo own = CultureInfo.CurrentUICulture;
                return (language, own.Name.Length == 0 || own.Name == language.Name ? CultureInfo.GetCultureInfo("en-US") : own);
            }
        } catch (CultureNotFoundException) { }
        throw new CliUsageException($"--language accepts a language such as en-US or de-DE, not '{value}'.");
    }

    private static EventMonitoringPresetDefinition? ParsePreset(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return null;
        }
        return EventMonitoringPresetCatalog.Get(Enum.Parse<EventMonitoringPreset>(value));
    }

    private static EventPredicate? CombinePredicates(EventPredicate? first, EventPredicate? second) =>
        first == null ? second : second == null ? first.Clone() : EventPredicate.AllOf(first.Clone(), second);

    private static EventPredicate? ParsePredicate(string? value) {
        if (string.IsNullOrWhiteSpace(value)) {
            return null;
        }
        if (!File.Exists(value) && !value.TrimStart().StartsWith('{')) {
            throw new FileNotFoundException($"The filter file '{value}' wasn't found. Give an existing file or a JSON object.");
        }
        EventPredicate predicate = File.Exists(value)
            ? EventPredicate.Load(value)
            : EventPredicate.ParseJson(value);
        predicate.Validate();
        return predicate;
    }

    private static void WriteSavedEventDiagnostic(SavedEventReadDiagnostic diagnostic) {
        string offset = diagnostic.FileOffset.HasValue
            ? $" offset=0x{diagnostic.FileOffset.Value:X}"
            : string.Empty;
        Console.Error.WriteLine($"{diagnostic.Severity} {diagnostic.Code}{offset}: {diagnostic.Message}");
    }
}

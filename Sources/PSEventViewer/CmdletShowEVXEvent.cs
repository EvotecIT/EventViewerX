using System.Globalization;

namespace PSEventViewer;

/// <summary>Turns events into HTML, Excel or email reports.</summary>
/// <para>Reads events itself with the parameters of Get-EVXEvent, or takes them from the pipeline. One call can create several outputs from the same events.</para>
/// <para>Built-in and custom event types show their own fields, such as who, where and when. A type that consists of several others gets a table and an Excel worksheet for each. The technical details of the Windows events are kept in a separate section.</para>
/// <example>
///   <summary>Open a failed-logon report</summary>
///   <code>Show-EVXEvent -Type ADUserLogonFailed -TimePeriod Last24Hours</code>
///   <para>Queries the definition-owned Security events and opens a self-contained interactive HTML report.</para>
/// </example>
/// <example>
///   <summary>Create HTML and Excel from one query</summary>
///   <code>$filter = New-EVXFilter -Type ActiveDirectoryAuthentication; Show-EVXEvent -Type ActiveDirectoryAuthentication -Where $filter.Fields.Who.Contains('svc-') -Collector WEC01 -HtmlPath .\Auth.html -ExcelPath .\Auth.xlsx -PassThru</code>
///   <para>Reads ForwardedEvents once and renders both formats from the same snapshot.</para>
/// </example>
/// <example>
///   <summary>Render an existing pipeline</summary>
///   <code>Get-EVXEvent -LogName System -EventId 41,6008 | Show-EVXEvent -HtmlPath .\Startup.html</code>
///   <para>Does not query the event log again.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Watch-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Export-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md">Measure-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[OutputType(typeof(EventReport))]
[OutputType(typeof(EventAggregationResult))]
[OutputType(typeof(EventOccurrenceResult))]
[OutputType(typeof(EventEmailPackage))]
[Cmdlet(VerbsCommon.Show, "EVXEvent", DefaultParameterSetName = "Input")]
public sealed class CmdletShowEVXEvent : AsyncPSCmdlet {
    private readonly List<object> _input = new();
    private readonly List<string> _paths = new();
    private bool _warnedAboutFields;

    /// <summary>Built-in leaf or composite event definitions. Each definition owns its channels and event IDs.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>One or more event logs. A name can have wildcards when live logs are read; -FromStore needs the exact names. Mutually exclusive with Type.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Store")]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    [Selection]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Saved EVTX files. Add Type or Definition for a report about those events. Path alone reports all events.</summary>
    [Alias("PSPath")]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Path", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "Type", ValueFromPipelineByPropertyName = true)]
    [Parameter(ParameterSetName = "Definition", ValueFromPipelineByPropertyName = true)]
    [FileSystemPath(AcceptsPatterns = true)]
    [Selection]
    public string[] Path { get; set; } = Array.Empty<string>();

    /// <summary>Custom JSON definition path or an EventDefinition instance.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    [FileSystemPath(ExistingFileOnly = true, AcceptsNames = true)]
    [Selection]
    public object? Definition { get; set; }

    /// <summary>Condition on the fields of the event type: a script block, a condition from New-EVXFilter, JSON text or a JSON file.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Where { get; set; }

    /// <summary>Optional event IDs for a generic LogName query.</summary>
    [Alias("Id")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Store")]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>Exact event record identifiers, including IDs passed by an event-triggered scheduled task.</summary>
    [Alias("RecordId")]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    [WholeNumbers]
    [Selection]
    public long[]? EventRecordId { get; set; }

    /// <summary>Event store to read from instead of event logs.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Store")]
    [FileSystemPath]
    [Selection(LeaveOutTo = "read the logs")]
    public string? FromStore { get; set; }

    /// <summary>Original source computers used to filter stored rows.</summary>
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public string[]? SourceComputer { get; set; }

    /// <summary>Provider names used to filter stored rows.</summary>
    [Parameter(ParameterSetName = "Store")]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    [Selection]
    public string[]? ProviderName { get; set; }

    /// <summary>Existing EventObject or EventTypeRecord values, or one EventReport snapshot or EventAggregationResult. No source query is performed. Saved event files from Get-ChildItem are read.</summary>
    [Parameter(Mandatory = true, ValueFromPipeline = true, ParameterSetName = "Input")]
    public object? InputObject { get; set; }

    /// <summary>Direct local or remote query targets.</summary>
    [Alias("ComputerName", "Cn", "ServerName")]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Definition")]
    [Selection(LeaveOutTo = "use this computer")]
    public string?[]? MachineName { get; set; }

    /// <summary>Windows Event Collectors to read from. The events come from their Forwarded Events log.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Definition")]
    [Selection(LeaveOutTo = "use this computer")]
    public string?[]? Collector { get; set; }

    /// <summary>Absolute start time.</summary>
    [Alias("DateFrom")]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Absolute end time.</summary>
    [Alias("DateTo")]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Relative time window.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>Maximum report rows. Zero is unlimited.</summary>
    [ValidateRange(0, long.MaxValue)]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    public long MaxEvents { get; set; }

    /// <summary>Maximum raw candidates evaluated before exact predicate verification. Stored queries default to 100,000 when omitted; zero is unlimited.</summary>
    [ValidateRange(0, long.MaxValue)]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    public long MaxEventsScanned { get; set; }

    /// <summary>Maximum sources opened concurrently.</summary>
    [ValidateRange(1, EventLogLimits.MaximumConcurrency)]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    public int MaxConcurrency { get; set; } = 8;

    /// <summary>Language of the messages, such as de-DE. It has to be installed where the messages are written.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    public CultureInfo? MessageCulture { get; set; }

    /// <summary>File with message texts from Export-EVXProviderMessage. It is used for messages that Windows does not have here, or not in the language of MessageCulture. The portable reader has no other messages.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Input")]
    [FileSystemPath]
    public string? MessageFile { get; set; }

    private EventMessageFile? _messageFile;

    private EventMessageFile? OpenMessageFile() => MessageFile == null ? null : _messageFile ??= EventMessageFile.Open(MessageFile);

    /// <summary>Language of messages that don't exist in MessageCulture. By default, the language of PowerShell.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    public CultureInfo? FallbackMessageCulture { get; set; } = CultureInfo.CurrentUICulture;

    /// <summary>Reads oldest matches first.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "Store")]
    public SwitchParameter Oldest { get; set; }

    /// <summary>Groups stored events into an hourly, daily, weekly, or monthly report.</summary>
    [Parameter(ParameterSetName = "Store")]
    public EventStoreSummaryPeriod? SummaryPeriod { get; set; }

    /// <summary>Looks up the names of IP addresses.</summary>
    [Parameter(ParameterSetName = "Type")]
    public SwitchParameter ResolveDns { get; set; }

    /// <summary>
    /// SQLite file that preserves Group Policy names and identity history across report runs.
    /// This is available only with <c>-Type GroupPolicyDirectoryAudit</c> and never performs directory discovery.
    /// </summary>
    [Parameter(ParameterSetName = "Type")]
    [FileSystemPath]
    public string? ContextStorePath { get; set; }

    /// <summary>Caller-authorized partition used to resolve non-shareable imported Group Policy context. Requires <c>ContextStorePath</c>.</summary>
    [Parameter(ParameterSetName = "Type")]
    public string? ContextAuthorization { get; set; }

    /// <summary>Remote query credential.</summary>
    [Credential]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Definition")]
    public PSCredential? Credential { get; set; }

    /// <summary>Remote Windows Event Log authentication package.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Log")]
    [Parameter(ParameterSetName = "Definition")]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Report title.</summary>
    [Parameter]
    public string? Title { get; set; }

    /// <summary>Self-contained interactive HTML output path. An existing file is replaced.</summary>
    [Parameter]
    [FileSystemPath]
    public string? HtmlPath { get; set; }

    /// <summary>Excel workbook output path.</summary>
    [Parameter]
    [FileSystemPath]
    public string? ExcelPath { get; set; }

    /// <summary>CSV file to create. A .metadata.json file beside it says what was read. Use a .zip path when the report has several event types.</summary>
    [Parameter]
    [FileSystemPath]
    public string? CsvPath { get; set; }

    /// <summary>Event store to save the events in.</summary>
    [Parameter]
    [FileSystemPath]
    public string? StorePath { get; set; }

    /// <summary>Returns a responsive transport-neutral email package for Mailozaurr.</summary>
    [Parameter]
    public SwitchParameter EmailPackage { get; set; }

    /// <para>Leaves out names, addresses and other values, or replaces them with others, before a report is shared. StorePath still gets the original events.</para>
    [Parameter]
    public EventReportPrivacyOptions? Privacy { get; set; }

    /// <para>Key of at least 32 bytes for the Privacy policy's keyed fields. Keep the key outside reports and bundles.</para>
    [Parameter]
    public byte[]? PseudonymizationKey { get; set; }

    /// <summary>Opens generated files with the registered desktop applications.</summary>
    [Parameter]
    public SwitchParameter Open { get; set; }

    /// <summary>Also returns the report object.</summary>
    [Parameter]
    public SwitchParameter PassThru { get; set; }

    /// <summary>Optional exact transport or compiled semantic occurrence grouping.</summary>
    [Parameter]
    public EventDuplicateMode DuplicateMode { get; set; }

    /// <summary>Maximum separation for compiled semantic causal-identifier grouping.</summary>
    [Parameter]
    public TimeSpan OccurrenceWindow { get; set; } = TimeSpan.FromSeconds(10);

    /// <summary>Maximum observations accepted by one occurrence grouping operation.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumOccurrenceObservations { get; set; } = 100000;

    /// <summary>Maximum occurrence groups retained.</summary>
    [Parameter]
    [ValidateRange(1, int.MaxValue)]
    public int MaximumOccurrenceGroups { get; set; } = 25000;

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        _paths.AddRange(Path);
        if (ParameterSetName == "Input" && InputObject != null) {
            object value = PowerShellEventInput.Unwrap(InputObject)!;
            if (value is FileInfo file) {
                _paths.Add(file.FullName);
                return Task.CompletedTask;
            }
            if (value is EventReportRow) {
                throw new PSArgumentException("Rows of an event store can't be piped here. Use Show-EVXEvent -FromStore, which takes the same filters.", nameof(InputObject));
            }
            if (!string.IsNullOrWhiteSpace(StorePath) && !_warnedAboutFields && PowerShellEventInput.LacksFields(value)) {
                _warnedAboutFields = true;
                WriteWarning("The events were read without their fields, so the store keeps them without fields too, and storing the same events again with fields adds them twice. Add -ReadMode StructuredDataAndMessage to Get-EVXEvent.");
            }
            _input.Add(value);
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task EndProcessingAsync() {
        ValidateContextAuthorizationSelection();
        if (_paths.Count == 0) {
            // An empty pipeline never reaches the step that collects them.
            _paths.AddRange(Path);
        }
        if (_paths.Count == 0 && MyInvocation.ExpectingInput && ParameterSetName is "Type" or "Definition") {
            // Without a file these read the logs of this computer, which is not what was piped.
            throw new PSArgumentException("The pipeline gave no saved log. Pipe files from Get-ChildItem, or use -Path.", nameof(Path));
        }
        if (_paths.Count > 0) { Path = PowerShellEventFiles.Expand(SessionState, _paths.ToArray(), nameof(Path)); }
        bool readsPipedFiles = ParameterSetName == "Input" && Path.Length > 0;
        if (readsPipedFiles && _input.Count > 0) {
            throw new PSArgumentException("Pipe either files or events, not both.", nameof(InputObject));
        }
        if (MessageFile != null && _input.Count > 0) {
            throw new PSArgumentException("The piped events already have their messages. Use -MessageFile with files, or with Get-EVXEvent.", nameof(MessageFile));
        }
        new OutputFileGuard()
            .Input("-Path", Path)
            .Input("-Definition", PowerShellEventPredicateAdapter.GetFile(Definition))
            .Input("-Where", PowerShellEventPredicateAdapter.GetFile(Where))
            .Input("-MessageFile", MessageFile)
            .Store("-FromStore", FromStore)
            .Store("-ContextStorePath", ContextStorePath)
            .Store("-StorePath", StorePath)
            .Output("-HtmlPath", HtmlPath)
            .Output("-ExcelPath", ExcelPath)
            .CsvOutput("-CsvPath", CsvPath)
            .Validate();
        if (Privacy == null && PseudonymizationKey != null) {
            throw new PSArgumentException("PseudonymizationKey requires a Privacy policy.");
        }
        if (Privacy != null) {
            EventReportPrivacy.Apply(EventReportEngine.CreateStored(Array.Empty<EventReportRow>(),
                new[] { EventReportSectionSchema.CreateGeneric() }), Privacy, PseudonymizationKey, CancelToken);
        }
        EventOccurrenceOptions? occurrenceOptions = null;
        if (DuplicateMode != EventDuplicateMode.None) {
            if (!Enum.IsDefined(typeof(EventDuplicateMode), DuplicateMode)) {
                throw new PSArgumentException(
                    $"DuplicateMode '{DuplicateMode}' is not defined.",
                    nameof(DuplicateMode));
            }
            occurrenceOptions = new EventOccurrenceOptions {
                Mode = DuplicateMode,
                Window = OccurrenceWindow,
                MaximumObservations = MaximumOccurrenceObservations,
                MaximumGroups = MaximumOccurrenceGroups
            };
            EventOccurrenceEngine.ValidateOptions(occurrenceOptions);
        }
        if (SummaryPeriod.HasValue && !string.IsNullOrWhiteSpace(StorePath)) {
            throw new PSArgumentException(
                "SummaryPeriod and StorePath cannot be combined because derived summary rows are not durable event history. " +
                "Store source events first, then render summaries from that store.",
                nameof(StorePath));
        }
        if (occurrenceOptions != null && !string.IsNullOrWhiteSpace(StorePath)) {
            throw new PSArgumentException(
                "Occurrence rows are derived output and cannot be written into event history. Store source events instead.",
                nameof(StorePath));
        }
        EventReport report;
        long scanLimit = MaxEventsScanned;
        EventAggregationResult? aggregation = null;
        if (ParameterSetName == "Input" && !readsPipedFiles) {
            if (_input.Count == 1 && _input[0] is EventReport snapshot) {
                report = string.IsNullOrWhiteSpace(Title) ? snapshot : snapshot.WithTitle(Title!);
            } else if (_input.Count == 1 && _input[0] is EventAggregationResult aggregationResult) {
                aggregation = aggregationResult;
                report = EventAggregationReportFactory.Create(aggregationResult, Title);
            } else {
                // Events don't say whether their logs were read to the end, and a warning about it doesn't reach this command.
                report = EventReportEngine.Create(_input, Title, coverage: null, EventReportEngine.SuppliedEventsDiagnostic);
            }
        } else if (ParameterSetName == "Store") {
            if (Type.Length > 0 && Definition != null) {
                throw new PSArgumentException(
                    "Type and Definition are mutually exclusive when reading stored reports.",
                    nameof(Definition));
            }
            EventDefinition? storedDefinition = ResolveStoredDefinition(Definition);
            EventPredicateBuilder? storedBuilder = storedDefinition != null
                ? EventPredicateBuilder.ForDefinition(storedDefinition)
                : StoredEventPredicate.BuilderFor(Type);
            IReadOnlyList<string>? storedDefinitionNames = ResolveStoredDefinitionNames(
                Definition,
                storedDefinition);
            var store = new EventStore(FromStore!);
            EventPredicate? storedPredicate = await StoredEventPredicate.ResolveAsync(
                store, Where, storedDefinitionNames, storedBuilder, CancelToken).ConfigureAwait(false);
            var query = new EventStoreQuery {
                Types = Type.Length == 0 ? null : Type,
                DefinitionNames = storedDefinitionNames,
                DefinitionSchemas = storedDefinition == null
                    ? null
                    : new[] { EventReportSectionSchema.FromDefinition(storedDefinition) },
                StartTime = StartTime,
                EndTime = EndTime,
                TimePeriod = TimePeriod,
                EventIds = EventId,
                RecordIds = EventRecordId,
                SourceComputers = SourceComputer,
                SourceLogs = LogName.Length == 0 ? null : LogName,
                Providers = ProviderName,
                Predicate = storedPredicate,
                MaxEvents = MaxEvents,
                Oldest = Oldest.IsPresent
            };
            if (MyInvocation.BoundParameters.ContainsKey(nameof(MaxEventsScanned))) {
                query.MaxCandidates = MaxEventsScanned;
            }
            scanLimit = query.MaxCandidates;
            report = SummaryPeriod.HasValue
                ? await store.CreateSummaryReportAsync(query, SummaryPeriod.Value, Title, CancelToken).ConfigureAwait(false)
                : await store.ReadReportAsync(query, Title, CancelToken).ConfigureAwait(false);
        } else if (!string.IsNullOrWhiteSpace(ContextStorePath)) {
            ValidateGroupPolicyContextSelection();
            var query = new GroupPolicyAuditQuery {
                ContextStore = new SqliteEventContextStore(ContextStorePath!),
                AuthorizationContext = ContextAuthorization,
                Paths = Path.Length == 0 ? null : Path,
                MachineNames = Collector ?? MachineName,
                CollectorLogName = Collector == null ? null : "ForwardedEvents",
                StartTime = StartTime,
                EndTime = EndTime,
                TimePeriod = TimePeriod,
                MaxEvents = MaxEvents,
                MaxCandidates = MaxEventsScanned,
                MaxConcurrency = MaxConcurrency,
                MessageCulture = MessageCulture,
                MessageFile = OpenMessageFile(),
                FallbackMessageCulture = FallbackMessageCulture,
                Oldest = true,
                Credential = Credential?.GetNetworkCredential(),
                Authentication = Authentication
            };
            report = await GroupPolicyAuditReportEngine.QueryAsync(query, Title, CancelToken)
                .ConfigureAwait(false);
        } else {
            EventReportRequest request;
            if (ParameterSetName == "Type") {
                request = EventReportRequest.ForTypes(Type);
                request.Paths = Path.Length == 0 ? null : Path;
            } else if (ParameterSetName == "Definition") {
                object? definitionValue = PowerShellEventInput.Unwrap(Definition);
                EventDefinition definition = definitionValue switch {
                    EventDefinition typed => typed,
                    string path => EventDefinition.Load(path),
                    _ => throw new PSArgumentException("Definition must be an EventDefinition instance or a JSON file path.", nameof(Definition))
                };
                request = EventReportRequest.ForDefinition(definition);
                request.Paths = Path.Length == 0 ? null : Path;
            } else if (ParameterSetName == "Path" || readsPipedFiles) {
                request = EventReportRequest.ForFiles(Path);
            } else {
                request = EventReportRequest.ForLog(LogName[0]);
                if (LogName.Length > 1 || LogName.Any(WildcardPattern.ContainsWildcardCharacters)) { request.LogNames = LogName; }
            }
            request.EventIds = EventId;
            request.RecordIds = EventRecordId;
            request.MachineNames = MachineName;
            request.Collectors = Collector;
            request.StartTime = StartTime;
            request.EndTime = EndTime;
            request.TimePeriod = TimePeriod;
            request.MaxEvents = MaxEvents;
            request.MaxCandidates = MaxEventsScanned;
            request.MaxConcurrency = MaxConcurrency;
            request.MessageCulture = MessageCulture;
            request.MessageFile = OpenMessageFile();
            request.FallbackMessageCulture = FallbackMessageCulture;
            request.Oldest = Oldest.IsPresent;
            request.ResolveDns = ResolveDns.IsPresent;
            request.Credential = Credential?.GetNetworkCredential();
            request.Authentication = Authentication;
            request.Title = Title;
            EventPredicateBuilder? requestBuilder = request.Definition != null
                ? EventPredicateBuilder.ForDefinition(request.Definition)
                : request.Types != null && request.Types.Count > 0
                    ? EventPredicateBuilder.ForTypes(request.Types)
                    : null;
            request.Predicate = PowerShellEventPredicateAdapter.Resolve(
                Where,
                nameof(Where),
                requestBuilder);
            report = await EventReportEngine.QueryAsync(request, CancelToken).ConfigureAwait(false);
        }
        if (ParameterSetName != "Input" || readsPipedFiles) {
            foreach (EventReportCoverage failed in report.Coverage.Where(static source => !source.Succeeded)) {
                string source = Path.Length > 0 ? failed.LogName
                    : $"{failed.LogName} on {(string.IsNullOrWhiteSpace(failed.MachineName) ? Environment.MachineName : failed.MachineName)}";
                WriteWarning($"{source} could not be read, so its events are missing. {(failed.Detail.Length > 0 ? failed.Detail : failed.Status)}".TrimEnd());
            }
        }

        // A store also reports that -MaxEvents ended the search, which is what was asked for.
        if (report.ScanLimitReached && ParameterSetName != "Input" && scanLimit > 0 &&
            (string.IsNullOrWhiteSpace(FromStore) || report.EventsScanned >= scanLimit)) {
            WriteWarning($"The limit of {scanLimit} checked events was reached, so matching events may be missing.");
        }

        EventOccurrenceResult? occurrences = null;
        if (occurrenceOptions != null) {
            if (aggregation != null || SummaryPeriod.HasValue) {
                throw new PSArgumentException(
                    "DuplicateMode applies to source observations before aggregation or stored summaries, not to already-derived rows.",
                    nameof(DuplicateMode));
            }
            EventReport sourceReport = report;
            occurrences = EventOccurrenceEngine.Group(sourceReport.Rows, occurrenceOptions);
            report = EventOccurrenceReportFactory.Create(occurrences, sourceReport, Title);
            occurrences = EventOccurrenceReportFactory.ComposeSourceCompleteness(occurrences, sourceReport);
        }

        if (!string.IsNullOrWhiteSpace(StorePath) && aggregation != null) {
            throw new PSArgumentException(
                "Aggregation rows are derived output and cannot be written into event history. Store source events instead.",
                nameof(StorePath));
        }

        EventReport historyReport = report;
        if (Privacy != null) {
            report = EventReportPrivacy.Apply(report, Privacy, PseudonymizationKey, CancelToken);
            aggregation = null;
        }
        bool hasDestination = !string.IsNullOrWhiteSpace(HtmlPath) ||
                              !string.IsNullOrWhiteSpace(ExcelPath) ||
                              !string.IsNullOrWhiteSpace(CsvPath) ||
                              !string.IsNullOrWhiteSpace(StorePath) ||
                              EmailPackage.IsPresent;
        string? htmlPath = HtmlPath;
        if (!hasDestination && !PassThru.IsPresent) {
            htmlPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"EventViewerX-{DateTime.Now:yyyyMMdd-HHmmss}.html");
        }
        if (!string.IsNullOrWhiteSpace(htmlPath)) {
            string saved;
            if (aggregation != null) {
                saved = EventAggregationHtmlRenderer.Save(aggregation, htmlPath!, Title);
                if (Open.IsPresent || !hasDestination) {
                    Process.Start(new ProcessStartInfo(saved) { UseShellExecute = true });
                }
            } else {
                saved = EventReportHtmlRenderer.Save(report, htmlPath!, Open.IsPresent || !hasDestination);
            }
            WriteObject(saved);
        }
        if (!string.IsNullOrWhiteSpace(ExcelPath)) {
            string saved = aggregation == null
                ? EventReportExcelRenderer.Save(report, ExcelPath!)
                : EventAggregationExcelRenderer.Save(aggregation, ExcelPath!, Title);
            if (Open.IsPresent) {
                Process.Start(new ProcessStartInfo(saved) { UseShellExecute = true });
            }
            WriteObject(saved);
        }
        if (!string.IsNullOrWhiteSpace(CsvPath)) {
            string saved = EventReportCsvRenderer.Save(report, CsvPath!);
            if (Open.IsPresent) {
                Process.Start(new ProcessStartInfo(saved) { UseShellExecute = true });
            }
            WriteObject(saved);
        }
        if (!string.IsNullOrWhiteSpace(StorePath)) {
            var store = new EventStore(StorePath!);
            EventStoreWriteResult stored = await store.WriteAsync(historyReport, cancellationToken: CancelToken).ConfigureAwait(false);
            WriteVerbose($"Stored {stored.Inserted} new rows and skipped {stored.Duplicates} duplicates.");
            WriteObject(store.Path);
        }
        if (EmailPackage.IsPresent) {
            WriteObject(await EventReportEmailRenderer.RenderAsync(report).ConfigureAwait(false));
        }
        if (PassThru.IsPresent) {
            WriteObject(Privacy != null ? report : occurrences ?? (object?)aggregation ?? report);
        }
    }

    private void ValidateGroupPolicyContextSelection() {
        if (Collector != null && MachineName != null) {
            throw new PSArgumentException(
                "-Collector and -MachineName cannot be used together with ContextStorePath. Use -Collector for ForwardedEvents or -MachineName for direct source queries.");
        }
        if (Type.Length != 1 || Type[0] != EventType.GroupPolicyDirectoryAudit) {
            throw new PSArgumentException(
                "ContextStorePath requires exactly -Type GroupPolicyDirectoryAudit so the persistent context engine owns the complete Group Policy directory-audit timeline.",
                nameof(ContextStorePath));
        }
        if (Where != null || ResolveDns.IsPresent || EventRecordId?.Length > 0) {
            throw new PSArgumentException(
                "ContextStorePath cannot be combined with Where, ResolveDns, or EventRecordId because persistent Group Policy context requires the complete selected timeline.",
                nameof(ContextStorePath));
        }
    }

    private void ValidateContextAuthorizationSelection() {
        if (!string.IsNullOrWhiteSpace(ContextAuthorization) && string.IsNullOrWhiteSpace(ContextStorePath)) {
            throw new PSArgumentException(
                "ContextAuthorization requires ContextStorePath because authorization applies only to persistent Group Policy context.",
                nameof(ContextAuthorization));
        }
    }

    private static EventDefinition? ResolveStoredDefinition(object? definition) {
        if (definition == null) {
            return null;
        }
        object value = PowerShellEventInput.Unwrap(definition)!;
        return value switch {
            EventDefinition typed => typed,
            string path when File.Exists(path) => EventDefinition.Load(path),
            string stableName when !string.IsNullOrWhiteSpace(stableName) => null,
            _ => throw new PSArgumentException(
                "Stored Definition must be a stable definition name, EventDefinition instance, or JSON file path.",
                nameof(Definition))
        };
    }

    private static IReadOnlyList<string>? ResolveStoredDefinitionNames(
        object? definition,
        EventDefinition? resolvedDefinition) {

        if (definition == null) {
            return null;
        }
        if (resolvedDefinition != null) {
            return new[] { resolvedDefinition.Name };
        }
        object value = PowerShellEventInput.Unwrap(definition)!;
        return new[] { ((string)value).Trim() };
    }
}

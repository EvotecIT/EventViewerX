using System.Globalization;

namespace PSEventViewer;

/// <summary>Exports events to CSV, JSON Lines, XML or EVTX.</summary>
/// <para>Reads live logs, remote logs and saved files, and writes straight to the destination without creating an object per event, so large logs need little memory. The destination appears only when the export is complete: a cancelled or failed export does not replace an existing file.</para>
/// <example>
///   <summary>Export a complete EVTX file as JSON Lines with English messages</summary>
///   <code>Export-EVXEvent -Path C:\Logs\Security.evtx -OutputPath C:\Exports\Security.jsonl -Format JsonLines -MessageCulture en-US</code>
///   <para>Writes one JSON object per line and event.</para>
/// </example>
/// <example>
///   <summary>Export only core metadata at maximum throughput</summary>
///   <code>Export-EVXEvent -Path C:\Logs\System.evtx -OutputPath C:\Exports\System.csv -Format Csv -ReadMode Metadata</code>
///   <para>Skips provider messages, XML, and payload parsing while writing a stable CSV schema.</para>
/// </example>
/// <example>
///   <summary>Export filtered raw event XML</summary>
///   <code>Export-EVXEvent -Path C:\Logs\Application.evtx -OutputPath C:\Exports\Errors.xml -Format Xml -XPath "*[System[Level=2]]"</code>
///   <para>Writes matching native event XML fragments inside one well-formed Events document.</para>
/// </example>
/// <example>
///   <summary>Export English messages directly from a remote Security log</summary>
///   <code>Export-EVXEvent -LogName Security -MachineName DC1 -OutputPath C:\Exports\DC1-Security.jsonl -Format JsonLines -ReadMode Full -MessageCulture en-US</code>
///   <para>Reads the events over the network and writes them straight to the file.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md">Show-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Watch-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md">Measure-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[OutputType(typeof(EventExportResult))]
[Cmdlet(
    VerbsData.Export,
    "EVXEvent",
    DefaultParameterSetName = "Path",
    SupportsShouldProcess = true)]
public sealed class CmdletExportEVXEvent : PSCmdlet {
    private readonly CancellationTokenSource _cancellation = new();
    private readonly List<string> _paths = new();
    private bool _hasInput;
    private readonly ConcurrentQueue<ErrorRecord>
        _structuredFailures = new();

    /// <summary>
    /// Path to an offline log accepted by the Windows Event Log API. EVTX is the validated format.
    /// </summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true, ParameterSetName = "Path")]
    [Alias("LiteralPath", "PSPath")]
    [Selection]
    public string[] Path { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Local or remote Windows event channel name.
    /// </summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Channel")]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    [Selection]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Registered provider names or wildcard patterns. With LogName only their events in these logs are exported.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Provider")]
    [Parameter(ParameterSetName = "Channel")]
    [Alias("Source", "Provider")]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    [Selection]
    public string[] ProviderName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Complete QueryList XML for a direct multi-channel or multi-file export.
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ParameterSetName = "Xml")]
    [XmlText]
    public string FilterXml { get; set; } = null!;

    /// <summary>
    /// Remote computer name. Omit to export the local channel.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Xml")]
    [Parameter(ParameterSetName = "Provider")]
    [Alias("ComputerName", "Cn", "ServerName")]
    [Selection(LeaveOutTo = "use this computer")]
    public string? MachineName { get; set; }

    /// <summary>Credentials for a remote channel export.</summary>
    [Credential]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Xml")]
    [Parameter(ParameterSetName = "Provider")]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package for a remote channel export.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Xml")]
    [Parameter(ParameterSetName = "Provider")]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>
    /// Destination path. The parent directory must already exist.
    /// </summary>
    [Parameter(Mandatory = true, Position = 1)]
    [FileSystemPath]
    public string OutputPath { get; set; } = null!;

    /// <summary>
    /// Direct streaming format written by the native engine. Without it, the extension of OutputPath decides: .csv, .xml and
    /// .evtx give these formats, and everything else gives JSON Lines.
    /// </summary>
    [Parameter]
    public EventExportFormat Format { get; set; } = EventExportFormat.JsonLines;

    /// <summary>
    /// How much of each event goes into CSV or JSON Lines. XML always has the complete event and ignores this.
    /// </summary>
    [Parameter]
    public EventReadMode ReadMode { get; set; } = EventReadMode.Full;

    /// <summary>
    /// Native Windows event XPath expression. The default selects every record.
    /// </summary>
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Alias("XPath")]
    [Selection]
    public string? FilterXPath { get; set; }

    /// <summary>Filter from New-EVXFilter.</summary>
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection]
    public EventFilter? Filter { get; set; }

    /// <summary>Event identifiers selected natively.</summary>
    [Alias("Id")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>Event levels selected natively.</summary>
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [WholeNumbers(AcceptsNames = true)]
    [Selection]
    public EventViewerX.Level[]? Level { get; set; }

    /// <summary>Absolute beginning of the event time range.</summary>
    [Alias("DateFrom")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Absolute end of the event time range.</summary>
    [Alias("DateTo")]
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>Named relative time range, such as LastHour or CurrentDay.</summary>
    [Parameter(ParameterSetName = "Path")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>
    /// Returns records from oldest to newest.
    /// </summary>
    [Parameter]
    public SwitchParameter Oldest { get; set; }

    /// <summary>
    /// Maximum number of records written. Zero writes every match.
    /// </summary>
    [Parameter]
    [ValidateRange(0, long.MaxValue)]
    public long MaxEvents { get; set; }

    /// <summary>
    /// Maximum time for remote RPC probing, worker admission, and session establishment.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Xml")]
    [Parameter(ParameterSetName = "Provider")]
    [Alias("SessionTimeoutMs")]
    [ValidateRange(1, int.MaxValue)]
    public int RemoteConnectionTimeoutMilliseconds { get; set; } = 5000;

    /// <summary>
    /// Longest time to wait for the next events of a remote computer. Zero waits without a limit.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Xml")]
    [Parameter(ParameterSetName = "Provider")]
    [ValidateRange(0, int.MaxValue)]
    public int RemoteReadTimeoutMilliseconds { get; set; }

    /// <summary>
    /// How many events of a remote computer may wait in memory to be written.
    /// </summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Xml")]
    [Parameter(ParameterSetName = "Provider")]
    [ValidateRange(1, 4096)]
    public int BufferCapacity { get; set; } = 64;

    /// <summary>
    /// Language of the messages and display names, such as de-DE. The default is en-US.
    /// </summary>
    [Parameter]
    public CultureInfo? MessageCulture { get; set; } =
        CultureInfo.GetCultureInfo("en-US");

    /// <summary>
    /// Returns the messages of remote events exactly as the remote computer writes them. By default this computer writes
    /// them when both computers write the same text, which saves a network round trip per event. The first events of every
    /// kind and one in 256 after that are compared, and kinds that differ keep the remote text. Codes such as %%1936 that
    /// the remote computer can't name are named. Local sources ignore this option.
    /// </summary>
    [Parameter]
    public SwitchParameter RemoteMessageText { get; set; }

    /// <summary>File with message texts from Export-EVXProviderMessage. It is used for messages that Windows does not have here, or not in the language of MessageCulture. The portable reader has no other messages.</summary>
    [Parameter]
    [FileSystemPath]
    public string? MessageFile { get; set; }

    private EventMessageFile? _messageFile;

    private EventMessageFile? OpenMessageFile() => MessageFile == null ? null : _messageFile ??= EventMessageFile.Open(MessageFile);

    /// <summary>
    /// Culture used when provider resources do not contain MessageCulture.
    /// </summary>
    [Parameter]
    public CultureInfo? FallbackMessageCulture { get; set; } =
        CultureInfo.CurrentUICulture;

    /// <summary>
    /// Replaces an existing destination only after the new export completes successfully.
    /// </summary>
    [Parameter]
    public SwitchParameter Force { get; set; }

    /// <summary>
    /// Skips the final SHA-256 pass. Use this for maximum throughput when another system
    /// already provides integrity validation.
    /// </summary>
    [Parameter]
    public SwitchParameter SkipHash { get; set; }

    /// <summary>
    /// Archives provider resources in the adjacent LocaleMetaData directory so messages
    /// can be rendered on computers where the original providers are not installed.
    /// Keep that directory alongside the exported EVTX when copying it.
    /// </summary>
    [Parameter]
    public SwitchParameter ArchiveResources { get; set; }

    /// <summary>
    /// Allows a structured QueryList export to continue when one path cannot be evaluated.
    /// </summary>
    [Parameter(ParameterSetName = "Xml")]
    public SwitchParameter TolerateQueryErrors { get; set; }

    /// <inheritdoc />
    protected override void ProcessRecord() {
        _hasInput = true;
        _paths.AddRange(Path);
    }

    private void Export() {
        if (!MyInvocation.BoundParameters.ContainsKey(nameof(Format))) {
            Format = System.IO.Path.GetExtension(OutputPath).ToLowerInvariant() switch {
                ".csv" => EventExportFormat.Csv,
                ".xml" => EventExportFormat.Xml,
                ".evtx" => EventExportFormat.Evtx,
                _ => Format
            };
        }
        if (Format == EventExportFormat.Evtx && MaxEvents > 0) {
            throw new PSArgumentException("Windows writes every matching event into an EVTX file, so MaxEvents can't be used with it. Narrow the filter, for example with StartTime, or use another format.");
        }
        if (Format != EventExportFormat.Evtx &&
            ArchiveResources) {
            throw new PSArgumentException(
                "ArchiveResources is only valid with Format Evtx.");
        }
        new OutputFileGuard()
            .Input("-Path", ParameterSetName == "Path" ? ResolvePaths() : null)
            .QueryInput("-FilterXml", ParameterSetName == "Xml" ? FilterXml : null)
            .Input("-MessageFile", MessageFile)
            .Output("-OutputPath", OutputPath)
            .Validate();
        string source = ParameterSetName switch {
            "Channel" => string.IsNullOrWhiteSpace(MachineName)
                ? string.Join(", ", LogName)
                : $"{MachineName}\\{string.Join(", ", LogName)}",
            "Provider" => string.Join(", ", ProviderName),
            "Xml" => "QueryList XML",
            _ => string.Join(", ", _paths)
        };
        if (!ShouldProcess(OutputPath, $"Export events from '{source}'")) {
            return;
        }

        EventLogBatchQuery batch = EventQueryPlanner.CreateBatch(
            CreateQueryDefinition(),
            _cancellation.Token);
        EventExportResult result = Format == EventExportFormat.Evtx
            ? ExportNativeBatch(batch)
            : EventLogExporter.ExportBatch(
                batch,
                OutputPath,
                Format,
                Force.IsPresent,
                _cancellation.Token,
                computeSha256: !SkipHash.IsPresent);
        WriteStructuredFailures();
        WriteObject(result);
    }

    private EventQueryDefinition CreateQueryDefinition() {
        if (Filter != null &&
            (new[] { nameof(EventId), nameof(Level), nameof(StartTime), nameof(EndTime), nameof(TimePeriod) }
                .Any(MyInvocation.BoundParameters.ContainsKey) || ParameterSetName == "Channel" && ProviderName.Length > 0)) {
            throw new PSArgumentException(
                "Filter cannot be combined with EventId, ProviderName, Level, StartTime, EndTime, or TimePeriod.");
        }
        if (ParameterSetName == "Provider" &&
            (Filter?.ProviderNames?.Count ?? 0) > 0) {
            throw new PSArgumentException(
                "ProviderName already defines the provider source in the Provider parameter set; Filter.ProviderNames must be empty.");
        }
        (DateTime? start, DateTime? end) =
            EventTimeRange.Resolve(StartTime, EndTime, TimePeriod);
        var definition = new EventQueryDefinition {
            LogNames = ParameterSetName == "Channel" ? LogName : null,
            ProviderNames = ParameterSetName == "Provider" ? ProviderName : null,
            Paths = ParameterSetName == "Path" ? ResolvePaths() : null,
            QueryXml = ParameterSetName == "Xml" ? FilterXml : null,
            MachineNames = ParameterSetName == "Path"
                ? null
                : new[] { MachineName },
            Filter = ParameterSetName == "Xml"
                ? null
                : Filter ?? new EventFilter {
                    EventIds = EventId,
                    ProviderNames = ParameterSetName == "Channel" && ProviderName.Length > 0 ? ProviderName : null,
                    Levels = Level?.Select(static value => (byte)value).ToArray(),
                    StartTime = start,
                    EndTime = end
                },
            FilterXPath = FilterXPath,
            TolerateQueryErrors = TolerateQueryErrors.IsPresent,
            Options = new EventLogQueryOptions {
                Oldest = Oldest.IsPresent,
                ReadMode = ReadMode,
                MaxEvents = MaxEvents,
                Credential = Credential?.GetNetworkCredential(),
                Authentication = Authentication,
                MessageCulture = MessageCulture,
                RemoteMessageText = RemoteMessageText,
                MessageFile = OpenMessageFile(),
                FallbackMessageCulture = FallbackMessageCulture,
                RemoteConnectionTimeoutMilliseconds =
                    RemoteConnectionTimeoutMilliseconds,
                RemoteReadTimeoutMilliseconds =
                    RemoteReadTimeoutMilliseconds,
                BufferCapacity = BufferCapacity,
                ContinueOnError = TolerateQueryErrors.IsPresent,
                FailureHandler = QueueQueryFailure
            }
        };
        return definition;
    }

    private EventExportResult ExportNativeBatch(
        EventLogBatchQuery batch) {

        if (batch.ChannelQueries.Count != 0 ||
            batch.FileQueries.Count != 0 ||
            batch.StructuredQueries.Count != 1) {
            throw new PSNotSupportedException(
                "Windows can write one native EVTX only from one native query session. " +
                "Narrow the source to one machine/query, export each source separately, " +
                "or choose Csv, JsonLines, or Xml.");
        }
        EventLogStructuredQuery query = batch.StructuredQueries[0];
        query.FailureHandler = QueueQueryFailure;
        return EventLogExporter.ExportStructured(
            query,
            OutputPath,
            Format,
            Force.IsPresent,
            _cancellation.Token,
            computeSha256: !SkipHash.IsPresent,
            archiveResources: ArchiveResources.IsPresent);
    }

    private void QueueQueryFailure(EventLogQueryFailure failure) {
        _structuredFailures.Enqueue(EventReadError.ForSource(failure.Exception, "EVXExportQuerySourceFailed", failure.Source, failure.MachineName));
    }

    private void WriteStructuredFailures() {
        while (_structuredFailures.TryDequeue(
                   out ErrorRecord? failure)) {
            WriteError(failure);
        }
    }

    private string[] ResolvePaths() => PowerShellEventFiles.Expand(SessionState, _paths, nameof(Path));

    /// <inheritdoc />
    protected override void StopProcessing() {
        _cancellation.Cancel();
        base.StopProcessing();
    }

    /// <inheritdoc />
    protected override void EndProcessing() {
        try {
            // An empty pipeline asks for nothing.
            if (_hasInput) { Export(); }
        } catch (Exception exception) when (EventReadError.ForCommand(exception, OutputPath) != null) {
            ThrowTerminatingError(EventReadError.ForCommand(exception, OutputPath)!);
        } finally {
            _cancellation.Dispose();
        }
    }
}

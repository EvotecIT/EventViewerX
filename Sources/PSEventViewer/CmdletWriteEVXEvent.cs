using System.ComponentModel;

namespace PSEventViewer;

/// <summary>Writes events to a classic event log, or as events of a registered provider.</summary>
/// <para>Classic events need a registered source, see New-EVXSource. For events of a provider, the values are checked against its definition before anything is written; they can be given by position, by name or as an object. Classic messages and -Data values can be piped, and all piped events use one connection.</para>
/// <example>
///   <summary>Write a package-managed event by friendly name</summary>
///   <prefix>PS> </prefix>
///   <code>Write-EVXEvent -ProviderName Contoso.Scanner -EventName ScanCompleted -Data @{ FindingCount = 7; ComputerName = $env:COMPUTERNAME }</code>
///   <para>Maps values to the manifest's canonical order by field name and writes the event.</para>
/// </example>
/// <example>
///   <summary>Write many classic events through one connection</summary>
///   <prefix>PS> </prefix>
///   <code>Get-Content .\import.log | Write-EVXEvent -LogName Application -ProviderName Contoso-App -Id 1000</code>
///   <para>Checks the source and opens the log once, then writes one event per line.</para>
/// </example>
/// <example>
///   <summary>Correlate events of one operation</summary>
///   <prefix>PS> </prefix>
///   <code>$activity = New-Guid; Write-EVXEvent -ProviderName Contoso.Scanner -EventName ScanCompleted -Data @{ FindingCount = 7; ComputerName = $env:COMPUTERNAME } -ActivityId $activity</code>
///   <para>Get-EVXEvent returns the same value in the ActivityId property.</para>
/// </example>
/// <example>
///   <summary>Write any registered provider by identifier</summary>
///   <prefix>PS> </prefix>
///   <code>Write-EVXEvent -ProviderName Microsoft-Windows-PowerShell -Id 45090 -Payload Workflow, Running</code>
///   <para>Uses the positional compatibility surface for an existing Windows provider.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Write-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXProviderPackage.md">New-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXProviderPackage.md">Install-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXProviderPackage.md">Uninstall-EVXProviderPackage</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXProviderDefinition.md">Test-EVXProviderDefinition</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Custom-Providers.md">Custom provider guide</seealso>
[Cmdlet(
    VerbsCommunications.Write,
    "EVXEvent",
    DefaultParameterSetName = "ByIdPayload",
    SupportsShouldProcess = true,
    ConfirmImpact = ConfirmImpact.Medium)]
[Alias("Write-EVXEntry")]
[OutputType(typeof(ManifestEventWriteResult))]
public sealed class CmdletWriteEVXEvent : PSCmdlet, IDisposable {
    private ResolvedManifestEventWriter? _namedWriter;
    private ClassicEventWriter? _classicWriter;
    private bool? _sourceExists;
    private bool _missingListenerReported;

    /// <summary>
    /// <para>Name of a registered local manifest event provider.</para>
    /// </summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ByIdPayload")]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ByIdData")]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "ByNameData")]
    [Parameter(Mandatory = true, Position = 1, ParameterSetName = "Classic")]
    [Alias("Source", "Provider")]
    [ValidateNotNullOrEmpty]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    public string ProviderName { get; set; } = null!;

    /// <summary>
    /// <para>Event identifier declared by the provider manifest.</para>
    /// </summary>
    [Alias("EventId")]
    [Parameter(
        Mandatory = true,
        Position = 1,
        ParameterSetName = "ByIdPayload")]
    [Parameter(
        Mandatory = true,
        Position = 1,
        ParameterSetName = "ByIdData")]
    [Parameter(
        Mandatory = true,
        Position = 2,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Classic")]
    [ValidateRange(0, ushort.MaxValue)]
    public int Id { get; set; }

    /// <summary>Classic event log receiving the entry.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Classic")]
    [ValidateNotNullOrEmpty]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    public string LogName { get; set; } = string.Empty;

    /// <summary>Remote computer receiving the classic entry. Omit for the local computer.</summary>
    [Alias("ComputerName", "ServerName")]
    [Parameter(ParameterSetName = "Classic")]
    [ValidateNotNullOrEmpty]
    public string? MachineName { get; set; }

    /// <summary>Message written to the classic event source. Accepts strings from the pipeline, or objects with Message, Id, EntryType, Category and AdditionalFields properties, and reuses one log connection.</summary>
    [Parameter(
        Mandatory = true,
        Position = 3,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Classic")]
    public string Message { get; set; } = string.Empty;

    /// <summary>Classic event entry severity.</summary>
    [Alias("EntryType")]
    [Parameter(ValueFromPipelineByPropertyName = true, ParameterSetName = "Classic")]
    public System.Diagnostics.EventLogEntryType EventLogEntryType { get; set; } =
        System.Diagnostics.EventLogEntryType.Information;

    /// <summary>Classic event category.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true, ParameterSetName = "Classic")]
    public int Category { get; set; }

    /// <summary>Additional replacement strings stored with the classic entry.</summary>
    [Parameter(ValueFromPipelineByPropertyName = true, ParameterSetName = "Classic")]
    public string[]? AdditionalFields { get; set; }

    /// <summary>Registers a missing classic source before writing. Registration normally requires elevation.</summary>
    [Parameter(ParameterSetName = "Classic")]
    public SwitchParameter CreateSource { get; set; }

    /// <summary>
    /// <para>Friendly event name from an EventViewerX-managed provider package.</para>
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 1,
        ParameterSetName = "ByNameData")]
    [ValidateNotNullOrEmpty]
    public string EventName { get; set; } = string.Empty;

    /// <summary>
    /// <para>Event version. Required when the selected identity has multiple schema versions.</para>
    /// </summary>
    [Parameter(ParameterSetName = "ByIdPayload")]
    [Parameter(ParameterSetName = "ByIdData")]
    [Parameter(ParameterSetName = "ByNameData")]
    public byte? Version { get; set; }

    /// <summary>
    /// <para>Ordered values for the compatibility surface. Prefer Data for custom providers.</para>
    /// </summary>
    [AllowEmptyCollection]
    [AllowNull]
    [Parameter(
        Position = 2,
        ParameterSetName = "ByIdPayload")]
    public object?[] Payload { get; set; } =
        Array.Empty<object?>();

    /// <summary>
    /// <para>Hashtable of values keyed by manifest field name. Key order is ignored. Accepts pipeline input for efficient repeated writes with one cached native registration.</para>
    /// </summary>
    [Parameter(
        Mandatory = true,
        ValueFromPipeline = true,
        Position = 2,
        ParameterSetName = "ByIdData")]
    [Parameter(
        Mandatory = true,
        ValueFromPipeline = true,
        Position = 2,
        ParameterSetName = "ByNameData")]
    [ValidateNotNull]
    public IDictionary Data { get; set; } = null!;

    /// <summary>
    /// <para>Activity identifier stored with a manifest event. When omitted, Windows uses the calling thread's current activity.</para>
    /// </summary>
    [Parameter(ParameterSetName = "ByIdPayload")]
    [Parameter(ParameterSetName = "ByIdData")]
    [Parameter(ParameterSetName = "ByNameData")]
    public Guid? ActivityId { get; set; }

    /// <summary>
    /// <para>Identifier of the activity that started this one, stored with a manifest event.</para>
    /// </summary>
    [Parameter(ParameterSetName = "ByIdPayload")]
    [Parameter(ParameterSetName = "ByIdData")]
    [Parameter(ParameterSetName = "ByNameData")]
    public Guid? RelatedActivityId { get; set; }

    /// <summary>Writes the schema-validated event and returns the native result.</summary>
    protected override void ProcessRecord() {
        if (ParameterSetName == "Classic") {
            WriteClassicEvent();
            return;
        }

        bool named = ParameterSetName != "ByIdPayload";
        string identity = ParameterSetName == "ByNameData"
            ? EventName
            : Id.ToString(
                System.Globalization.CultureInfo.InvariantCulture);
        string version = Version.HasValue
            ? $" version {Version.Value}"
            : string.Empty;
        string target =
            $"{ProviderName}/event {identity}{version}";
        if (!ShouldProcess(target, "Write manifest event")) {
            return;
        }

        ManifestEventWriteResult result;
        try {
            if (named) {
                _namedWriter ??=
                    ParameterSetName == "ByNameData"
                        ? ResolvedManifestEventWriter.Open(
                            ProviderName,
                            EventName,
                            Version)
                        : ResolvedManifestEventWriter.Open(
                            ProviderName,
                            Id,
                            Version);
                result = _namedWriter.Write(
                    ToNamedValues(Data),
                    ActivityId,
                    RelatedActivityId);
            } else {
                result = ManifestEventWriter.Write(
                    new ManifestEventWriteRequest {
                        ProviderName = ProviderName,
                        Id = Id,
                        Version = Version,
                        Payload = (Payload ?? Array.Empty<object?>())
                            .Select(PowerShellEventValue.Unwrap)
                            .ToArray(),
                        ActivityId = ActivityId,
                        RelatedActivityId = RelatedActivityId
                    });
            }
            if (!result.Success) {
                throw new Win32Exception(
                    checked((int)result.NativeStatus),
                    $"Windows rejected manifest event {identity} from provider '{ProviderName}'.");
            }
            WriteObject(result);
        } catch (Exception exception) {
            WriteError(
                new ErrorRecord(
                    exception,
                    "EVXManifestEventWriteFailed",
                    ErrorCategory.WriteError,
                    target));
            return;
        }

        // Warn last: a stopping warning preference must not hide the result
        // of an event that Windows already accepted.
        if (!result.HasListener && !_missingListenerReported) {
            _missingListenerReported = true;
            WriteWarning(
                $"Windows accepted event {identity} from provider '{ProviderName}', but nothing was listening just before the write, so it was probably not recorded. " +
                (string.IsNullOrWhiteSpace(result.Definition.LogName)
                    ? "The event has no destination log."
                    : $"Check that the log '{result.Definition.LogName}' is enabled."));
        }
    }

    /// <summary>Only for the question that is asked. The write itself reports what goes wrong.</summary>
    private bool SourceExists() {
        try {
            return ClassicEventLogManager.SourceExists(ProviderName, LogName, MachineName);
        } catch (Exception exception) when (exception is not OutOfMemoryException) {
            return false;
        }
    }

    private void WriteClassicEvent() {
        string target = string.IsNullOrWhiteSpace(MachineName)
            ? $"{LogName}/{ProviderName}"
            : $"{MachineName}/{LogName}/{ProviderName}";
        if (!ShouldProcess(target, CreateSource && _classicWriter == null && !(_sourceExists ??= SourceExists())
                ? $"Register source '{ProviderName}' for log '{LogName}' and write classic event {Id}"
                : $"Write classic event {Id}")) {
            return;
        }

        try {
            // CreateSource must not register anything for an event that is rejected.
            ClassicEventLogManager.ValidateEvent(
                Message,
                Id,
                EventLogEntryType,
                Category);
            _classicWriter ??= ClassicEventWriter.Open(
                ProviderName,
                LogName,
                MachineName,
                CreateSource.IsPresent);
            _classicWriter.Write(
                Message,
                Id,
                EventLogEntryType,
                Category,
                AdditionalFields);
        } catch (Exception exception) {
            WriteError(
                new ErrorRecord(
                    exception,
                    "EVXClassicEventWriteFailed",
                    ErrorCategory.WriteError,
                    target));
        }
    }

    /// <summary>Releases the cached provider registration and log connection when the pipeline ends, fails, or stops.</summary>
    public void Dispose() {
        _namedWriter?.Dispose();
        _classicWriter?.Dispose();
    }

    private static IReadOnlyDictionary<string, object?> ToNamedValues(
        IDictionary values) {

        var result = new Dictionary<string, object?>(
            StringComparer.OrdinalIgnoreCase);
        foreach (DictionaryEntry entry in values) {
            string name = entry.Key as string ??
                          string.Empty;
            if (string.IsNullOrWhiteSpace(name)) {
                throw new ArgumentException(
                    "Data keys must be non-empty strings.",
                    nameof(values));
            }
            if (result.ContainsKey(name)) {
                throw new ArgumentException(
                    $"Data field '{name}' was supplied more than once.",
                    nameof(values));
            }
            result.Add(name, PowerShellEventValue.Unwrap(entry.Value));
        }
        return result;
    }
}
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;

namespace PSEventViewer;

/// <summary>Reads Windows events: live, remote, saved or forwarded, by built-in event type, preset or filter.</summary>
/// <para>Replaces Get-WinEvent and Get-EventLog. Ask for a built-in type such as ADUserLogonFailed and get rows with who, where and when, or read any log by event ID, provider, level, time and field value.</para>
/// <para>Several computers and logs are read side by side. Event types can also come from your own JSON definitions, and a record ID file lets the next run continue where the last one stopped.</para>
/// <para>By default an event has its message but not its fields, which is faster. Add -ReadMode Full to get Data and Properties. Event types, presets and definitions always read their fields.</para>
/// <para>Messages are in English when Windows has them, on every computer, so that filters behave the same everywhere. Use -MessageCulture for another language.</para>
/// <example>
///   <summary>Query successful logons from Security</summary>
///   <code>Get-EVXEvent -LogName Security -EventId 4624 -StartTime (Get-Date).AddHours(-1)</code>
///   <para>Shows only successful logons from the last hour.</para>
/// </example>
/// <example>
///   <summary>Read events from an EVTX file</summary>
///   <code>Get-EVXEvent -Path C:\Logs\App.evtx -EventId 1000,1001</code>
///   <para>Filters specific application error IDs from an offline log.</para>
/// </example>
/// <example>
///   <summary>Resume from last record ID</summary>
///   <code>Get-EVXEvent -LogName Security -RecordIdFile C:\temp\resume.json -RecordIdKey Sec</code>
///   <para>Continues from the last processed record and updates the checkpoint file.</para>
/// </example>
/// <example>
///   <summary>Use a built-in event type</summary>
///   <code>Get-EVXEvent -Type ADUserLogonFailed -StartTime (Get-Date).AddDays(-1)</code>
///   <para>The event type knows its log and event IDs, and returns who, where and when as properties.</para>
/// </example>
/// <example>
///   <summary>Filter by the fields of an event type</summary>
///   <code>$filter = New-EVXFilter -Type ADUserLogonFailed; $filter.AllOf($filter.Fields.ObjectAffected.MatchesWildcard('EVOTEC\*'), $filter.Fields.IPAddress.MatchesSubnet('10.0.0.0/8')); Get-EVXEvent -Filter $filter -TimePeriod Last7Days</code>
///   <para>The filter knows its event type, so the query needs no -Type.</para>
/// </example>
/// <example>
///   <summary>See which fields an event type has</summary>
///   <code>Get-EVXEvent -Type ADUserLogonFailed -Describe</code>
///   <para>Lists the logs, event IDs and fields, and where each filter runs, without reading events.</para>
/// </example>
/// <example>
///   <summary>Use a custom JSON definition against an offline file</summary>
///   <code>Get-EVXEvent -Definition .\ServiceChanges.json -Path .\System.evtx</code>
///   <para>Applies the definition-owned sources and fields while the path supplies the event container.</para>
/// </example>
/// <example>
///   <summary>Find out who restarted a server, and why</summary>
///   <code>Get-EVXEvent -Preset RestartHistory -MachineName SRV01 -TimePeriod Last7Days</code>
///   <para>Combines the requests to restart, starts, stops, crashes and the updates installed before. The Tab key completes the names of the other presets.</para>
/// </example>
/// <example>
///   <summary>Parallel query across servers</summary>
///   <code>Get-EVXEvent -LogName Security -MachineName DC1,DC2 -EventId 4740 -MaxConcurrency 8</code>
///   <para>Reads the account lockouts of several domain controllers side by side.</para>
/// </example>
/// <example>
///   <summary>Stream core metadata from a large EVTX file</summary>
///   <code>Get-EVXEvent -Path C:\Logs\Security.evtx -Oldest -ReadMode Metadata | Select-Object TimeCreated, RecordId, Id, ProviderName, MachineName | Export-Csv C:\Logs\Security-metadata.csv -NoTypeInformation</code>
///   <para>Skips provider message formatting, XML parsing, attachments, and bookmarks while streaming every record.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md">Show-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Watch-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Export-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md">Measure-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[OutputType(typeof(EventObject), ParameterSetName = new string[] { "Channel" })]
[OutputType(typeof(EventObject), ParameterSetName = new string[] { "Path" })]
[OutputType(typeof(EventObject), ParameterSetName = new string[] { "Hashtable" })]
[OutputType(typeof(EventObject), ParameterSetName = new string[] { "Xml" })]
[OutputType(typeof(EventObject), ParameterSetName = new string[] { "Provider" })]
[OutputType(typeof(EventTypeRecord), ParameterSetName = new string[] { "Type" })]
[OutputType(typeof(GroupPolicyAuditRecord), ParameterSetName = new string[] { "Type" })]
[OutputType(typeof(EventTypeRecord), ParameterSetName = new string[] { "Preset" })]
[OutputType(typeof(CustomEventRecord), ParameterSetName = new string[] { "Definition" })]
[OutputType(typeof(EventTypeRecord), ParameterSetName = new string[] { "TypedFilter" })]
[OutputType(typeof(CustomEventRecord), ParameterSetName = new string[] { "TypedFilter" })]
[Cmdlet(VerbsCommon.Get, "EVXEvent", DefaultParameterSetName = "TypedFilter")]
[Alias("Find-WinEvent")]
public sealed partial class CmdletGetEVXEvent : AsyncPSCmdlet {
    private string _recordIdKey = string.Empty;
    private Dictionary<string, long> _recordMap = new(EventCheckpointKeyComparer.Instance);
    private readonly Dictionary<string, Guid> _checkpointGenerations = new(EventCheckpointKeyComparer.Instance);
    private readonly Dictionary<string, string> _checkpointBoundaries = new(EventCheckpointKeyComparer.Instance);
    private readonly Dictionary<string, IDisposable?> _checkpointReservations = new(EventCheckpointKeyComparer.Instance);
    private readonly Dictionary<string, string> _checkpointBoundaryMigrations = new(EventCheckpointKeyComparer.Instance);
    private IReadOnlyList<CheckpointSource>? _checkpointSources;
    private readonly Dictionary<string, long> _highestRecordIds = new(EventCheckpointKeyComparer.Instance);
    private readonly Dictionary<string, EventObject> _highestCheckpointEvents = new(EventCheckpointKeyComparer.Instance);
    private readonly HashSet<string> _resetCheckpointKeys = new(EventCheckpointKeyComparer.Instance);
    private WildcardPattern[] _managedProviderPatterns =
        Array.Empty<WildcardPattern>();
    private long _eventsOutput;
    private EventDefinition? _resolvedDefinition;
    private PowerShellEventPredicateBuilder? _typedFilter;
    private readonly EvtxSavedEventReader _portableSavedEventReader = new();
    private ISavedEventReader? _resolvedSavedEventReader;
    /// <summary>
    /// Name of the log to query.
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Channel")]
    [LogNameInput]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    [Selection]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Path to an event log file for offline analysis.
    /// </summary>
    [Alias("PSPath")]
    [Parameter(
        Mandatory = true,
        ValueFromPipelineByPropertyName = true,
        ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ValueFromPipelineByPropertyName = true, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ValueFromPipelineByPropertyName = true, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ValueFromPipelineByPropertyName = true, ParameterSetName = "Definition")]
    [FileSystemPath(AcceptsPatterns = true)]
    [Selection]
    public string[] Path { get; set; } = Array.Empty<string>();

    /// <summary>
    /// Reads saved files with the reader of EventViewerX instead of the one in Windows. It also works on Linux and macOS and with damaged files. Without -MessageFile it has no message texts, so -MessageRegex finds only events that carry their own text.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    public SwitchParameter PortableEvtx { get; set; }

    /// <summary>
    /// Path of the evtx_dump program, to read saved files with it. EventViewerX never downloads or updates it.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    public string? PortableEvtxExecutable { get; set; }

    /// <summary>
    /// Event identifiers used to filter results, as whole numbers or as hexadecimal text such as '0x1B80'.
    /// </summary>
    [Alias("Id")]
    [Parameter(Mandatory = false, Position = 1, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, Position = 1, ParameterSetName = "Provider")]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>
    /// Specific event record identifiers to retrieve.
    /// </summary>
    [Alias("RecordId")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [WholeNumbers]
    [Selection]
    public long[]? EventRecordId { get; set; }

    /// <summary>
    /// File with the position reached in each log or saved file. The next run continues after it, from the oldest to the newest event.
    /// A saved log with events of several computers, such as ForwardedEvents, is refused, because its record IDs are not in order.
    /// While one run uses the file with a key, another run with the same key is refused.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [FileSystemPath]
    public string? RecordIdFile { get; set; }

    /// <summary>
    /// Identifier used when persisting record IDs to allow multiple jobs to share a file.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public string? RecordIdKey { get; set; }

    /// <summary>
    /// Computer names against which to run the query.
    /// </summary>
    [Alias("ComputerName", "Cn", "ServerName")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection(LeaveOutTo = "use this computer")]
    public List<string?>? MachineName { get; set; }

    /// <summary>
    /// Windows Event Collectors to read from. The events come from their Forwarded Events log, which is read completely and filtered afterwards, so a large one takes longer.
    /// -MaxEventsScanned limits the search.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Selection(LeaveOutTo = "use this computer")]
    public List<string?>? Collector { get; set; }

    /// <summary>
    /// Event provider name to filter results. With LogName or Path it narrows them; alone it reads every log the provider writes to.
    /// It also comes from objects in the pipeline, such as those of Get-EVXProvider and Get-WinEvent -ListProvider. Their events are merged by time.
    /// </summary>
    [Alias("Source", "Provider")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = true, ValueFromPipelineByPropertyName = true, ParameterSetName = "Provider")]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    [Selection]
    public string[]? ProviderName { get; set; }

    /// <summary>
    /// Keywords used to filter events.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [WholeNumbers]
    [Selection]
    public long[]? Keywords { get; set; }

    /// <summary>
    /// Event level (e.g. Error, Warning) used for filtering.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [WholeNumbers(AcceptsNames = true)]
    [Selection]
    public EventViewerX.Level[]? Level { get; set; }

    /// <summary>
    /// Start time for the event query.
    /// </summary>
    [Alias("DateFrom")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>
    /// End time for the event query.
    /// </summary>
    [Alias("DateTo")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection]
    public DateTime? EndTime { get; set; }

    /// <summary>
    /// Relative time period for filtering events. Periods in days, such as Last7Days, start at midnight, so today comes on top. Last1Hour, Last24Hours and the others with a number of hours or minutes go back exactly that long. CurrentHour and PastHour are full hours of the clock.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>
    /// User identifier used to filter events.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection]
    public string[]? UserId { get; set; }

    /// <summary>
    /// Filters events by matching their formatted message against the provided regular expression.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public Regex? MessageRegex { get; set; }

    /// <summary>
    /// Maximum number of independent event sources opened concurrently, and of threads that format the messages of one source.
    /// Events keep their order.
    /// </summary>
    [Alias("NumberOfThreads")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [ValidateRange(1, EventLogLimits.MaximumConcurrency)]
    public int MaxConcurrency { get; set; } = 8;

    /// <summary>
    /// Maximum number of events to return.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [ValidateRange(0, long.MaxValue)]
    public long MaxEvents { get; set; }

    /// <summary>
    /// How many events to look at, at most. It is meant for filters that can not run in Windows itself, such as MessageRegex, but limits every query. Zero has no limit.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [ValidateRange(0, long.MaxValue)]
    public long MaxEventsScanned { get; set; }

    /// <summary>
    /// Looks up the names of IP addresses in event types that support it. When that fails, the event says so and is still returned.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    public SwitchParameter ResolveDns { get; set; }

    /// <summary>
    /// Whole-request timeout in milliseconds for each optional reverse-DNS request, including dependency retries.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [ValidateRange(1, 60000)]
    public int DnsTimeoutMs { get; set; } = 1000;

    /// <summary>
    /// Maximum number of reverse-DNS requests that may overlap. Results and checkpoints remain in event order.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [ValidateRange(1, 64)]
    public int DnsMaxConcurrency { get; set; } = 8;

    /// <summary>
    /// How much to read of each event. Less is faster. Metadata: ID, time, computer and level. Message: also the text. StructuredData: also the fields, without the text. StructuredDataAndMessage: both, the default for event types. Full: everything. Other queries use Message by default.
    /// Scripts written for Get-WinEvent that use .Properties[n].Value need -ReadMode Full, because Properties is empty by default. Better name the field: $_.Data['TargetUserName'] with the same -ReadMode Full, or $_.TargetUserName with -ExpandData added. A name doesn't depend on the order of the fields.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public EventReadMode ReadMode { get; set; } =
        EventReadMode.Message;

    /// <summary>
    /// Language of the messages and display names, for live logs and saved files, such as de-DE. The default is en-US.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public CultureInfo? MessageCulture { get; set; } =
        CultureInfo.GetCultureInfo("en-US");

    /// <summary>
    /// Overrides both remote connection and no-progress read timeouts in milliseconds.
    /// Zero uses Settings.SessionTimeoutMs for connection establishment and
    /// Settings.QuerySessionTimeoutMs for reading.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Alias("TimeoutMs")]
    [ValidateRange(0, int.MaxValue)]
    public int SessionTimeoutMs { get; set; }

    private int EffectiveRemoteConnectionTimeoutMilliseconds =>
        SessionTimeoutMs > 0
            ? SessionTimeoutMs
            : Settings.SessionTimeoutMs;

    private int EffectiveRemoteReadTimeoutMilliseconds =>
        SessionTimeoutMs > 0
            ? SessionTimeoutMs
            : Settings.QuerySessionTimeoutMs;

    /// <summary>
    /// How many events may wait in memory for each other computer that is read, up to 4096. Zero uses the default of 64. It has no effect on logs of this computer and on saved files.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [ValidateRange(0, int.MaxValue)]
    public int BufferCapacity { get; set; }

    /// <summary>
    /// Expands event data into individual properties.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Alias("Expand")]
    public SwitchParameter ExpandData { get; set; }

    /// <summary>
    /// Reads events from oldest to newest. This is the default with BookmarkXml or RecordIdFile, which continue after an earlier event.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public SwitchParameter Oldest { get; set; }

    /// <summary>
    /// Hashtable filter for named EventData fields when querying files.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection]
    public Hashtable? NamedDataFilter { get; set; }

    /// <summary>
    /// Hashtable filter to exclude named EventData fields when querying files.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection(AllowEmpty = true, LeaveOutTo = "exclude nothing")]
    public Hashtable? NamedDataExcludeFilter { get; set; }

    /// <summary>
    /// Reads one source at a time and formats its messages on the same thread.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public SwitchParameter DisableParallel { get; set; }

    /// <summary>
    /// One or more built-in event types, such as ADUserLogonFailed. Each knows its logs and event IDs.
    /// </summary>
    [Alias("NamedEvent", "NamedEvents")]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Type")]
    [Selection]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Ready question that combines event types and a filter, such as AuthenticationHealth.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Preset")]
    [Selection]
    public EventMonitoringPreset? Preset { get; set; }

    /// <summary>
    /// SQLite file that preserves Group Policy names and identity history across runs.
    /// This requires exactly <c>-Type GroupPolicyDirectoryAudit</c> and does not scan Active Directory or SYSVOL.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [FileSystemPath]
    public string? ContextStorePath { get; set; }

    /// <summary>Caller-authorized partition used to resolve non-shareable imported Group Policy context. Requires <c>ContextStorePath</c>.</summary>
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    public string? ContextAuthorization { get; set; }

    /// <summary>Custom EventViewerX definition instance or JSON file path.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Definition")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Definition { get; set; }

    /// <summary>Condition on the fields of the event type: a script block, a condition from New-EVXFilter, JSON text or a JSON file.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Preset")]
    [Parameter(ParameterSetName = "Definition")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Where { get; set; }

    /// <summary>Returns resolved sources, native filters, managed stages, and limits without reading events.</summary>
    [Parameter]
    public SwitchParameter Explain { get; set; }

    /// <summary>Returns definition and field metadata without querying event sources.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Preset")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "TypedFilter")]
    [Parameter(ParameterSetName = "Path")]
    public SwitchParameter Describe { get; set; }

    /// <summary>
    /// Initializes logging and helper classes before processing.
    /// </summary>
    protected override Task ProcessRecordAsync() {
        if (MyInvocation.ExpectingInput) {
            // Providers are read together at the end, so they can't be combined with what is read at once.
            bool isProvider = ParameterSetName == "Provider";
            _pipesProviders ??= isProvider;
            if (_pipesProviders != isProvider) {
                throw new PSArgumentException("The pipeline has objects with ProviderName and others with LogName, Path or a filter. Read them with separate commands.");
            }
        }
        if (ParameterSetName != "Provider" || !MyInvocation.ExpectingInput) {
            // An object with a log or a file selects that, whichever provider it also names.
            if (MyInvocation.ExpectingInput && !_hasProviderNameArgument) { ProviderName = null; }
            return ReadRecordAsync();
        }
        _pipedProviders.AddRange(ProviderName!);
        return Task.CompletedTask;
    }

    private readonly List<string> _pipedProviders = new();
    private bool _hasProviderNameArgument;
    private bool? _pipesProviders;

    /// <summary>Reads the providers of all objects from the pipeline together, so that MaxEvents returns the newest events of all of them.</summary>
    private Task ReadPipedProvidersAsync() {
        if (_pipedProviders.Count == 0) { return Task.CompletedTask; }
        ProviderName = _pipedProviders.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        return ReadRecordAsync();
    }

    private async Task ReadRecordAsync() {
        if (OutputLimitReached) {
            return;
        }
        if (_resolvedSavedEventReader != null) { RequirePortablePath(); }
        ValidateCheckpointFile();
        _checkpointSources = null;
        _findsLogs = false;
        _managedProviderPatterns =
            Array.Empty<WildcardPattern>();
        _offlineProvidersByPath.Clear();
        ValidateContextAuthorizationSelection();
        InitializeTypedFilter();
        EventPredicate? presetPredicate = ResolvePreset();
        if (Describe.IsPresent) {
            if (UsesCustomDefinitionQuery) {
                WriteObject(ResolveEventDefinition());
            } else {
                foreach (EventType type in Type) {
                    WriteObject(EventTypeCatalog.GetDefinition(type));
                }
            }
            return;
        }
        if (UsesBuiltInTypeQuery) { EventTypeCatalog.GetSources(Type); }
        if (!string.IsNullOrWhiteSpace(ContextStorePath)) {
            await ProcessGroupPolicyContextAsync();
            return;
        }
        if ((UsesBuiltInTypeQuery || UsesCustomDefinitionQuery) &&
            !MyInvocation.BoundParameters.ContainsKey(
                nameof(ReadMode))) {
            ReadMode = EventReadMode.StructuredDataAndMessage;
        }
        EventPredicateBuilder? predicateBuilder = UsesBuiltInTypeQuery
            ? EventPredicateBuilder.ForTypes(Type)
            : UsesCustomDefinitionQuery
                ? EventPredicateBuilder.ForDefinition(ResolveEventDefinition())
                : null;
        EventPredicate? predicate = PowerShellEventPredicateAdapter.Resolve(
            Where,
            nameof(Where),
            predicateBuilder);
        if (presetPredicate != null) {
            predicate = predicate == null
                ? presetPredicate
                : EventPredicate.AllOf(presetPredicate, predicate);
        }
        if (predicate != null && predicateBuilder != null) {
            predicate = predicateBuilder.Normalize(predicate);
        }
        ValidateRecordOptions(predicate);
        InitializeCheckpointKey(predicate);

        CancellationToken token;
#if NET8_0_OR_GREATER
        using CancellationTokenSource linkedCts = CancellationTokenSource.CreateLinkedTokenSource(StoppingToken, CancelToken);
        token = linkedCts.Token;
#else
        token = CancelToken;
#endif
        List<object>? results = null;

        PrepareRecordProcessing(token);
        if (Explain.IsPresent && !UsesBuiltInTypeQuery && !UsesCustomDefinitionQuery) {
            var managedStages = new List<string>();
            if (MessageRegex != null) {
                managedStages.Add("MessageRegex: " + MessageRegex);
            }
            EventLogBatchQuery explainedBatch = CreateNativeBatch();
            if (_managedProviderPatterns.Length > 0) {
                managedStages.Add($"Provider wildcard verification ({_managedProviderPatterns.Length} patterns)");
            }
            if (UsesCheckpoint) {
                managedStages.Add("Checkpoint generation and boundary verification deferred until execution");
            }
            WriteObject(EventQueryPlanner.Explain(explainedBatch, managedStages,
                candidateLimit: MaxEventsScanned, resultLimit: MaxEvents));
            return;
        }
        if (UsesCustomDefinitionQuery) {
            await ProcessDefinitionAsync(token, predicate);
        } else if (UsesBuiltInTypeQuery) {
            await ProcessTypeAsync(token, predicate);
        } else {
            ProcessNativeEvents(token, results);
        }

    }

    private bool UsesCustomDefinitionQuery =>
        ParameterSetName == "Definition" ||
        _typedFilter?.Definition != null;

    private void InitializeTypedFilter() {
        if (Filter == null ||
            ParameterSetName != "TypedFilter" && ParameterSetName != "Path") {
            return;
        }
        object? value = PowerShellEventInput.Unwrap(Filter);
        _typedFilter = value as PowerShellEventPredicateBuilder;
        if (_typedFilter == null) {
            if (ParameterSetName == "TypedFilter") {
                throw new PSArgumentException(
                    "Typed Filter queries require the object returned by New-EVXFilter -Type or -Definition.",
                    nameof(Filter));
            }
            return;
        }
        if (ParameterSetName == "Path") {
            ValidateTypedFilterPathOptions();
        }
        if (_typedFilter.Type.HasValue) {
            Type = new[] { _typedFilter.Type.Value };
        } else if (_typedFilter.Definition != null) {
            _resolvedDefinition = _typedFilter.Definition;
        } else {
            throw new PSArgumentException(
                "The typed filter does not retain a Type or Definition query source.",
                nameof(Filter));
        }
        Where = _typedFilter.Predicate;
    }

    private void ValidateTypedFilterPathOptions() {
        string[] unsupported = new[] {
            nameof(EventId),
            nameof(ProviderName),
            nameof(Keywords),
            nameof(Level),
            nameof(UserId),
            nameof(NamedDataFilter),
            nameof(NamedDataExcludeFilter),
            nameof(FilterXPath),
            nameof(BookmarkXml),
            nameof(BookmarkOffset),
            nameof(IgnoreStaleBookmark)
        }.Where(name => MyInvocation.BoundParameters.ContainsKey(name) && (name != nameof(ProviderName) || ProviderName != null)).ToArray();
        if (unsupported.Length > 0) {
            throw new PSArgumentException(
                "A typed Filter with Path cannot be combined with native-only options: " +
                string.Join(", ", unsupported.Select(static name => "-" + name)) + ". " +
                "Express event fields through the typed filter instead.",
                nameof(Filter));
        }
    }

    private EventDefinition ResolveEventDefinition() {
        if (_resolvedDefinition != null) {
            return _resolvedDefinition;
        }
        object? value = PowerShellEventInput.Unwrap(Definition);
        _resolvedDefinition = value switch {
            EventDefinition typed => typed,
            string path => EventDefinition.Load(path),
            _ => throw new PSArgumentException(
                "Definition must be an EventDefinition instance or a JSON file path.",
                nameof(Definition))
        };
        _resolvedDefinition.Validate();
        return _resolvedDefinition;
    }

    private void WriteNamedTargetFailures(
        IReadOnlyList<EventLogQueryTargetFailure> failures) {

        // A computer that can't be reached fails for each of its logs, and that is one error.
        foreach (IGrouping<(string, EventLogRemoteQueryFailureKind, string), EventLogQueryTargetFailure> group in failures
                     .GroupBy(static failure => (failure.MachineName.ToUpperInvariant(), failure.Kind, failure.Message))) {
            EventLogQueryTargetFailure failure = group.First();
            string logs = string.Join(", ", group.Select(static item => item.LogName));
            ErrorCategory category = failure.Kind switch {
                EventLogRemoteQueryFailureKind.AccessDenied =>
                    ErrorCategory.PermissionDenied,
                EventLogRemoteQueryFailureKind.Timeout =>
                    ErrorCategory.OperationTimeout,
                EventLogRemoteQueryFailureKind.HostUnavailable =>
                    ErrorCategory.ResourceUnavailable,
                EventLogRemoteQueryFailureKind.LogNotFound =>
                    ErrorCategory.ObjectNotFound,
                _ => ErrorCategory.ReadError
            };
            string message =
                string.IsNullOrWhiteSpace(
                    failure.Message)
                    ? $"Failed to read '{logs}' on '{failure.MachineName}'."
                    : failure.Message;
            WriteError(
                new ErrorRecord(
                    new InvalidOperationException(
                        message),
                    "EVXEventTypeTargetFailed",
                    category,
                    $"{logs} on {failure.MachineName}"));
        }
    }

    private bool HasManagedPostReadFilter =>
        MessageRegex != null ||
        _managedProviderPatterns.Length > 0 ||
        UsesCheckpoint;

    private bool UsesManagedOutputSelection =>
        (MessageRegex != null ||
         _managedProviderPatterns.Length > 0) &&
        !UsesCheckpoint &&
        MaxEvents > 0 &&
        MaxEventsScanned <= 0;

    private void ProcessEventResult(EventObject eventObject, List<object>? results,
        EventQueryExecutionInfo? executionInfo = null) {
        if (!TrackCheckpointProgress(eventObject) ||
            !ProviderMatches(eventObject) ||
            !MessageMatches(eventObject)) {
            if (executionInfo != null) {
                executionInfo.ManagedRejections++;
            }
            return;
        }

        object output = ExpandData ? GetExpandedObject(eventObject) : eventObject;
        WriteObjectWithBackpressure(output);
        _eventsOutput++;
    }

    /// <summary>
    /// Creates an expanded PSObject from EventObject with properties expanded from the Data property.
    /// </summary>
    /// <param name="eventObject">The event object.</param>
    /// <returns>PSObject with expanded properties.</returns>
    private PSObject GetExpandedObject(EventObject eventObject) {
        return GetExpandedObject(eventObject, eventObject);
    }

    /// <summary>
    /// Creates an expanded PSObject around the selected output projection using structured data from its source event.
    /// </summary>
    /// <param name="output">Object that remains the PowerShell base object.</param>
    /// <param name="eventObject">Source event whose structured data is expanded.</param>
    /// <returns>PSObject with non-conflicting structured data properties.</returns>
    private static PSObject GetExpandedObject(object output, EventObject eventObject) {
        PSObject outputObj = new(output);
        foreach (var property in eventObject.Data.OrderBy(static d => d.Key, StringComparer.OrdinalIgnoreCase)) {
            if (outputObj.Properties[property.Key] == null) {
                outputObj.Properties.Add(new PSNoteProperty(property.Key, property.Value));
            }
        }
        return outputObj;
    }

    /// <summary>
    /// Checks whether the event object's formatted message matches the provided regex filter.
    /// </summary>
    /// <param name="eventObject">The event to test.</param>
    /// <returns>True when no regex is defined or when the message matches the expression.</returns>
    private bool MessageMatches(EventObject eventObject) {
        if (MessageRegex == null) {
            return true;
        }

        var message = eventObject?.Message ?? string.Empty;
        return MessageRegex.IsMatch(message);
    }

    private bool ProviderMatches(EventObject eventObject) {
        return _managedProviderPatterns.Length == 0 ||
               _managedProviderPatterns.Any(pattern =>
                   pattern.IsMatch(
                       eventObject.ProviderName ??
                       string.Empty));
    }

}

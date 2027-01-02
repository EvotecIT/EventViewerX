using System.Collections;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using EventViewerX.Presentation;
using PSEventViewer.ConsoleViews;

namespace PSEventViewer;

/// <summary>Shows events while they happen, until you press Ctrl+C.</summary>
/// <para>Takes the logs, event types, presets, definitions and filters of Get-EVXEvent, but no saved files and no end time. At the prompt it fills the screen with a live view: how many events arrive, the newest ones, and who and what appears most. Ctrl+C closes the view and leaves a summary.</para>
/// <para>In a pipeline, a variable or a script it returns the same objects as Get-EVXEvent, one by one as they arrive. Use MaxEvents or TimeOut to end it there.</para>
/// <para>Every log of every computer is watched on its own. One that can't be opened or stops answering is reported, and the others go on.</para>
/// <example>
///   <summary>Watch failed sign-ins on two domain controllers</summary>
///   <code>Watch-EVXEvent -Type ADUserLogonFailed -MachineName DC01, DC02</code>
///   <para>Fills the screen with the failed sign-ins of both servers until Ctrl+C.</para>
/// </example>
/// <example>
///   <summary>Watch errors and warnings of two logs</summary>
///   <code>Watch-EVXEvent -LogName System, Application -Level Error, Warning</code>
///   <para>Shows new errors and warnings of this computer.</para>
/// </example>
/// <example>
///   <summary>Start with what already happened</summary>
///   <code>Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 -TimePeriod Last1Hour</code>
///   <para>Shows the lockouts of the last hour first and then every new one.</para>
/// </example>
/// <example>
///   <summary>Do something with every event</summary>
///   <code>Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 | ForEach-Object { "$($_.UserAffected) was locked out" }</code>
///   <para>Runs the script block as soon as an account is locked out.</para>
/// </example>
/// <example>
///   <summary>Wait for one event</summary>
///   <code>$shutdown = Watch-EVXEvent -LogName System -EventId 1074 -MaxEvents 1 -TimeOut 01:00:00</code>
///   <para>Waits up to an hour for a planned restart or shutdown and returns its event.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md">Show-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md">Export-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md">Measure-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommon.Watch, "EVXEvent", DefaultParameterSetName = "TypedFilter")]
[OutputType(typeof(EventObject), ParameterSetName = new[] { "Channel", "Provider", "Hashtable", "Xml" })]
[OutputType(typeof(EventTypeRecord), ParameterSetName = new[] { "Type", "Preset", "TypedFilter" })]
[OutputType(typeof(CustomEventRecord), ParameterSetName = new[] { "Definition", "TypedFilter" })]
public sealed partial class CmdletWatchEVXEvent : AsyncPSCmdlet {
    /// <summary>Logs to watch. Wildcards select several.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Channel")]
    [ArgumentCompleter(typeof(LogNameCompleter))]
    [Selection]
    public string[] LogName { get; set; } = Array.Empty<string>();

    /// <summary>Event identifiers to watch.</summary>
    [Alias("Id")]
    [Parameter(Position = 1, ParameterSetName = "Channel")]
    [Parameter(Position = 1, ParameterSetName = "Provider")]
    [WholeNumbers]
    [Selection]
    public int[]? EventId { get; set; }

    /// <summary>Event providers to watch, in every log they write to or only in those of LogName. Wildcards select several.</summary>
    [Alias("Source", "Provider")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(Mandatory = true, ParameterSetName = "Provider")]
    [ArgumentCompleter(typeof(ProviderNameCompleter))]
    [Selection]
    public string[]? ProviderName { get; set; }

    /// <summary>Event keywords to watch.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [WholeNumbers]
    [Selection]
    public long[]? Keywords { get; set; }

    /// <summary>Event levels to watch, such as Error and Warning.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [WholeNumbers(AcceptsNames = true)]
    [Selection]
    public EventViewerX.Level[]? Level { get; set; }

    /// <summary>User identifiers to watch.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection]
    public string[]? UserId { get; set; }

    /// <summary>Values that named EventData fields must have.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection]
    public Hashtable? NamedDataFilter { get; set; }

    /// <summary>Values that named EventData fields must not have.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Selection(AllowEmpty = true, LeaveOutTo = "exclude nothing")]
    public Hashtable? NamedDataExcludeFilter { get; set; }

    /// <summary>A Windows Event Log XPath expression for every LogName. It can't be combined with the other filters.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Selection]
    public string? FilterXPath { get; set; }

    /// <summary>A filter from New-EVXFilter.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Parameter(Mandatory = true, ParameterSetName = "TypedFilter")]
    [Selection]
    public object? Filter { get; set; }

    /// <summary>Hashtables as Get-WinEvent takes them, with LogName or ProviderName and values to match.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Hashtable")]
    [Selection]
    public Hashtable[]? FilterHashtable { get; set; }

    /// <summary>A complete Windows Event Log QueryList document.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Xml")]
    public XmlDocument? FilterXml { get; set; }

    /// <summary>Built-in event types to watch. Each type knows its logs and event identifiers.</summary>
    [Alias("NamedEvent", "NamedEvents")]
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Type")]
    [Selection]
    public EventType[] Type { get; set; } = Array.Empty<EventType>();

    /// <summary>Built-in preset that combines event types with a filter.</summary>
    [Parameter(Mandatory = true, Position = 0, ParameterSetName = "Preset")]
    [Selection]
    public EventMonitoringPreset? Preset { get; set; }

    /// <summary>Custom EventViewerX definition or the path of its JSON file.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Definition")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Definition { get; set; }

    /// <summary>An EventPredicate, its JSON, or the path of its JSON file.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Preset")]
    [Parameter(ParameterSetName = "Definition")]
    [FileSystemPath(ExistingFileOnly = true)]
    [Selection]
    public object? Where { get; set; }

    /// <summary>Computers to watch. Without it this computer is watched.</summary>
    [Alias("ComputerName", "Cn", "ServerName")]
    [Parameter]
    [Selection(LeaveOutTo = "use this computer")]
    public List<string?>? MachineName { get; set; }

    /// <summary>Windows Event Collector computers whose ForwardedEvents log holds the events of other computers.</summary>
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Preset")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "TypedFilter")]
    [Selection(LeaveOutTo = "use this computer")]
    public List<string?>? Collector { get; set; }

    /// <summary>Also shows the events since this time that are already in the logs.</summary>
    [Alias("DateFrom")]
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Preset")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "TypedFilter")]
    [Selection]
    public DateTime? StartTime { get; set; }

    /// <summary>Also shows the events since the start of this period that are already in the logs.</summary>
    [Parameter(ParameterSetName = "Channel")]
    [Parameter(ParameterSetName = "Provider")]
    [Parameter(ParameterSetName = "Type")]
    [Parameter(ParameterSetName = "Preset")]
    [Parameter(ParameterSetName = "Definition")]
    [Parameter(ParameterSetName = "TypedFilter")]
    [Selection]
    public TimePeriod? TimePeriod { get; set; }

    /// <summary>Shows only events whose message matches this regular expression.</summary>
    [Parameter]
    public Regex? MessageRegex { get; set; }

    /// <summary>Ends after this many events. Zero has no limit.</summary>
    [Parameter]
    [ValidateRange(0, long.MaxValue)]
    public long MaxEvents { get; set; }

    /// <summary>Ends after this time, such as 30s, 15m or 01:30:00.</summary>
    [Parameter]
    [Duration]
    public TimeSpan? TimeOut { get; set; }

    /// <summary>Adds the event data as separate properties to the returned objects.</summary>
    [Alias("Expand")]
    [Parameter]
    public SwitchParameter ExpandData { get; set; }

    /// <summary>
    /// What is read of every event. Types, presets and definitions default to StructuredDataAndMessage, the others to Message.
    /// </summary>
    [Parameter]
    public EventReadMode ReadMode { get; set; } = EventReadMode.Message;

    /// <summary>Language of the messages. The default is en-US.</summary>
    [Parameter]
    public CultureInfo? MessageCulture { get; set; } = CultureInfo.GetCultureInfo("en-US");

    /// <summary>Language of messages that don't exist in MessageCulture.</summary>
    [Parameter]
    public CultureInfo? FallbackMessageCulture { get; set; } = CultureInfo.CurrentUICulture;

    /// <summary>Account for the other computers.</summary>
    [Credential]
    [Parameter]
    public PSCredential? Credential { get; set; }

    /// <summary>How to sign in to the other computers.</summary>
    [Parameter]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>How long to wait for a computer that doesn't answer, in milliseconds. Zero takes the module's setting.</summary>
    [Parameter]
    [Alias("TimeoutMs")]
    [ValidateRange(0, int.MaxValue)]
    public int SessionTimeoutMs { get; set; }

    /// <summary>
    /// Always asks the other computer to write the messages. By default this computer writes them itself, once a comparison
    /// has shown that both write the same text for that kind of event.
    /// </summary>
    [Parameter]
    public SwitchParameter RemoteMessageText { get; set; }

    /// <summary>How many logs and computers are opened at the same time, and how many threads write the messages of one log.</summary>
    [Alias("NumberOfThreads")]
    [Parameter]
    [ValidateRange(1, EventLogLimits.MaximumConcurrency)]
    public int MaxConcurrency { get; set; } = 8;

    private readonly object _screenGate = new();
    private EventWatchScreen? _screen;
    private bool _stopped;

    /// <inheritdoc/>
    protected override void StopProcessing() {
        // PowerShell shows the prompt as soon as the command is canceled, so the summary has to be there before that.
        lock (_screenGate) { _stopped = true; }
        CloseScreen();
        base.StopProcessing();
    }

    /// <inheritdoc/>
    protected override async Task ProcessRecordAsync() {
        if (TimeOut <= TimeSpan.Zero) { throw new PSArgumentOutOfRangeException(nameof(TimeOut), TimeOut, "TimeOut must be greater than zero."); }
        if (TimeOut > TimeSpan.FromDays(DurationText.LongestWaitInDays)) {
            throw new PSArgumentOutOfRangeException(nameof(TimeOut), TimeOut, $"TimeOut can be up to {DurationText.LongestWaitInDays} days. Without it, the command watches until you stop it.");
        }
        if (Collector != null && MachineName != null) { throw new PSArgumentException("Use either -Collector for ForwardedEvents or -MachineName, not both."); }
        DateTime? start = EventWatchEngine.ResolveStart(StartTime, null, TimePeriod);
        ResolveTypedSource();
        // PowerShell can only be asked on its own thread, which ends with the first await.
        bool screen = PromptOutput.CanShowScreen(this);
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(CancelToken);
        if (TimeOut.HasValue) { stop.CancelAfter(TimeOut.Value); }
        try {
            if (screen) {
                await ShowAsync(start, stop.Token);
            } else {
                await WriteAsync(start, stop.Token);
            }
        } catch (OperationCanceledException) when (stop.IsCancellationRequested && !CancelToken.IsCancellationRequested) {
            // TimeOut is a normal end.
        }
    }

    private async Task WriteAsync(DateTime? start, CancellationToken token) {
        long count = 0;
        await foreach ((object record, EventObject source) in ReadAsync(start, failure => WriteError(ToError(failure)), token)) {
            WriteObjectWithBackpressure(ToOutput(record, source));
            if (++count == MaxEvents) { break; }
        }
    }

    private async Task ShowAsync(DateTime? start, CancellationToken token) {
        List<string?>? computers = Collector ?? MachineName;
        var view = new EventLiveView(Describe(), computers == null || computers.Count == 0 ? Environment.MachineName : Shorten(computers.Select(static name => string.IsNullOrWhiteSpace(name) ? Environment.MachineName : name!), "computers"), start);
        // PowerShell handles Ctrl+C itself and calls StopProcessing.
        using var screen = new EventWatchScreen(view, handleCancelKey: false);
        lock (_screenGate) {
            if (_stopped) { throw new OperationCanceledException(token); }
            screen.Start();
            _screen = screen;
        }
        long count = 0;
        await foreach ((object record, _) in ReadAsync(start, failure => view.Lost($"{failure.LogName} on {failure.MachineName ?? Environment.MachineName}", Reason(failure)), token)) {
            view.Add(record);
            if (++count == MaxEvents) { break; }
        }
    }

    // Kept apart from StopProcessing, so that a command without a screen never loads ConsoleMonster.
    private void CloseScreen() => _screen?.Dispose();

    private object ToOutput(object record, EventObject source) =>
        record is not CustomEventRecord && !ExpandData ? record : Expand(record, source, ExpandData);

    /// <summary>Adds the fields of your own definition and its time, and the event data when asked for. Get-EVXEvent returns the same.</summary>
    internal static PSObject Expand(object record, EventObject source, bool expandsData) {
        PSObject output = new(record);
        void Add(string name, object? value) {
            if (output.Properties[name] == null) { output.Properties.Add(new PSNoteProperty(name, value)); }
        }
        if (record is CustomEventRecord custom) {
            foreach (KeyValuePair<string, object?> item in custom.Values.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)) { Add(item.Key, item.Value); }
            // A definition can have its own field with this name.
            Add(nameof(EventObject.TimeCreated), source.TimeCreated);
        }
        if (expandsData) {
            foreach (KeyValuePair<string, string> item in source.Data.OrderBy(static item => item.Key, StringComparer.OrdinalIgnoreCase)) { Add(item.Key, item.Value); }
        }
        return output;
    }

    /// <summary>Windows answers with ERROR_EVT_SUBSCRIPTION_TO_DIRECT_CHANNEL or ERROR_NOT_SUPPORTED for analytic and debug logs.</summary>
    private static bool CannotSubscribe(Exception exception) => EventReadError.WindowsCode(exception) is 15009 or 50;

    private static string Reason(EventLogSubscriptionFailure failure) => EventReadError.Reason(failure.Exception);

    private static ErrorRecord ToError(EventLogSubscriptionFailure failure) =>
        EventReadError.ForSource(failure.Exception, "EVXWatchSourceLost", failure.LogName, failure.MachineName ?? Environment.MachineName, "is not watched");
}

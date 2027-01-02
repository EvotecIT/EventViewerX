using System.Globalization;
using System.Xml;

namespace PSEventViewer;

public sealed partial class CmdletGetEVXEvent {
    /// <para>Receives execution counters and completion details through a PowerShell reference.</para>
    [Parameter]
    public PSReference? ExecutionInfo { get; set; }

    /// <summary>
    /// Returns the messages of remote events exactly as the remote computer writes them. By default this computer writes
    /// them when both computers write the same text, which saves a network round trip per event. The first events of every
    /// kind and one in 256 after that are compared, and kinds that differ keep the remote text. Codes such as %%1936 that
    /// the remote computer can't name are named. Local sources ignore this option.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public SwitchParameter RemoteMessageText { get; set; }

    /// <summary>File with message texts from Export-EVXProviderMessage. It is used for messages that Windows does not have here, or not in the language of MessageCulture. The portable reader has no other messages.</summary>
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
    public string? MessageFile { get; set; }

    private EventMessageFile? _messageFile;

    private EventMessageFile? OpenMessageFile() => MessageFile == null ? null : _messageFile ??= EventMessageFile.Open(MessageFile);

    /// <summary>
    /// Language to use when a provider has no texts in MessageCulture. Get-EVXEvent asks for en-US first and then for the language of the current user.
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
    public CultureInfo? FallbackMessageCulture { get; set; } =
        CultureInfo.CurrentUICulture;

    /// <summary>
    /// One or more Get-WinEvent compatible hashtables containing LogName, Path, ProviderName, or combinations of them plus event predicates.
    /// Arbitrary keys target named EventData fields. SuppressHashFilter adds native exclusions.
    /// A key without a value is refused. Numbers are whole numbers such as 4, or hexadecimal text such as '0x4'.
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ParameterSetName = "Hashtable")]
    [Selection]
    public Hashtable[]? FilterHashtable { get; set; }

    /// <summary>
    /// A complete Windows Event Log QueryList XML document. This supports multi-channel Select
    /// and Suppress expressions without translating or weakening the supplied query.
    /// </summary>
    [Parameter(
        Mandatory = true,
        Position = 0,
        ValueFromPipeline = true,
        ParameterSetName = "Xml")]
    public XmlDocument? FilterXml { get; set; }

    /// <summary>
    /// A native Windows Event Log XPath expression applied to every LogName, Path, or log of ProviderName.
    /// This cannot be combined with the high-level filter parameters.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Selection]
    public string? FilterXPath { get; set; }

    /// <summary>Filter from New-EVXFilter.</summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    [Parameter(Mandatory = true, ParameterSetName = "TypedFilter")]
    [Selection]
    public object? Filter { get; set; }

    /// <summary>Credentials used for remote channel or structured queries.</summary>
    [Credential]
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public PSCredential? Credential { get; set; }

    /// <summary>Authentication package used for remote Windows Event Log sessions.</summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Type")]
    [Parameter(Mandatory = false, ParameterSetName = "Preset")]
    [Parameter(Mandatory = false, ParameterSetName = "Definition")]
    [Parameter(Mandatory = false, ParameterSetName = "TypedFilter")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>
    /// Native bookmark XML used as the seek origin. Returns the events after the bookmarked one, oldest first. With -Oldest:$false it goes back to the events before it.
    /// A bookmark targets one source or one
    /// structured QueryList session and cannot be fanned out across several independent sources.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public string? BookmarkXml { get; set; }

    /// <summary>
    /// Record offset relative to BookmarkXml. The default of one resumes after the bookmarked event.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public long BookmarkOffset { get; set; } = 1;

    /// <summary>
    /// Allows bookmark seek to continue when the exact bookmarked record is not in the result set.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Path")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public SwitchParameter IgnoreStaleBookmark { get; set; }

    /// <summary>
    /// Continues other independent sources when a channel, computer, or file query fails.
    /// Each isolated failure is emitted as a non-terminating PowerShell error.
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
    public SwitchParameter ContinueOnError { get; set; }

    /// <summary>
    /// Allows a structured QueryList to continue when one path cannot be evaluated.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Xml")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    public SwitchParameter TolerateQueryErrors { get; set; }

    /// <summary>
    /// Includes analytic and debug logs when LogName uses wildcard patterns, and those of a provider when ProviderName is used without LogName.
    /// Windows reads such logs only from the oldest event, so use Oldest too. With Oldest, the logs of an exactly named provider are included without Force.
    /// An explicitly named analytic or debug log never requires Force.
    /// </summary>
    [Parameter(Mandatory = false, ParameterSetName = "Channel")]
    [Parameter(Mandatory = false, ParameterSetName = "Hashtable")]
    [Parameter(Mandatory = false, ParameterSetName = "Provider")]
    public SwitchParameter Force { get; set; }

    /// <summary>
    /// Adds a Windows bookmark to every event, from which a later query can continue. It costs time for each event, so it is off by default.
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
    public SwitchParameter IncludeBookmark { get; set; }
}

---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXEvent
## SYNOPSIS
Reads Windows events: live, remote, saved or forwarded, by built-in event type, preset or filter.

## SYNTAX
### TypedFilter (Default)
```powershell
Get-EVXEvent -Filter <Object> [-PortableEvtx] [-PortableEvtxExecutable <string>] [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-DisableParallel] [-Explain] [-Describe] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-ContinueOnError] [-IncludeBookmark] [<CommonParameters>]
```

### Channel
```powershell
Get-EVXEvent [-LogName] <string[]> [[-EventId] <int[]>] [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-ProviderName <string[]>] [-Keywords <long[]>] [-Level <Level[]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-UserId <string[]>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-NamedDataFilter <hashtable>] [-NamedDataExcludeFilter <hashtable>] [-DisableParallel] [-Explain] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-FilterXPath <string>] [-Filter <Object>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-BookmarkXml <string>] [-BookmarkOffset <long>] [-IgnoreStaleBookmark] [-ContinueOnError] [-Force] [-IncludeBookmark] [<CommonParameters>]
```

### Path
```powershell
Get-EVXEvent -Path <string[]> [-PortableEvtx] [-PortableEvtxExecutable <string>] [-EventId <int[]>] [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-ProviderName <string[]>] [-Keywords <long[]>] [-Level <Level[]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-UserId <string[]>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-NamedDataFilter <hashtable>] [-NamedDataExcludeFilter <hashtable>] [-DisableParallel] [-Explain] [-Describe] [-ExecutionInfo <ref>] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-FilterXPath <string>] [-Filter <Object>] [-BookmarkXml <string>] [-BookmarkOffset <long>] [-IgnoreStaleBookmark] [-ContinueOnError] [-IncludeBookmark] [<CommonParameters>]
```

### Type
```powershell
Get-EVXEvent [-Type] <EventType[]> [-Path <string[]>] [-PortableEvtx] [-PortableEvtxExecutable <string>] [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ResolveDns] [-DnsTimeoutMs <int>] [-DnsMaxConcurrency <int>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-DisableParallel] [-ContextStorePath <string>] [-ContextAuthorization <string>] [-Where <Object>] [-Explain] [-Describe] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-ContinueOnError] [-IncludeBookmark] [<CommonParameters>]
```

### Preset
```powershell
Get-EVXEvent [-Preset] <EventMonitoringPreset> [-Path <string[]>] [-PortableEvtx] [-PortableEvtxExecutable <string>] [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ResolveDns] [-DnsTimeoutMs <int>] [-DnsMaxConcurrency <int>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-DisableParallel] [-Where <Object>] [-Explain] [-Describe] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-ContinueOnError] [-IncludeBookmark] [<CommonParameters>]
```

### Definition
```powershell
Get-EVXEvent -Definition <Object> [-Path <string[]>] [-PortableEvtx] [-PortableEvtxExecutable <string>] [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-Collector <List[string]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-DisableParallel] [-Where <Object>] [-Explain] [-Describe] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-ContinueOnError] [-IncludeBookmark] [<CommonParameters>]
```

### Provider
```powershell
Get-EVXEvent [[-EventId] <int[]>] -ProviderName <string[]> [-EventRecordId <long[]>] [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-Keywords <long[]>] [-Level <Level[]>] [-StartTime <DateTime>] [-EndTime <DateTime>] [-TimePeriod <TimePeriod>] [-UserId <string[]>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-NamedDataFilter <hashtable>] [-NamedDataExcludeFilter <hashtable>] [-DisableParallel] [-Explain] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-FilterXPath <string>] [-Filter <Object>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-BookmarkXml <string>] [-BookmarkOffset <long>] [-IgnoreStaleBookmark] [-ContinueOnError] [-Force] [-IncludeBookmark] [<CommonParameters>]
```

### Hashtable
```powershell
Get-EVXEvent [-FilterHashtable] <hashtable[]> [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-NamedDataFilter <hashtable>] [-NamedDataExcludeFilter <hashtable>] [-DisableParallel] [-Explain] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-BookmarkXml <string>] [-BookmarkOffset <long>] [-IgnoreStaleBookmark] [-ContinueOnError] [-TolerateQueryErrors] [-Force] [-IncludeBookmark] [<CommonParameters>]
```

### Xml
```powershell
Get-EVXEvent [-FilterXml] <xml> [-RecordIdFile <string>] [-RecordIdKey <string>] [-MachineName <List[string]>] [-MessageRegex <regex>] [-MaxConcurrency <int>] [-MaxEvents <long>] [-MaxEventsScanned <long>] [-ReadMode <EventReadMode>] [-MessageCulture <cultureinfo>] [-SessionTimeoutMs <int>] [-BufferCapacity <int>] [-ExpandData] [-Oldest] [-DisableParallel] [-Explain] [-ExecutionInfo <ref>] [-RemoteMessageText] [-MessageFile <string>] [-FallbackMessageCulture <cultureinfo>] [-Credential <pscredential>] [-Authentication <EventLogAuthentication>] [-BookmarkXml <string>] [-BookmarkOffset <long>] [-IgnoreStaleBookmark] [-ContinueOnError] [-TolerateQueryErrors] [-IncludeBookmark] [<CommonParameters>]
```

## DESCRIPTION
Replaces Get-WinEvent and Get-EventLog. Ask for a built-in type such as ADUserLogonFailed and get rows with who, where and when, or read any log by event ID, provider, level, time and field value.

Several computers and logs are read side by side. Event types can also come from your own JSON definitions, and a record ID file lets the next run continue where the last one stopped.

By default an event has its message but not its fields, which is faster. Add -ReadMode Full to get Data and Properties. Event types, presets and definitions always read their fields.

Messages are in English when Windows has them, on every computer, so that filters behave the same everywhere. Use -MessageCulture for another language.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXEvent -LogName Security -EventId 4624 -StartTime (Get-Date).AddHours(-1)
```

Shows only successful logons from the last hour.

### EXAMPLE 2
```powershell
Get-EVXEvent -Path C:\Logs\App.evtx -EventId 1000,1001
```

Filters specific application error IDs from an offline log.

### EXAMPLE 3
```powershell
Get-EVXEvent -LogName Security -RecordIdFile C:\temp\resume.json -RecordIdKey Sec
```

Continues from the last processed record and updates the checkpoint file.

### EXAMPLE 4
```powershell
Get-EVXEvent -Type ADUserLogonFailed -StartTime (Get-Date).AddDays(-1)
```

The event type knows its log and event IDs, and returns who, where and when as properties.

### EXAMPLE 5
```powershell
$filter = New-EVXFilter -Type ADUserLogonFailed; $filter.AllOf($filter.Fields.ObjectAffected.MatchesWildcard('EVOTEC\*'), $filter.Fields.IPAddress.MatchesSubnet('10.0.0.0/8')); Get-EVXEvent -Filter $filter -TimePeriod Last7Days
```

The filter knows its event type, so the query needs no -Type.

### EXAMPLE 6
```powershell
Get-EVXEvent -Type ADUserLogonFailed -Describe
```

Lists the logs, event IDs and fields, and where each filter runs, without reading events.

### EXAMPLE 7
```powershell
Get-EVXEvent -Definition .\ServiceChanges.json -Path .\System.evtx
```

Applies the definition-owned sources and fields while the path supplies the event container.

### EXAMPLE 8
```powershell
Get-EVXEvent -Preset RestartHistory -MachineName SRV01 -TimePeriod Last7Days
```

Combines the requests to restart, starts, stops, crashes and the updates installed before. The Tab key completes the names of the other presets.

### EXAMPLE 9
```powershell
Get-EVXEvent -LogName Security -MachineName DC1,DC2 -EventId 4740 -MaxConcurrency 8
```

Reads the account lockouts of several domain controllers side by side.

### EXAMPLE 10
```powershell
Get-EVXEvent -Path C:\Logs\Security.evtx -Oldest -ReadMode Metadata | Select-Object TimeCreated, RecordId, Id, ProviderName, MachineName | Export-Csv C:\Logs\Security-metadata.csv -NoTypeInformation
```

Skips provider message formatting, XML parsing, attachments, and bookmarks while streaming every record.

## PARAMETERS

### -Authentication
Authentication package used for remote Windows Event Log sessions.

```yaml
Type: EventLogAuthentication
Parameter Sets: TypedFilter, Channel, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values: Default, Negotiate, Kerberos, Ntlm

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -BookmarkOffset
Record offset relative to BookmarkXml. The default of one resumes after the bookmarked event.

```yaml
Type: Int64
Parameter Sets: Channel, Path, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -BookmarkXml
Native bookmark XML used as the seek origin. Returns the events after the bookmarked one, oldest first. With -Oldest:$false it goes back to the events before it.
A bookmark targets one source or one
structured QueryList session and cannot be fanned out across several independent sources.

```yaml
Type: String
Parameter Sets: Channel, Path, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -BufferCapacity
How many events may wait in memory for each other computer that is read, up to 4096. Zero uses the default of 64. It has no effect on logs of this computer and on saved files.

```yaml
Type: Int32
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Collector
Windows Event Collectors to read from. The events come from their Forwarded Events log, which is read completely and filtered afterwards, so a large one takes longer.
-MaxEventsScanned limits the search.

```yaml
Type: List`1
Parameter Sets: TypedFilter, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ContextAuthorization
Caller-authorized partition used to resolve non-shareable imported Group Policy context. Requires ContextStorePath.

```yaml
Type: String
Parameter Sets: Type
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ContextStorePath
SQLite file that preserves Group Policy names and identity history across runs.
This requires exactly -Type GroupPolicyDirectoryAudit and does not scan Active Directory or SYSVOL.

```yaml
Type: String
Parameter Sets: Type
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ContinueOnError
Continues other independent sources when a channel, computer, or file query fails.
Each isolated failure is emitted as a non-terminating PowerShell error.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential
Credentials used for remote channel or structured queries.

```yaml
Type: PSCredential
Parameter Sets: TypedFilter, Channel, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Definition
Custom EventViewerX definition instance or JSON file path.

```yaml
Type: Object
Parameter Sets: Definition
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Describe
Returns definition and field metadata without querying event sources.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Path, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DisableParallel
Reads one source at a time and formats its messages on the same thread.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DnsMaxConcurrency
Maximum number of reverse-DNS requests that may overlap. Results and checkpoints remain in event order.

```yaml
Type: Int32
Parameter Sets: Type, Preset
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -DnsTimeoutMs
Whole-request timeout in milliseconds for each optional reverse-DNS request, including dependency retries.

```yaml
Type: Int32
Parameter Sets: Type, Preset
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EndTime
End time for the event query.

```yaml
Type: DateTime
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider
Aliases: DateTo
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventId
Event identifiers used to filter results, as whole numbers or as hexadecimal text such as '0x1B80'.

```yaml
Type: Int32[]
Parameter Sets: Channel, Path, Provider
Aliases: Id
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -EventRecordId
Specific event record identifiers to retrieve.

```yaml
Type: Int64[]
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider
Aliases: RecordId
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ExecutionInfo
Receives execution counters and completion details through a PowerShell reference.

```yaml
Type: PSReference
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ExpandData
Expands event data into individual properties.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: Expand
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Explain
Returns resolved sources, native filters, managed stages, and limits without reading events.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FallbackMessageCulture
Language to use when a provider has no texts in MessageCulture. Get-EVXEvent asks for en-US first and then for the language of the current user.

```yaml
Type: CultureInfo
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Filter
Filter from New-EVXFilter.

```yaml
Type: Object
Parameter Sets: TypedFilter, Channel, Path, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FilterHashtable
One or more Get-WinEvent compatible hashtables containing LogName, Path, ProviderName, or combinations of them plus event predicates.
Arbitrary keys target named EventData fields. SuppressHashFilter adds native exclusions.
A key without a value is refused. Numbers are whole numbers such as 4, or hexadecimal text such as '0x4'.

```yaml
Type: Hashtable[]
Parameter Sets: Hashtable
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -FilterXml
A complete Windows Event Log QueryList XML document. This supports multi-channel Select
and Suppress expressions without translating or weakening the supplied query.

```yaml
Type: XmlDocument
Parameter Sets: Xml
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -FilterXPath
A native Windows Event Log XPath expression applied to every LogName, Path, or log of ProviderName.
This cannot be combined with the high-level filter parameters.

```yaml
Type: String
Parameter Sets: Channel, Path, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Force
Includes analytic and debug logs when LogName uses wildcard patterns, and those of a provider when ProviderName is used without LogName.
Windows reads such logs only from the oldest event, so use Oldest too. With Oldest, the logs of an exactly named provider are included without Force.
An explicitly named analytic or debug log never requires Force.

```yaml
Type: SwitchParameter
Parameter Sets: Channel, Provider, Hashtable
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IgnoreStaleBookmark
Allows bookmark seek to continue when the exact bookmarked record is not in the result set.

```yaml
Type: SwitchParameter
Parameter Sets: Channel, Path, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeBookmark
Adds a Windows bookmark to every event, from which a later query can continue. It costs time for each event, so it is off by default.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Keywords
Keywords used to filter events.

```yaml
Type: Int64[]
Parameter Sets: Channel, Path, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Level
Event level (e.g. Error, Warning) used for filtering.

```yaml
Type: Level[]
Parameter Sets: Channel, Path, Provider
Aliases: None
Possible values: LogAlways, Critical, Error, Warning, Informational, Verbose

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -LogName
Name of the log to query.

```yaml
Type: String[]
Parameter Sets: Channel
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -MachineName
Computer names against which to run the query.

```yaml
Type: List`1
Parameter Sets: TypedFilter, Channel, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: ComputerName, Cn, ServerName
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxConcurrency
Maximum number of independent event sources opened concurrently, and of threads that format the messages of one source.
Events keep their order.

```yaml
Type: Int32
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: NumberOfThreads
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxEvents
Maximum number of events to return.

```yaml
Type: Int64
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MaxEventsScanned
How many events to look at, at most. It is meant for filters that can not run in Windows itself, such as MessageRegex, but limits every query. Zero has no limit.

```yaml
Type: Int64
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MessageCulture
Language of the messages and display names, for live logs and saved files, such as de-DE. The default is en-US.

```yaml
Type: CultureInfo
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MessageFile
File with message texts from Export-EVXProviderMessage. It is used for messages that Windows does not have here, or not in the language of MessageCulture. The portable reader has no other messages.

```yaml
Type: String
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -MessageRegex
Filters events by matching their formatted message against the provided regular expression.

```yaml
Type: Regex
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NamedDataExcludeFilter
Hashtable filter to exclude named EventData fields when querying files.

```yaml
Type: Hashtable
Parameter Sets: Channel, Path, Provider, Hashtable
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -NamedDataFilter
Hashtable filter for named EventData fields when querying files.

```yaml
Type: Hashtable
Parameter Sets: Channel, Path, Provider, Hashtable
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Oldest
Reads events from oldest to newest. This is the default with BookmarkXml or RecordIdFile, which continue after an earlier event.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
Path to an event log file for offline analysis.

```yaml
Type: String[]
Parameter Sets: Path, Type, Preset, Definition
Aliases: PSPath
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -PortableEvtx
Reads saved files with the reader of EventViewerX instead of the one in Windows. It also works on Linux and macOS and with damaged files. Without -MessageFile it has no message texts, so -MessageRegex finds only events that carry their own text.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Path, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -PortableEvtxExecutable
Path of the evtx_dump program, to read saved files with it. EventViewerX never downloads or updates it.

```yaml
Type: String
Parameter Sets: TypedFilter, Path, Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Preset
Ready question that combines event types and a filter, such as AuthenticationHealth.

```yaml
Type: EventMonitoringPreset
Parameter Sets: Preset
Aliases: None
Possible values: AuthenticationHealth, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AccountLockouts, RestartHistory, NtlmRetirement, TierZeroChanges, DirectoryHealth, CertificateAuthority, RemoteAccess, SqlServerHealth, HyperVHealth, ClusterHealth

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ProviderName
Event provider name to filter results. With LogName or Path it narrows them; alone it reads every log the provider writes to.
It also comes from objects in the pipeline, such as those of Get-EVXProvider and Get-WinEvent -ListProvider. Their events are merged by time.

```yaml
Type: String[]
Parameter Sets: Channel, Path, Provider
Aliases: Source, Provider
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -ReadMode
How much to read of each event. Less is faster. Metadata: ID, time, computer and level. Message: also the text. StructuredData: also the fields, without the text. StructuredDataAndMessage: both, the default for event types. Full: everything. Other queries use Message by default.
Scripts written for Get-WinEvent that use .Properties[n].Value need -ReadMode Full, because Properties is empty by default. Better name the field: $_.Data['TargetUserName'] with the same -ReadMode Full, or $_.TargetUserName with -ExpandData added. A name doesn't depend on the order of the fields.

```yaml
Type: EventReadMode
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values: Metadata, Message, StructuredData, RawXml, Full, StructuredDataAndMessage

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RecordIdFile
File with the position reached in each log or saved file. The next run continues after it, from the oldest to the newest event.
A saved log with events of several computers, such as ForwardedEvents, is refused, because its record IDs are not in order.
While one run uses the file with a key, another run with the same key is refused.

```yaml
Type: String
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RecordIdKey
Identifier used when persisting record IDs to allow multiple jobs to share a file.

```yaml
Type: String
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RemoteMessageText
Returns the messages of remote events exactly as the remote computer writes them. By default this computer writes
them when both computers write the same text, which saves a network round trip per event. The first events of every
kind and one in 256 after that are compared, and kinds that differ keep the remote text. Codes such as %%1936 that
the remote computer can't name are named. Local sources ignore this option.

```yaml
Type: SwitchParameter
Parameter Sets: TypedFilter, Channel, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ResolveDns
Looks up the names of IP addresses in event types that support it. When that fails, the event says so and is still returned.

```yaml
Type: SwitchParameter
Parameter Sets: Type, Preset
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SessionTimeoutMs
Overrides both remote connection and no-progress read timeouts in milliseconds.
Zero uses Settings.SessionTimeoutMs for connection establishment and
Settings.QuerySessionTimeoutMs for reading.

```yaml
Type: Int32
Parameter Sets: TypedFilter, Channel, Type, Preset, Definition, Provider, Hashtable, Xml
Aliases: TimeoutMs
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StartTime
Start time for the event query.

```yaml
Type: DateTime
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider
Aliases: DateFrom
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TimePeriod
Relative time period for filtering events. Periods in days, such as Last7Days, start at midnight, so today comes on top. Last1Hour, Last24Hours and the others with a number of hours or minutes go back exactly that long. CurrentHour and PastHour are full hours of the clock.

```yaml
Type: TimePeriod
Parameter Sets: TypedFilter, Channel, Path, Type, Preset, Definition, Provider
Aliases: None
Possible values: PastHour, CurrentHour, PastDay, CurrentDay, PastMonth, CurrentMonth, PastQuarter, CurrentQuarter, Last3Days, Last7Days, Last14Days, Last1Hour, Last2Hours, Last3Hours, Last6Hours, Last12Hours, Last16Hours, Last24Hours, Today, Yesterday, Everything, TillLastMonday, TillLastTuesday, TillLastWednesday, TillLastThursday, TillLastFriday, TillLastSaturday, TillLastSunday, Last15Minutes, Last30Minutes, Last30Days

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TolerateQueryErrors
Allows a structured QueryList to continue when one path cannot be evaluated.

```yaml
Type: SwitchParameter
Parameter Sets: Hashtable, Xml
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Type
One or more built-in event types, such as ADUserLogonFailed. Each knows its logs and event IDs.

```yaml
Type: EventType[]
Parameter Sets: Type
Aliases: NamedEvent, NamedEvents
Possible values: ADComputerCreateChange, ADComputerDeleted, ADComputerChangeDetailed, ADGroupMembershipChange, ADGroupEnumeration, ADGroupChange, ADGroupCreateDelete, ADGroupChangeDetailed, ADGroupPolicyChanges, ADGroupPolicyEdits, ADGroupPolicyLinks, ADGroupPolicyChangesDetailed, GpoCreated, GpoDeleted, GpoModified, ADLdapBindingSummary, ADLdapBindingDetails, ADUserCreateChange, ADUserStatus, ADUserChangeDetailed, ADUserLockouts, ADUserLogon, ADUserLogonNTLMv1, ADUserLogonFailed, ADUserUnlocked, ADUserPrivilegeUse, ADUserRightsAssignment, KerberosTGTRequest, KerberosServiceTicket, KerberosTicketFailure, KerberosPolicyChange, ADOrganizationalUnitChangeDetailed, ADOtherChangeDetailed, ADSMBServerAuditV1, LogsClearedSecurity, LogsClearedOther, LogsFullSecurity, NetworkAccessAuthenticationPolicy, CertificateIssued, AuditPolicyChange, FirewallRuleChange, DhcpLeaseCreated, BitLockerKeyChange, BitLockerSuspended, DeviceRecognized, DeviceDisabled, ObjectDeletion, ScheduledTaskDeleted, ScheduledTaskCreated, OSCrash, OSBugCheck, OSStartup, OSShutdown, OSUncleanShutdown, OSStartupSecurity, OSCrashOnAuditFailRecovery, OSTimeChange, WindowsUpdateFailure, ClientGroupPoliciesApplication, ClientGroupPoliciesSystem, HyperVVirtualMachineShutdown, HyperVVirtualMachineStarted, IISSiteBindingFailure, HyperVCheckpointCreated, IISSiteStopped, ExchangeDatabaseMounted, DfsReplicationError, SqlDatabaseCreated, SyncCompleted, AADConnectStagingEnabled, AADConnectStagingDisabled, AADConnectPasswordSyncFailed, AADConnectRunProfile, AADSyncCycleStage, AADSyncProvisionCredentialsPing, AADSyncPasswordHashSyncStatus, AADSyncImportStatus, AADSyncFilterStatus, NetworkMonitorDriverLoaded, NetworkPromiscuousMode, ActiveDirectoryAuthentication, ActiveDirectoryAccountLifecycle, ActiveDirectoryChanges, GroupPolicyActivity, KerberosActivity, OperatingSystemLifecycle, WindowsSecurityChanges, EntraConnectHealth, NetworkSecurity, InfrastructureHealth, ScheduledTaskEnabled, ScheduledTaskDisabled, ScheduledTaskUpdated, FirewallRuleAdded, FirewallRuleDeleted, DefenderThreatDetected, DefenderThreatAction, DefenderConfigurationChanged, ScheduledTaskActivity, FirewallRuleActivity, DefenderSecurity, AuthenticationHealth, GroupPolicyDirectoryAudit, KerberosKdcRc4Audit, ApplicationCrash, ApplicationHang, ServiceFailure, DiskError, FileSystemError, StorageReset, HardwareError, DisplayDriverReset, BootPerformance, ShutdownPerformance, StartupDegradation, ShutdownDegradation, ProcessCreation, RestartRequested, ServiceInstalled, ServiceInstalledSecurity, ServiceStartTypeChanged, RemoteDesktopSession, RemoteDesktopConnection, RemoteDesktopSignInFailed, ScheduledTaskFailed, GroupPolicyFailed, DefenderProtectionChanged, DefenderRuleTriggered, MemoryExhausted, TemporaryProfileUsed, WindowsUpdateInstalled, TrustChanged, DomainPolicyChanged, DsrmPasswordChanged, SidHistoryChanged, ManagedServiceAccountPasswordRead, ADReplicationProblem, ADDatabaseNotBackedUp, LdapChannelBindingFailed, LdapChannelBindingSummary, LdapExpensiveSearch, SamRequestBlocked, NetlogonWeakConnection, SysvolReplicationState, SmbClientNotProtected, AuthenticationPolicyFailure, KerberosCertificateMappingProblem, CertificateAuthorityChanged, CertificateRevoked, CertificateRequested, CertificateTemplateChanged, CertificateAuthorityProblem, LapsPasswordUpdated, LapsFailure, NtlmDomainUsage, NtlmRestriction, NtlmCredentialValidation, DnsZoneChanged, DnsRecordChanged, DnsDynamicUpdate, DnsServerSettingChanged, HyperVVirtualMachineStateChanged, HyperVVirtualMachineFailure, HyperVVirtualMachineLifecycle, HyperVOperationFailed, HyperVMigration, HyperVReplicationProblem, ClusterResourceFailed, ClusterNodeLost, ClusterNetworkProblem, ClusterStorageProblem, ClusterRoleMoved, SqlBackup, SqlRestore, SqlDatabaseProblem, SqlLoginFailed, NtlmUsage

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -UserId
User identifier used to filter events.

```yaml
Type: String[]
Parameter Sets: Channel, Path, Provider
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Where
Condition on the fields of the event type: a script block, a condition from New-EVXFilter, JSON text or a JSON file.

```yaml
Type: Object
Parameter Sets: Type, Preset, Definition
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`
- `System.Collections.Hashtable[]`
- `System.Xml.XmlDocument`

## OUTPUTS

- `EventViewerX.EventObject`
- `EventViewerX.EventTypeRecord`
- `EventViewerX.GroupPolicyAuditRecord`
- `EventViewerX.CustomEventRecord`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md)
- [Show-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Show-EVXEvent.md)
- [Watch-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md)
- [Export-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md)
- [Measure-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Measure-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

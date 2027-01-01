# Feature guide

Every area of EventViewerX and PSEventViewer with examples and the details that matter when you automate it. For a short
overview, start with the [README](../README.md).

- [PowerShell quick start](#powershell-quick-start)
- [Saved files and portable readers](#saved-files-and-portable-readers)
- [Read modes](#read-modes)
- [Filtering parity](#filtering-parity)
- [Large logs and direct export](#large-logs-and-direct-export)
- [Checkpoints, bookmarks, and real-time events](#checkpoints-bookmarks-and-real-time-events)
- [Provider, channel, classic log, and collector administration](#provider-channel-classic-log-and-collector-administration)
- [Writing events](#writing-events)
- [Custom providers without the Windows SDK](#custom-providers-without-the-windows-sdk)
- [C# quick start](#c-quick-start)
- [Detection, Sigma, and correlation](#detection-sigma-and-correlation)
- [Typed reports, Excel, HTML, and email](#typed-reports-excel-html-and-email)
- [Optional local event history](#optional-local-event-history)
- [Portable host and event-triggered automation](#portable-host-and-event-triggered-automation)
- [Native PowerShell parity](#native-powershell-parity)
- [PowerShell command surface](#powershell-command-surface)
- [Native AOT](#native-aot)
- [Runtime dependencies](#runtime-dependencies)

## PowerShell quick start

```powershell
# Fast system-field scan. No provider message or XML is materialized.
Get-EVXEvent -LogName Security -EventId 4624, 4625 `
    -TimePeriod Last24Hours -ReadMode Metadata -MaxEvents 1000

# English messages, where the provider has them.
Get-EVXEvent -LogName System -Level 1, 2 `
    -ReadMode Message -MessageCulture en-US -MaxEvents 100

# Provider-only discovery searches all channels linked to the provider. Analytic and debug logs need -Oldest,
# because Windows reads them only from the oldest event.
Get-EVXEvent -ProviderName Microsoft-Windows-Kernel-General `
    -EventId 12 -ReadMode Metadata -MaxEvents 10

# Get-WinEvent-compatible hashtable, including a named EventData key.
Get-EVXEvent -FilterHashtable @{
    LogName       = 'Security'
    Id            = 4625
    StartTime     = (Get-Date).AddHours(-1)
    TargetUserName = 'alice'
} -MaxEvents 100

# Offline EVTX, oldest first.
Get-EVXEvent -Path C:\Logs\Security.evtx -Oldest `
    -ReadMode StructuredData `
    -NamedDataFilter @{ TargetUserName = 'alice' }

# Explicit portable parser for Linux/macOS or parser-independent validation.
# Provider-formatted Message is unavailable. The newest events come first, also in a
# log that has wrapped, and -MaxEvents stops there. Only the header of the older 64 KB
# chunks is checked.
Get-EVXEvent -Path ./Security.evtx -PortableEvtx -MaxEvents 100 `
    -ReadMode StructuredData

# Explicit alternate portable engine; EVX never installs the tool.
# -Oldest keeps its memory bounded.
Get-EVXEvent -Path ./ForwardedEvents.evtx `
    -PortableEvtxExecutable ./evtx_dump -Oldest `
    -ReadMode StructuredData

# Query several remote hosts. Healthy targets can continue when one fails.
Get-EVXEvent -LogName Security -MachineName DC01, DC02 `
    -EventId 4740 -MaxConcurrency 4 -ContinueOnError -MaxEvents 500

# Query reusable event types. The type owns its logs, providers, IDs, and projection.
Get-EVXEvent -Type ADUserLogonFailed, ADUserLockouts `
    -MachineName DC01, DC02 -TimePeriod Last24Hours -MaxEvents 500

# Built-in authentication-health monitoring: NTLMv1, weak Kerberos, and LDAP signing.
Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last24Hours

# Preserve event-derived GPO name history without scanning AD or SYSVOL.
Show-EVXEvent -Type GroupPolicyDirectoryAudit `
    -ContextStorePath C:\ProgramData\EventViewerX\context.db `
    -TimePeriod PastMonth -HtmlPath .\GroupPolicy-Audit.html

# Build a bounded daily trend and render it through the normal report surface.
Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last7Days |
    Measure-EVXEvent -GroupBy Type,SourceComputer -Bucket Day -Top 10 |
    Show-EVXEvent -HtmlPath .\Authentication-Trend.html

# Discover the domain fields, build an exact typed predicate, and inspect its fast path.
$typed = New-EVXFilter -Type ADUserLogonFailed
$typed.Fields | Get-Member -MemberType Property
$typed.Fields.ObjectAffected |
    Select-Object Name, Description, ValueType, FilterStage, SupportedOperators
Get-EVXEvent -Type ADUserLogonFailed `
    -Where { $_.ObjectAffected -like 'CONTOSO\*' -and $_.IpAddress -notin @('-', '::1') } `
    -TimePeriod Last24Hours -Explain

# One query, two polished files, and the same typed rows for downstream automation.
$report = Show-EVXEvent -Type ActiveDirectoryAuthentication `
    -Collector WEC01 -TimePeriod Last24Hours `
    -HtmlPath .\Authentication.html -ExcelPath .\Authentication.xlsx `
    -PassThru

# Build a typed filter once and reuse it across query, export, watcher, and WEC.
$failedLogon = New-EVXFilter -EventId 4625 -TimePeriod Last24Hours `
    -NamedDataExcludeFilter @{ TargetUserName = 'svc_legacy' }
Get-EVXEvent -LogName Security -Filter $failedLogon -ReadMode StructuredData
```

See the focused scripts in [Examples](../Module/Examples/) for live, remote, offline,
export, watcher, catalog, administration, collector, event-writing, and
PowerShell-script-recovery workflows.

### Source availability

`evx types` lists every event type with its providers. `UnavailableReason` says
why a type can't be used, and so do `EventTypeCatalog.GetDefinition(type)` and
`Get-EVXRequirement`.

Windows records no reliable event for five types: `DhcpLeaseCreated`,
`SqlDatabaseCreated`, `NetworkPromiscuousMode`, `HyperVCheckpointCreated` and
`AADConnectRunProfile`. DHCP leases are in a text log. SQL Server event 17137
is a start and 1802 a failed CREATE DATABASE. NDIS 10400 and 10401 are a reset
and a time stamp notice.

Their names stay, and a query for one of them fails with the reason. Combined
types such as `NetworkSecurity` don't include them.

A type can read several logs, and not every computer has all of them. A log that
is missing or that you may not read is named in an error, and you still get the
events of the others. When the only log can't be read, the query fails.

For example:

```powershell
Get-EVXEvent -Type AADSyncCycleStage,AADSyncImportStatus,AADSyncPasswordHashSyncStatus
Test-EVXReadiness -Type AADSyncCycleStage
Get-EVXRequirement -Type SqlDatabaseCreated
```

The `eventviewerx.endpoint-protection` pack 1.0.1 withdraws
`EVX-ENDPOINT-0011`, whose NDIS selectors do not prove promiscuous mode.
`EVX-ENDPOINT-0010` reports packet-monitor driver service activity. Pack coverage
inspection and historical detection replay can still describe retained types
whose native source is unavailable.

Availability follows the selected registration. A host can register its own
verified source factory for a published identifier before catalog initialization;
the historical built-in selector remains unavailable when that factory is not selected.

Generic channel, provider and saved-file queries remain available for inspecting
the original telemetry. Existing stored rows are retained; the unavailable source
explanation also appears when a report uses one of these legacy type contracts.
A zero event count on an otherwise supported rule means there was no retained
match in that query, not that its audit configuration is complete.

## Saved files and portable readers

In this project, **offline** means reading a saved `.evtx` file instead of an
active channel. The default saved-file path still uses Windows Eventing APIs.
`EventViewerX.Evtx` is an optional reader for Linux, macOS,
and Windows; it plugs into the core `ISavedEventReader` contract and therefore
feeds the same typed projection, detection, reporting, and storage pipeline.
It parses the file itself and adds no third-party packages. There is no
`EventViewerX.Offline` package.

Both portable adapters show messages only with a file from
`Export-EVXProviderMessage` (`-MessageFile`, or `MessageFile` in .NET), and support standard
XPath 1.0 rather than every Windows Event Log XPath extension. The managed
`EvtxSavedEventReader` requires no external executable. It is opt-in on Windows
because it can't read the messages of the providers itself. It keeps reading files that Windows rejects as
damaged and reports each damaged header, chunk, or record as a diagnostic.
Pass a diagnostic handler, because skipped data is not visible without one.
Damage never stops the read. Each damaged record is skipped and counted (`EVXEVTX202`), and
a character that XML cannot hold is replaced by U+FFFD (`EVXEVTX203`).
The [fidelity gate](../Benchmarks/EvtxFidelity/README.md) compares both paths.

Values use the same text as Windows: timestamps such as
`2026-01-02T03:04:05.1234567Z`, GUIDs in braces, binary data as plain
hexadecimal digits, and one `Data` element per item of a string array.

Managed template records use compact XML with the original event namespace.
Use namespace-aware XML queries or the normalized `Data` and metadata fields;
raw XML whitespace and namespace declarations are not a stable serialization
contract. The adapter preserves special
characters and XML-valid whitespace instead of applying a
display-oriented string cleanup.

The managed adapter also recognizes literal BinXML records produced by rendered
WEC subscriptions and routes them through a bounded, spec-aligned EVX reader.
It preserved all 653 records from the archived ForwardedEvents fidelity fixture
with complete identity parity; the retained sanitized archive fixture exercises
that path on Windows and Linux CI. `EvtxDumpSavedEventReader` remains an explicit
alternate parser: it executes a caller-owned `evtx_dump` path, never downloads
or updates the tool, and normalizes streaming JSONL into the same EVX contracts.
Its timestamps are precise to one microsecond rather than the final
100-nanosecond FILETIME digit, and the retained truncated fixture is handled
only by the managed adapter. Keep diagnostics enabled for either engine.

## Read modes

The general query default is `Message`: it gives interactive users readable
events without paying for XML and structured payload parsing. Choose an
explicit mode for automation and benchmarks.

| Read mode | Materialized work | Best use |
| --- | --- | --- |
| `Metadata` | System fields only. No message, XML, payload dictionary, attachments, or bookmark unless requested. | Counts, timelines, filtering, record IDs, compact scans. |
| `Message` | Metadata, provider display values, provider-formatted message, and lazy parsed message fields. | Human-readable triage and text search. |
| `StructuredData` | Metadata, typed properties, raw XML, and named/unnamed payload data. No formatted message. | Field automation, `-ExpandData`, and schema-preserving analysis. |
| `RawXml` | Metadata and raw event XML without provider formatting or typed payload projection. | Lowest-cost XML streaming and custom downstream parsers. |
| `Full` | Message and structured data together, including decoded attachments when present. | Consumers that genuinely need every projection. |

The portable reader fills `Data`, but not the typed `Properties`, in every mode.

Bookmarks are opt-in with `-IncludeBookmark`. The returned event's
`BookmarkXml` property is portable across Windows PowerShell 5.1 and
PowerShell 7 and can be passed directly to a later `-BookmarkXml` query, which
returns the events after it, oldest first.
Provider formatting is often the largest per-record cost; use `Metadata`,
`RawXml`, or `StructuredData` when a formatted message is not needed.

```powershell
# English first, then another installed resource culture if English is absent.
Get-EVXEvent -LogName Application -ReadMode Message `
    -MessageCulture en-US -FallbackMessageCulture de-DE
```

`Show-EVXEvent` has the same two parameters, and `evx query` and `evx measure`
have `--language`. The language has to be installed on the computer that writes
the message. `-FallbackMessageCulture` is used for each event without a text in
the first language, and any language the computer has when both are missing.
`Get-EVXEvent`, `Export-EVXEvent`, `Watch-EVXEvent` and `Start-EVXWatcher` ask for
English first and then for your language. The other commands and `evx` start with
the language of the program.

An event exposes message-render status, so a missing provider resource is not
silently treated as a valid empty message.

## Filtering parity

Most `Get-WinEvent` queries work when only the name is changed to
`Get-EVXEvent`:

- `-LogName`, `-ProviderName`, `-Path`, `-FilterHashtable`, and `-FilterXml`,
  and `-FilterXPath` with the first three;
- arrays and wildcards for channels, providers, and files;
- ID, record ID, time, level, keyword, user, unnamed `Data`, and named
  EventData keys;
- QueryList `Select` and `Suppress` clauses, with truthful per-query
  diagnostics through `-TolerateQueryErrors`;
- credentials and authentication for remote Windows Event Log sessions;
- newest-first or `-Oldest`, `-MaxEvents` as a 64-bit count, and cancellation.

These forms are different:

| `Get-WinEvent` | `Get-EVXEvent` |
| --- | --- |
| `-ListLog`, `-ListProvider` | `Get-EVXLog` and `Get-EVXProvider` |
| `-Credential` with `-Path`, or for this computer | Refused. Files and local logs are read with your own account. |
| `-ComputerName` of another computer with a hashtable that has only `Path` | Refused, because files are always read by this computer. Use a network path such as `\\SRV01\Logs\Security.evtx`. The name of this computer works. |
| Of several providers from the pipeline, only the last is read | All are read and merged by time. |
| Several log names from the pipeline are merged by time | They are read one after another. Use `-LogName` with all names to merge them. |
| An error when no event matches | No output and no error. |
| An error for each provider name that doesn't exist | The names that exist are read. An error comes only when none does. |
| `-MaxEvents 0` is refused | `0` means no limit. |
| Text in `StartTime` or `EndTime` of `-FilterHashtable` that isn't a date gives an error, and events of any time still come | The query is refused. |
| A UTC `DateTime` in `-FilterHashtable` is taken for local time, and its fraction of a second is dropped | The exact time is used. Text is read the same way in both: in the date format of the current culture, so prefer `2026-12-30`. |
| `.Properties[n].Value` | Empty by default. Add `-ReadMode Full` and it has the same values in the same order. Better name the field: `$_.Data['TargetUserName']` with `-ReadMode Full`, or `$_.TargetUserName` with `-ExpandData` added. |
| `ToXml()` and `Bookmark` | `XMLData` with `-ReadMode Full`, and `BookmarkXml` with `-IncludeBookmark`. |

PSEventViewer additionally provides reusable `EventFilter` objects,
`-NamedDataFilter`,
`-NamedDataExcludeFilter`, `-MessageRegex`, time-period shortcuts,
multi-source concurrency, per-source failure continuation, output expansion,
native bookmarks, and durable checkpoints.

Named-data exclusions are emitted as native QueryList `Suppress` clauses.
This keeps events that do not contain the named field—something the Windows
Event Log raw XPath subset cannot express safely with `!=`. Consequently,
`New-EVXFilter -NamedDataExcludeFilter -LogName ...` returns QueryList XML.
The `-AsXPath` form rejects native suppressions rather than producing a
subtly incorrect filter.

The canonical filter workflow is typed first and text only when another tool
requires it:

```powershell
$filter = New-EVXFilter -EventId 4624, 4625 -TimePeriod Last24Hours

# Reuse the same object in PSEventViewer.
Get-EVXEvent -LogName Security -Filter $filter
Export-EVXEvent -LogName Security -Filter $filter `
    -OutputPath C:\Exports\Security.jsonl -Format JsonLines

# Compile it for a native consumer when needed.
Get-WinEvent -LogName Security -FilterXPath (
    New-EVXFilter -EventId 4624, 4625 -TimePeriod Last24Hours -AsXPath
)
```

Typed definitions add a discoverable predicate layer above native event-log
filters. `New-EVXFilter -Type` and `-Definition` return a builder whose
`Fields` properties are the actual domain schema, including aliases,
descriptions, value kinds, supported operators, and whether each comparison
can be pushed down. PowerShell tab completion therefore exposes `Who`,
`IpAddress`, `Action`, and other meaningful fields without requiring users to
invent a hashtable key or memorize provider XML.

```powershell
$auth = New-EVXFilter -Type ActiveDirectoryAuthentication
$auth.AllOf(
    $auth.Fields.Who.MatchesWildcard('CONTOSO\*'),
    $auth.Fields.IpAddress.NotIn('-', '::1'))

Get-EVXEvent -Filter $auth -TimePeriod Last24Hours

# The script-block form accepts only a restricted comparison expression. It is
# parsed, never invoked, so commands and unrelated variables are rejected.
Get-EVXEvent -Type ActiveDirectoryAuthentication `
    -Where { $_.Who -like 'CONTOSO\*' -and $_.IpAddress -notin @('-', '::1') }

# Inspect the complete schema or plan without reading event sources.
Get-EVXEvent -Type ADUserLogonFailed -Describe
New-EVXFilter -Type ADUserLogonFailed `
    -Where { $_.ObjectAffected -like 'CONTOSO\*' } -Explain
```

`-Explain` returns the planned native/managed stages without reading events.
Common metadata is pushed into Windows Event Log or SQLite columns;
the complete predicate is always verified against the normalized typed row.

`Get-EVXEvent -Explain` returns an `EventQueryExplanation` for raw, built-in,
and custom queries, with or without `-Where`. Its `Sources` show resolved channels
or files, native XPath/QueryList partitions, read mode, and source limits.
`ManagedStages`, `CandidateLimit`, and `ResultLimit` describe the remaining work.
Typed predicate details remain available through `PredicatePlan` and the
forwarding `NativeFilter`, `ManagedPredicate`, and `Steps` properties.
Code that checked the old `Get-EVXEvent -Explain` result type should accept
`EventQueryExplanation`; `New-EVXFilter -Explain` retains its predicate-only result.
Checkpoint generation/boundary validation is deferred to execution. Offline
wildcard suppression that requires enumerating provider names needs explicit
provider names for `-Explain`; persistent Group Policy context also requires execution.

```powershell
Get-EVXEvent -Path .\Security.evtx -EventId 4624 -MaxEvents 100 -Explain

$execution = $null
Get-EVXEvent -LogName System -MaxEvents 100 -ReadMode Metadata `
    -ExecutionInfo ([ref] $execution)
$execution
```

Raw queries return `EventQueryExecutionInfo`: candidate reads, accepted output,
managed rejections, source failures, priming/read time, completion, and cancellation.
Async C# batch reads also report current and peak buffered output, including one
pending producer write. Duration includes time waiting for the consumer; source
read duration is cumulative and concurrent reads may overlap. Early pipeline
termination leaves `Completed` false. Typed, custom, and persistent Group Policy
queries return their existing domain-specific execution information. C# callers
pass a fresh diagnostics instance to `EventLogBatchEngine.Read` or `ReadAsync`.

The predicate model is portable JSON. Generate it from the discoverable
builder instead of hand-authoring a provider hashtable, then use the same file
from the low-startup CLI:

```powershell
$auth = New-EVXFilter -Type ADUserLogonFailed
$auth.Fields.ObjectAffected.MatchesWildcard('CONTOSO\*').ToJson() |
    Set-Content -LiteralPath .\failed-logons.filter.json -Encoding utf8

evx query --type ADUserLogonFailed `
    --where .\failed-logons.filter.json --explain
```

```powershell
$xml = @'
<QueryList>
  <Query Id="0">
    <Select Path="Security">*[System[(EventID=4624 or EventID=4625)]]</Select>
    <Suppress Path="Security">*[EventData[Data[@Name="TargetUserName"]="svc-noisy"]]</Suppress>
  </Query>
</QueryList>
'@

Get-EVXEvent -FilterXml $xml -ReadMode StructuredData -MaxEvents 1000
```

## Large logs and direct export

`Get-EVXEvent` streams detached records. `Export-EVXEvent` is faster for a
durable file because the compiled cmdlet connects the shared engine directly
to the writer.

```powershell
# Lowest-overhead, byte-stable interchange representation.
Export-EVXEvent -Path C:\Logs\Security.evtx `
    -OutputPath C:\Exports\Security.xml -Format Xml -Oldest -Force

# Complete structured output with deterministic English messages.
Export-EVXEvent -Path C:\Logs\Security.evtx `
    -OutputPath C:\Exports\Security.jsonl -Format JsonLines `
    -ReadMode Full -MessageCulture en-US -Oldest -Force

# Bounded remote export written on the caller.
Export-EVXEvent -LogName System -MachineName DC01 `
    -OutputPath C:\Exports\DC01-System.csv -Format Csv `
    -ReadMode Message -MessageCulture en-US -BufferCapacity 64 -Force

# Native EVTX export, with provider resources archived for portability.
Export-EVXEvent -LogName System `
    -OutputPath C:\Exports\System.evtx -Format Evtx `
    -ArchiveResources -Force
```

CSV and JSON Lines honor `ReadMode`. XML streams raw native event XML inside
one well-formed `Events` document. Native EVTX export is local-only because
Windows creates the file in the target session; remote CSV, JSON Lines, and XML
are supported.

Exports write a temporary sibling, flush and optionally hash it, and atomically
promote it only after success. Cancellation or a corrupt input does not replace
an existing destination. With `-MaxEvents`, a portable export stops at the limit,
so damage after that point is not noticed and the finished export does replace
the file. Use `-SkipHash` only when another layer already
validates integrity.

Native EVTX message resources are companion files in `LocaleMetaData`, rather
than embedded messages in the EVTX. Keep that directory alongside the exported
log when copying it to another computer. `Update-EVXLogArchive` archives resources
for an existing native export while preserving its EVTX bytes. Native export
stages the log and resources with the final log basename, then publishes the
completed files while holding ownership of that destination across processes.
Replacing an EVTX retires its old locale companions, including when the new
export omits resources. Adding resources to an unchanged EVTX keeps its other
locales. Neighboring archives keep their companion files.

Provider-resource archival also needs Windows to access the installed provider
metadata and write its companion files. If an archive attempt reports access
denied or Windows error 267 ("The directory name is invalid"), verify that the
export and its parent directory exist, then retry `Update-EVXLogArchive` in an
elevated PowerShell terminal. Windows can report 267 for an unelevated archive
attempt even when the same file archives successfully after elevation. Exporting
the EVTX alone can succeed under that unelevated token.

To distinguish a native Windows failure from EventViewerX staging, copy the
export to a separate directory and run `wevtutil al <full-path-to-copy> /l:en-US`
under the same token. This command adds companion resources to the copy. Compare
the result in an elevated terminal before changing provider registration,
directory permissions, or the Event Log service.

A publication failure restores attempted replacements and retired companions.
File replacement keeps a native recovery copy; if recovery itself fails, the
exception identifies the retained recovery file or directory. These guarantees
cover reported operation failures, rather than an abrupt process or machine
shutdown between file operations.

## Checkpoints, bookmarks, and real-time events

```powershell
# Durable polling checkpoint. Progress is scoped by source and generation.
Get-EVXEvent -LogName Security -EventId 4625 `
    -RecordIdFile "$env:TEMP\failed-logons.state" `
    -RecordIdKey security-failures

Reset-EVXEventCheckpoint `
    -Path "$env:TEMP\failed-logons.state" `
    -Key security-failures -PassThru

# Bounded native subscription exposed as a PowerShell watcher.
$watcher = Start-EVXWatcher -Name FailedLogons `
    -LogName Security -EventId 4625 -Start Future `
    -StopAfter 10 -TimeOut (New-TimeSpan -Minutes 30) `
    -Action { param($Event) $Event | Select-Object Id, TimeCreated, Data }

Stop-EVXWatcher -Id $watcher.Id -Confirm:$false
```

When `-Key` (or its `-RecordIdKey` alias) is supplied, the reset covers both
the base key and every existing per-source checkpoint derived from it.

The C# `EventLogSubscription` uses native `EvtSubscribe`, bounded channels,
real backpressure, explicit start/bookmark behavior, cancellation, and
terminal/non-terminal failure reporting.

## Provider, channel, classic log, and collector administration

```powershell
# Detached provider metadata; -IncludeEvents adds template definitions.
Get-EVXProvider -Name Microsoft-Windows-PowerShell -IncludeEvents
Get-EVXProvider -Name 'Microsoft-Windows-Kernel-*' -NameOnly

# Channel inventory and health probe.
Get-EVXLog -LogName 'Microsoft-Windows-PowerShell/*' -Force
Test-EVXLog -LogName System -MaxEventsToScan 100
$channelSecurity = (Get-EVXLog -LogName Security).Security
$channelSecurity.DaclState
$channelSecurity.AccessRules | Select-Object TrusteeSid, IsAllow, IsDeny, AccessMask, IncludesReadRight

# Manifest channel policy.
Set-EVXLog -LogName Microsoft-Windows-PowerShell/Operational `
    -Enabled $true -MaximumSizeMB 64 -Mode Circular

# Classic log and source lifecycle.
New-EVXLog -LogName Contoso-App -ProviderName Contoso-App-Source `
    -MaximumKilobytes 20480 -OverflowAction OverwriteAsNeeded
New-EVXSource -LogName Application -SourceName Contoso-App
Clear-EVXLog -LogName Contoso-App -BackupPath C:\EventBackups\Contoso-App.evtx
Remove-EVXSource -LogName Application -SourceName Contoso-App
Remove-EVXLog -LogName Contoso-App

# Collect events of other computers: set up, check, extend and remove.
Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02
Test-EVXCollector
Get-EVXForwarding -ComputerName DC01,DC02
Add-EVXCollectorSource -Name DomainControllers -SourceComputer DC03
Uninstall-EVXCollector -Name DomainControllers

# Windows Event Collector readiness, source-initiated definitions, and runtime health.
Get-EVXCollectorSubscription -Readiness
$domainControllersSid = (Get-ADGroup 'Domain Controllers').SID.Value
$subscription = New-EVXCollectorSubscription `
    -Name 'Domain controller authentication' `
    -SubscriptionType SourceInitiated `
    -CollectorHostName WEC01.ad.contoso.com `
    -AllowedSourceSid $domainControllersSid `
    -Type ActiveDirectoryAuthentication `
    -Description 'Typed authentication events from domain controllers'
$subscription | Set-EVXCollectorSubscription `
    -InitializeCollector -Confirm:$false
$subscription.SourceSubscriptionManagerValue
Get-EVXCollectorSubscription -Name $subscription.SubscriptionId `
    -IncludeRuntimeStatus
Get-EVXCollectorSubscription -Name $subscription.SubscriptionId `
    -IncludeSourceAuthorization | Select-Object -ExpandProperty SourceAuthorization
Set-EVXCollectorSubscription -Name 'Domain Controllers' `
    -Enabled $true -Confirm:$false
```

Collector inventory can target a remote collector. Updates are deliberately
local-only because the Windows Event Collector write API does not define a
remote session contract. Source-initiated forwarding additionally requires the
returned `SourceSubscriptionManagerValue` in the sources' Event Forwarding
SubscriptionManager policy. Security-log forwarding runs as Network Service,
so preserve the channel's existing access descriptor and grant that identity
read access where it is not already present. Domain controllers require their
Domain Controllers group SID (RID 516) or explicit computer SIDs; the generic
Domain Computers ACE is not sufficient. Runtime status exposes processed-event
counters, source heartbeats, and the exact Windows error codes.
Channel access rules are raw DACL entries, not an effective-access calculation
for a particular account. The opt-in source-authorization read runs locally on
the collector and separates domain-computer SDDL from non-domain certificate
issuer and subject policy. A missing or unparseable descriptor is reported as
unavailable, never as an empty permission list; use PowerShell remoting to
inspect source authorization on another collector.
Affected Windows Server 2025 builds can crash the Event Log service while
evaluating any filtered native XPath against `ForwardedEvents`. EventViewerX
therefore opens that collector channel once with `*` and applies the complete
typed selection to every event it reads, also with a time limit, because
computers can deliver old events late. Direct live logs and
EVTX files retain their selective native-query fast path. Raw filtered XPath
and structured `QueryList` input for `ForwardedEvents` are rejected before they
can trigger the operating-system defect. Use `-MaxEventsScanned` for an
explicit generic collector scan ceiling; typed/custom queries apply their
`MaxCandidates` ceiling to the raw collector stream on this compatibility path.

## Writing events

Classic Event Log sources and manifest/ETW providers are different Windows
contracts, so the module keeps them explicit.

```powershell
# Classic log write. Source creation is an explicit administrative opt-in.
Write-EVXEvent -LogName Application -ProviderName Contoso-App `
    -Id 1000 -Message 'Service started' -CreateSource

# Registered manifest provider write. Values are validated against the
# provider template and converted to the declared native types.
$result = Write-EVXEvent `
    -ProviderName Microsoft-Windows-PowerShell `
    -Id 4100 `
    -Payload @('Context', 'User data', 'Payload')

$result | Select-Object Success, NativeStatus, PayloadCount, Definition
```

`Write-EVXEvent` resolves an exact provider event/version, rejects ambiguous
versions, validates payload count and types, enforces native ETW size limits,
and owns the native provider registration. Add `-ActivityId` and
`-RelatedActivityId` to correlate the events of one operation; `Get-EVXEvent`
returns both.

Windows reports success for a manifest event even when its channel is disabled
and nothing records it. `HasListener` is `False` when nothing was listening just
before the write, and `Write-EVXEvent` shows a warning.

### Which way should I write?

| You want | Use | Time per event |
| --- | --- | ---: |
| Named, typed fields that people can filter on | [Your own provider](#custom-providers-without-the-windows-sdk) and `Write-EVXEvent -Data` | 491 µs |
| Many of those events | Pipe the hashtables to one `Write-EVXEvent`, or keep a `ResolvedManifestEventWriter` open in C# | 4.7 µs, C# 2 µs |
| A text message in a classic log such as Application | `Write-EVXEvent -LogName` | 279 µs |
| Many text messages | Pipe them to one `Write-EVXEvent`, or keep a `ClassicEventWriter` open in C# | 39 µs, C# 32 µs |

For comparison, `New-WinEvent` took 7,391 µs per event, and `Write-EventLog` in
Windows PowerShell 5.1 took 418 µs. The other numbers are from PowerShell 7 and
.NET 10; the [event writing benchmark](../Benchmarks/EventWriting/README.md) has
all of them.

```powershell
# One connection for all lines. Objects with Message, Id and EntryType also work.
Get-Content .\import.log |
    Write-EVXEvent -LogName Application -ProviderName Contoso-App -Id 1000
```

## Custom providers without the Windows SDK

Describe named, typed fields once in a PowerShell hashtable, JSON file, or C#
model. Build one signed `.evxprovider` on any Windows host that has the module
or library, then install and write by field name on ordinary Windows machines.
Neither builder nor target needs the Windows SDK, Visual Studio, a native
compiler, generated source, or a package repository.

```powershell
$provider = @{
    ProviderName = 'Contoso.Scanner'
    ProviderGuid = '7a87f315-4b5e-40a2-b748-b0cdd8adab41'
    Version      = '1.0.0'
    Events       = @{
        Name    = 'ScanCompleted'
        Id      = 1000
        Message = 'Scan of {ComputerName} found {FindingCount} issues.'
        Fields  = [ordered] @{
            ComputerName = 'String'
            FindingCount = 'UInt32'
        }
    }
}

New-EVXProviderPackage `
    -Definition $provider `
    -OutputPath .\Contoso.Scanner-1.0.0.evxprovider

# Elevated once per target; no build tools are invoked.
Install-EVXProviderPackage `
    .\Contoso.Scanner-1.0.0.evxprovider `
    -Confirm:$false

Write-EVXEvent `
    -ProviderName Contoso.Scanner `
    -EventName ScanCompleted `
    -Data @{
        ComputerName = $env:COMPUTERNAME
        FindingCount = 7
    } `
    -Confirm:$false
```

The [custom provider guide](Custom-Providers.md) covers PowerShell, JSON,
typed C#, advanced schemas, signing/trust, remote deployment, named writes,
version compatibility, transactional upgrades, repair, rollback, inventory,
uninstall, security boundaries, and CI/CD. Runnable starting points are
[`Build-CustomProvider.ps1`](../Module/Examples/Build-CustomProvider.ps1) and
[`CustomProvider.definition.json`](../Module/Examples/CustomProvider.definition.json).

## C# quick start

```csharp
using EventViewerX;
using System.Globalization;

var filter = new EventFilter {
    EventIds = new[] { 4624, 4625 },
    StartTime = DateTime.UtcNow.AddHours(-1),
    NamedData = new Dictionary<string, IReadOnlyList<string>> {
        ["TargetUserName"] = new[] { "alice" }
    }
};

EventLogBatchQuery query = EventQueryPlanner.CreateBatch(
    new EventQueryDefinition {
        LogNames = new[] { "Security" },
        Filter = filter,
        Options = new EventLogQueryOptions {
            ReadMode = EventReadMode.StructuredData,
            MaxEvents = 1_000
        }
    });

await foreach (EventObject item in EventLogEngine.ReadBatchAsync(query)) {
    Console.WriteLine($"{item.RecordId}: {item.Id} {item.ProviderName}");
}

var offline = new EventLogFileQuery(@"C:\Logs\Security.evtx") {
    Oldest = true,
    ReadMode = EventReadMode.Message,
    MessageCulture = CultureInfo.GetCultureInfo("en-US")
};

// EventViewerX.Evtx reads the file itself, so this also works outside Windows.
// The same query and EventObject contracts continue above this line.
offline.SavedEventReader = new EventViewerX.Evtx.EvtxSavedEventReader();
offline.SavedEventDiagnosticHandler = diagnostic =>
    Console.Error.WriteLine($"{diagnostic.Code}: {diagnostic.Message}");

// To use the alternate process adapter, point EVX at caller-managed evtx_dump.
// This is explicit process execution; EVX does not acquire or update the tool.
offline.SavedEventReader = new EventViewerX.Evtx.EvtxDumpSavedEventReader(
    @"C:\Tools\evtx_dump.exe");

EventExportResult exported = EventLogExporter.ExportFile(
    offline,
    @"C:\Exports\Security.jsonl",
    EventExportFormat.JsonLines,
    overwrite: true);
```

Multi-source code uses `EventLogBatchQuery` with
`EventLogEngine.ReadBatchAsync`. Scenario code uses `EventTypeQuery` with
`EventTypeEngine.ReadAsync`. Both reuse the same query, native reader,
projection, cancellation, culture, and failure contracts.

```csharp
var typedQuery = new EventTypeQuery(new[] {
    EventType.ADUserLogonFailed,
    EventType.ADUserLockouts
}) {
    MachineNames = new string?[] { "DC01", "DC02" },
    TimePeriod = TimePeriod.Last24Hours,
    MaxConcurrency = 4,
    MaxEvents = 500
};

await foreach (EventTypeRecord item in
               EventTypeEngine.ReadAsync(typedQuery)) {
    Console.WriteLine(
        $"{item.TimeCreated:u} {item.TypeName} {item.MachineName}");
}
```

## Detection, Sigma, and correlation

EventViewerX has two different kinds of rules:

- Event-type rules classify one Windows event and project its payload into a
  typed record such as `ADUserLogonFailed` or `GpoModified`.
- Detection rules evaluate canonical observations. They can match one event or
  correlate an ordered sequence within explicit limits. Sigma YAML is compiled
  into these same native detection rules; it does not use a second execution
  engine.

Native detection, correlation, tuning, packs, findings, and timelines live in
the dependency-light `EventViewerX` core package. `EventViewerX.Detection` adds
only the Sigma YAML adapter and its YAML dependency. `EventViewerX.Storage`
adds DbaClientX-backed SQLite history. Reporting and storage are optional
consumers: an event stream can go directly from `Get-EVXEvent` into detection.
Materialized C# and PowerShell evaluation normalizes input into deterministic
event-time order before correlation, so the normal newest-first event-log output
is safe. The lower-level streaming API evaluates immediately by default and
expects chronological input. C# callers can opt into bounded event-time ordering:

```csharp
var options = new EventDetectionEngineOptions(
    new EventTimeOrderingOptions(TimeSpan.FromSeconds(30),
        maximumBufferedObservations: 4096,
        maximumBufferedBytes: 16L * 1024 * 1024));
```

Pass these options to `EventDetectionEngine.Stream` or `StreamAsync`. The watermark
follows the largest observed timestamp minus the reorder window. Older observations
produce an incomplete-evaluation finding and are skipped; use
`EventLateArrivalPolicy.Throw` to stop instead. Count and estimated-byte limits also
produce incomplete-evaluation findings when observations cannot be retained.
Finite streams flush their remaining buffered observations when input completes.
Idle streams wait for event-time progress; this option adds no wall-clock timer.

```powershell
# Run the built-in native packs without storage.
Get-EVXEvent -Type ActiveDirectoryAuthentication -TimePeriod Last24Hours |
    Invoke-EVXDetection

# Validate first, then import and run supported Sigma rules.
Test-EVXSigmaRule -Path .\Rules\SuspiciousLogon.yml
$rules = Import-EVXSigmaRule -Path .\Rules\*.yml
Get-EVXEvent -LogName Security -TimePeriod Last24Hours -ReadMode StructuredDataAndMessage |
    Invoke-EVXDetection -Rule $rules

# Inspect the immutable plan and declared source requirements.
Invoke-EVXDetection -Rule $rules -Explain
Get-EVXDetectionPack | ForEach-Object { $_.GetCoverage() }

# Build a decision report from the same in-memory evaluation.
$authentication = Get-EVXEvent -Type AuthenticationHealth -TimePeriod Last24Hours |
    Invoke-EVXDetection -ReportKind AuthenticationPosture
$authentication.Analysis.PresentationReport
```

The CLI exposes the same path for scheduled work. `--write-findings-store` is
optional; omit it for one-shot or short-window analysis.

```powershell
evx detect --type ActiveDirectoryAuthentication --since 24h `
    --sigma .\Rules\SuspiciousLogon.yml --include-built-in `
    --jsonl .\Findings.jsonl --report-kind AuthenticationPosture `
    --report-html .\Authentication-Posture.html
```

`--sigma` also accepts a rule folder. Unsupported rules are skipped and listed;
`--sigma-require-all` fails instead. See
[Sigma compatibility](Sigma-Compatibility.md#rule-sets-with-unsupported-rules).

The built-in report catalog covers collection coverage, eventing integrity,
authentication posture, identity lifecycle, privileged access, Group Policy,
Certificate Services, execution and persistence, detection health, unknown
event/schema drift, and incident timelines. C# callers select the same profiles
with `EventDecisionReportEngine.Create`. Each profile filters an existing
`EventDetectionExecutionResult.Observations` and `Findings` snapshot; it does
not rerun the event source. Storage is only needed when the requested decision
requires history from an earlier process or a longer lookback window.

Every detection report identifies enabled pack versions and hashes, matched and
incomplete findings, missing required channels/providers/types, execution
limits, evidence identities, pivots, and an ordered timeline. An empty finding
set is not reported as complete when required telemetry is absent.

## Typed reports, Excel, HTML, and email

[Splunk, Microsoft Sentinel and syslog](Forwarding.md) describes how to send
events and findings to a SIEM, once or continuously.

[Privacy policies and evidence exports](Evidence-Exports.md) describe detached
payload omission and keyed pseudonymization, original-history preservation, and
portable bundles with normalized rows, schemas, completion evidence and checksums.
`Show-EVXEvent -Privacy` and `evx report --privacy` use the same core policy;
`evx bundle verify` checks the bundle inventory without extracting files.

`Show-EVXEvent` is the single report command. It can query a built-in `-Type`,
a custom `-Definition`, a generic `-LogName`, an offline `-Path`, or consume
existing pipeline objects. It performs the query once and creates every chosen
format from one immutable report snapshot.

```powershell
# A built-in type owns its Security channel and event IDs.
Show-EVXEvent -Type ADUserLogonFailed -TimePeriod Last24Hours

# Generic log browsing remains available when typed semantics are not needed.
Show-EVXEvent -LogName System -EventId 41, 6008 `
    -StartTime (Get-Date).AddDays(-7) -HtmlPath .\Startup.html

# Typed semantics can be applied to an offline file. -LogName is not required.
Show-EVXEvent -Type ActiveDirectoryAuthentication `
    -Path C:\Logs\ForwardedEvents.evtx `
    -HtmlPath .\Authentication.html -ExcelPath .\Authentication.xlsx `
    -CsvPath .\Authentication.zip

# Reuse an existing stream; Show-EVXEvent does not query again.
Get-EVXEvent -LogName Application -Level 1, 2 -MaxEvents 500 |
    Show-EVXEvent -HtmlPath .\Application.html -EmailPackage -PassThru
```

The HTML report is one file that explains the events instead of listing them:

- **Overview** says how many problems need attention, which to look at first,
  when they happened, and which computers and accounts they're on.
- **Problems** groups repeated events. 12 refused sign-ins of one account are
  one problem with its impact, evidence, likely cause and next steps.
- **Detections** appear in reports made with detection rules: what each rule's
  match means, when it matched, for which account and from which address.
- **Changes** show who changed which user, group, computer or policy, with the
  value before and after. Users, groups, computers, Group Policy, OUs and logs
  each get a page when something happened there.
- **Lockouts**, **Sign-ins**, **Service tickets**, **Membership lookups** and
  **Restarts** answer the usual questions, such as which computer locked an
  account, whether one address tried several accounts, or how long a server was
  down.
- **Events** keeps every event in a table with filters, search and export. Choose
  a row anywhere to open its details and the events behind it.

Pages without anything to show are left out. An error that EventViewerX doesn't
recognise still appears as a problem, marked as not recognised. The report adapts
to phones and dark mode, and prints without its controls. Excel uses
OfficeIMO with an overview, coverage, filters, frozen headers, formatting, and
useful column sizing. A typed leaf definition gets its own domain table and
worksheet. A composite such as `ActiveDirectoryAuthentication` gets one table
and worksheet for each populated leaf type, so logons, privilege use, and
Kerberos events never share an incompatible column set. Those tables contain
the definition fields—account, action, IP address, logon type, GPO name, and so
on—not generic provider or event-ID columns. Excel keeps that technical context
in a separate `Event Provenance` worksheet for audit and troubleshooting.

Typed CSV follows the same homogeneous schema. A single leaf produces one
domain-only `.csv`; a composite produces a `.zip` containing one CSV per
populated leaf plus provenance, coverage, and a manifest. Values that could be
interpreted as spreadsheet formulas are escaped. Generic event queries retain
their technical event columns.

`-LogName` and untyped pipeline input intentionally produce a generic event
view with time, event ID, level, provider, source, message, and provider data.
Only a very wide generic provider payload may be collapsed into `Details`;
typed and custom definitions always retain their declared columns.

`-EmailPackage` returns `Subject`, responsive `Html`, `PlainText`, inline
resources, attachments, and estimated size. The message explains the first three
problems, lists the others by title, and names changes worth reviewing. The rest
stays in the report. That transport-neutral object can
be handed to Mailozaurr or another delivery adapter without making a sender a
dependency of PSEventViewer. The portable `evx` host uses Mailozaurr profiles
and its provider handlers for Graph, SMTP, Gmail, SendGrid, Mailgun, and SES.
Profile settings and protected secrets remain in Mailozaurr's stores.

```powershell
# Mailozaurr stays optional for interactive PowerShell users.
$email = Show-EVXEvent -Type ADUserLogonFailed `
    -TimePeriod Last24Hours -EmailPackage

```

```powershell
evx report --type ActiveDirectoryAuthentication --collector WEC01 `
    --since 24h --html .\Authentication.html `
    --excel .\Authentication.xlsx --mail-profile evx-graph `
    --mail-to operations@contoso.com --mail-dry-run
```

Remove `--mail-dry-run` only after the profile and recipients have been
verified. `--mail-profile` selects a Mailozaurr profile ID created with
`New-MailProfile`. `--mail-profile-store` can select a Mailozaurr `profiles.json`
store instead of the default store. See the [Graph certificate and SMTP relay
recipes](First-Run.md#send-the-report-with-mailozaurr).

For C#, queries, occurrence analysis, aggregation, report rows, schemas, and
completeness metadata are part of the core `EventViewerX` package. They work
directly on live, WEC, or saved-event input and do not require a database.
Install `EventViewerX.Reporting` only when HTML, Excel, CSV, email, or durable
notification outbox artifacts are needed:

```csharp
using EventViewerX;
using EventViewerX.Reporting;

var request = EventReportRequest.ForTypes(
    EventType.ADUserLogonFailed,
    EventType.ADUserLockouts);
request.TimePeriod = TimePeriod.Last24Hours;
request.Collectors = new string?[] { "WEC01" };

EventReport report = await EventReportEngine.QueryAsync(request);
foreach (EventReportSection section in report.Sections) {
    Console.WriteLine($"{section.DisplayName}: {section.Rows.Count} rows");
}
EventReportHtmlRenderer.Save(report, "Authentication.html");
EventReportExcelRenderer.Save(report, "Authentication.xlsx");
EventEmailPackage email = await EventReportEmailRenderer.RenderAsync(report);
```

`EventReportAnalyzer.Analyze(report)` returns the same conclusions as objects:
problems, changes, lockouts, sign-ins, service tickets, restarts and periods of
administrative access. Use it to raise a ticket or build your own view.

## Optional local event history

`Show-EVXEvent` can persist its already-normalized snapshot into a local
SQLite store and later build typed reports or calendar summaries without
rereading a month of event logs. Storage is optional and is owned by the
`EventViewerX.Storage` package over DbaClientX. Reports remain snapshots;
`Get-EVXStoredEvent` streams individual history rows when a large result should
not be held in memory.

```powershell
$store = 'C:\ProgramData\EventViewerX\events.db'

# A scheduled collector run. Overlap is safe: event provenance is deduplicated.
Show-EVXEvent -Type ActiveDirectoryAuthentication `
    -Collector WEC01 -TimePeriod Last15Minutes `
    -StorePath $store

# Query exact typed fields from history and create every desired format once.
Show-EVXEvent -FromStore $store -Type ADUserLogonFailed `
    -Where { $_.ObjectAffected -like 'CONTOSO\*' } `
    -StartTime (Get-Date).AddDays(-7) `
    -HtmlPath .\FailedLogons.html -ExcelPath .\FailedLogons.xlsx `
    -CsvPath .\FailedLogons.csv

# Exhaustive UTC calendar aggregation uses SQL unless a domain predicate needs
# managed verification. MaxCandidates remains the explicit scan safety bound.
Show-EVXEvent -FromStore $store -Type ActiveDirectoryAuthentication `
    -StartTime (Get-Date).AddMonths(-1) -SummaryPeriod Day `
    -HtmlPath .\Authentication-Daily.html -ExcelPath .\Authentication-Daily.xlsx

# Stream rows to the PowerShell pipeline with explicit result and scan bounds.
Get-EVXStoredEvent -Path $store -Type ActiveDirectoryAuthentication `
    -StartTime (Get-Date).AddDays(-7) -MaxEvents 10000
```

The source-built CLI provides `evx query --store events.db --stream` for
JSON Lines output. A result or candidate limit emits an incomplete-read
diagnostic. `Get-EVXKerberosImpact -FromStore $store` and source-built
`evx kerberos-impact --store events.db` group KDCsvc 201-209 evidence by
controller, account, service, and enforcement effect. They report observed
requests; verify collection from every domain controller before changing policy.

Writes, schema registration, and an optional checkpoint commit are one
transaction. Repeated ingestion is idempotent. Typed/custom schema changes
fail closed while old rows exist; generic provider payloads remain dynamic.

C# collectors can persist an `IAsyncEnumerable<EventReportRow>` without materializing
the entire report. Supply its section schemas and a bounded transaction size:

```csharp
EventStoreIngestionResult result = await store.WriteStreamAsync(
    rows, schemas, batchSize: 256, cancellationToken: cancellationToken);
```

`WriteStreamAsync` snapshots schemas before enumeration and revalidates them in
each transaction. It awaits each commit before reading another batch. An optional
`checkpointFactory` derives a checkpoint from the current batch; supply the
previously observed `expectedCheckpoint` to protect against competing collectors.
Each following batch compares against the exact checkpoint committed by its
predecessor. `EventStoreWriteResult.Checkpoint` and the ingestion result expose that
durable value. Committed batches survive a later source failure or cancellation;
the active batch rolls back, and overlapping replay remains idempotent.
Stored composite selectors expand to their leaf definitions, so the same
`-Type ActiveDirectoryAuthentication` selector works against live channels,
ForwardedEvents, and retained history. History preserves direct and WEC transport
observations separately, including distinct records with identical timestamps and
payloads. Re-importing an exact observation remains idempotent. Use explicit
occurrence grouping when combining transport copies for an analysis.
Re-import retained source data to recover observations omitted by earlier
cross-transport ingestion; a store cannot reconstruct rows it never retained.
Stateful historical detection replays selected retained history from its beginning
to preserve evidence consumed by earlier findings. Candidate and observation bounds
apply to that replay; an exhausted bound produces an incomplete result.
Use `evx store prune --path events.db --before 2026-01-01T00:00:00Z` for an
explicit retention boundary. EventViewerX intentionally does not own alert
escalation, incident assignment, fleet policy, or delivery credentials.

## Portable host and event-triggered automation

The optional `evx` command is the low-startup, no-module host for Task Scheduler,
event-triggered tasks, services, containers, and portable automation. It is
available as the .NET tool `EventViewerX.Cli` and as archives for each platform.
The release configuration defines a smaller framework-dependent build and a
runtime-bundled `PortableCompat` build. The CLI provides `types`, `query`, `report`, `watch`,
`store`, `collector`, and `provider` workflows over the same EventViewerX engines; they
do not introduce a second query or reporting implementation.

```powershell
# Process the exact record that started a scheduled task.
evx report --type ADUserLogonFailed --record-id 123456 `
    --html C:\Reports\FailedLogon.html --mail-profile evx-graph `
    --mail-to operations@contoso.com

# Continuously batch matching events and create an outbox or send mail.
evx watch --type ActiveDirectoryAuthentication --collector WEC01 `
    --interval 5m --mail-profile evx-graph `
    --mail-to operations@contoso.com `
    --outbox C:\EVX\outbox --notification-buffer-capacity 8192 `
    --ready-file C:\EVX\ready --summary-file C:\EVX\last-run.json

# Inspect or manage collector definitions without adding more PowerShell cmdlets.
evx collector install --name Logons --type ADUserLogonFailed --source DC01,DC02
evx collector check --name Logons
evx collector forwarding --source DC01,DC02
evx collector uninstall --name Logons
evx collector create --name FailedLogons --source DC01,DC02 `
    --type ADUserLogonFailed --output .\FailedLogons.xml --apply
evx collector remove --name FailedLogons

# Ingest once, summarize later, and prune explicitly.
evx query --type ActiveDirectoryAuthentication --collector WEC01 `
    --since 15m --write-store C:\EVX\events.db
evx report --store C:\EVX\events.db --type ADUserLogonFailed `
    --summary Day --html C:\Reports\FailedLogons-Daily.html
evx store prune --path C:\EVX\events.db --before 2026-01-01T00:00:00Z
```

`evx --help` lists the commands, and `evx COMMAND --help` explains every option of
one. Options have the names of the PowerShell parameters, in a short form such as
`--max` or in full, such as `--max-events`:

- Several values are separated by commas: `--log System,Application`.
- `*` and `?` work in `--log`, in `--provider` for live logs, and in `--path`. A
  folder in `--path` means its `.evtx` files.
- Times are written as `30m`, `24h` or `7d`, or as `hh:mm:ss` and `d.hh:mm:ss`.
- `--provider`, `--level` and `--event-id` select events of `--log` and of `--path`
  without an event type. Event types choose their own events, and `--where` filters
  their fields.
- `evx watch` takes `--log`, `--type`, `--preset` or `--definition`. Its JSON lines
  have the same fields as those of `evx query`.

When one of several logs cannot be read, the others still are. Standard error names
the missing one.

Query output is JSONL event rows. Queries write bounds and source failures to
standard error. Use `--summary-file query.json` to retain a versioned summary with
row and candidate counts, coverage, and `IsComplete`; use `--require-complete` to
return exit code 2 when the selected input is incomplete. This also works with
`--stream` queries over channels, files, and stored history. `evx report` and
`evx measure` accept `--require-complete` too. Without it these three commands return 0
although something is missing. `evx detect` always returns 2 then, and continues with the
other files when one is damaged. Exit code 1 indicates a command failure and 130 indicates
cancellation with Ctrl+C. `evx watch` and `evx forward --follow` run until they are stopped, so
Ctrl+C is their normal end and returns 0. `evx forward` returns 2 when events were missing or
rejected.

No `evx` option writes over a file that the same command reads, and two outputs
cannot share a file. The command stops before it reads or writes anything and names
both options, also when the paths differ only in spelling or lead to the same file
through a link. `--force` does not change this. Files that are updated in place,
such as `--write-store`, keep working.

`evx query` writes each event as it arrives when its output goes to a file or to
another program. Use `--stream` for the same in a terminal, and to be told when an
option needs all events first:

```powershell
evx query --path .\Security.evtx --stream --read-mode StructuredData `
    --max 100000 --summary-file .\query-summary.json --require-complete
evx query --type ADUserLogonFailed --collector WEC01 --since 1h `
    --stream --read-mode StructuredData --max-candidates 250000 `
    --summary-file .\failed-logons-summary.json --require-complete
evx query --path .\Security.evtx --portable-evtx --stream `
    --read-mode StructuredData --summary-file .\portable-query-summary.json
```

Rows use the same field contract and query order as snapshot output. The report
layer retains section schemas and completion evidence. Native readers retain
bounded buffers and a cursor for each source. `--portable-evtx` reads a few 64 KB
chunks at a time in either order. `--portable-evtx-executable` requires `--oldest`,
because that reader buffers matching input before delivering newest-first rows, and
result/candidate limits do not remove that retention for typed or custom queries.
Custom reader implementations can also buffer their input.
A multi-source query primes its
sources before it can establish merge order. The CLI awaits row output and
observes Ctrl+C during reading. A failed or canceled stream can have partial rows
on standard output; it does not write a fresh completion summary.

Without `--stream`, `--duplicates`, `--write-store` and `--checkpoint` still collect
all events before writing them.

`--stream` requires `--duplicates None` and cannot accompany `--explain`,
`--write-store`, `--checkpoint`, or `--context-store`. Those operations require
their snapshot or transactional contract. Streaming history uses the payload
already retained in the store; `--read-mode` applies to channel and file sources.

The default read mode is `StructuredDataAndMessage`. Select `StructuredData` to
skip provider-message formatting; `Message` and fields derived from the message
are then unavailable, and a filter or count on the message is refused. `evx measure`
without `--read-mode` reads only what it counts. Generic queries also accept `Metadata` and `Message`.
Messages of remote computers are written on this computer when both write the
same text, which is much faster. `--remote-message-text` turns this off.
Typed and custom projections require `StructuredData`,
`StructuredDataAndMessage`, or `Full`. Raw XML uses the raw event reader because
normalized rows do not retain XML. `Full` materializes additional provider data
and attachments before projecting report rows. `--max 0` remains unlimited;
`--max-candidates` bounds typed/custom candidates and stored scans, while generic
channel/file queries use `--max` to bound their results.

The core API exposes the same streaming contract for .NET consumers:

```csharp
var request = EventReportRequest.ForFiles("Security.evtx");
request.ReadMode = EventReadMode.StructuredData;
EventReportSummary summary = await EventReportEngine.StreamRowsAsync(
    request,
    async (row, section, token) => {
        string json = JsonSerializer.Serialize(EventReportJsonProjection.Project(row, section));
        await writer.WriteLineAsync(json.AsMemory(), token);
    },
    cancellationToken);
```

The callback's section supplies its field contract and has an empty `Rows`
collection. Generic section columns describe common metadata; dynamic provider
fields are available in `row.Values`. Snapshot sections can expand their table
columns from retained rows. Each callback is awaited before delivering another row. Cancellation
and consumer failures propagate; completion evidence is returned only after the
query has finished or declared a limit. See the
[streaming benchmark](../Benchmarks/EventReportStreaming/README.md) for a reproducible
snapshot/stream retention comparison.

Single CSV exports write a companion `file.csv.metadata.json` containing the same
completion summary and the CSV SHA-256. Keep both files when sharing an export and
verify the checksum before trusting the metadata. A CSV and its companion are
separate files; use the ZIP export when one atomic artifact is required. ZIP
manifests also include the completion summary, even when a coverage table is omitted.

With `--mail-dry-run`, `evx watch` builds each mail and says on standard error what it
would send and to whom. Nothing is written to the outbox and the saved position does not move,
so once `--checkpoint-store` holds a position, a later run without the option still sends these
events. A first run without a saved position starts with new events each time.

A watch that continues from a position in `--checkpoint-store` adds to the file of `--jsonl`. If the earlier run stopped
in the middle of a line, that line is removed and its event is written again. Without a saved position, the file starts
empty. The position moves only after the lines are in the file, so after a crash an event can be there twice but is
not missing. This needs a saved position for the log: one that has none yet starts with new events.

Each watcher outbox delivery is published as one completed batch directory
containing `report.html`, `email.html`, `email.txt`, and `batch.json`. A stable
batch identifier makes a local retry idempotent, and a failed write is never
published as a completed directory. The notification buffer is bounded (4,096
events by default) and fails explicitly when delivery cannot keep up. Mail
delivery is at-least-once: an uncertain provider result after acceptance can
cause a retry, so recipients should tolerate duplicate batch subjects.
On graceful shutdown the CLI stops subscriptions, drains the bounded delivery
queue, persists the active batch, and only then advances its owned checkpoint.
Incomplete `.pending-*` directories from a process or machine crash are never
treated as deliverable. Completed manifests carry a schema version: older
compatible manifests remain readable, while a newer or damaged manifest fails
closed in place so rollback cannot send or acknowledge data using semantics it
does not understand. Operators should preserve the outbox with the checkpoint
store during upgrades and restore both together during rollback.
Failed outbox deliveries use persisted bounded exponential backoff (one minute
to one hour by default) across restarts. `--retry-delay` and
`--maximum-retry-delay` change those bounds; `--dead-letter-after` controls when
a repeatedly failing batch is moved aside. The summary file includes queue and
outbox depth, oldest-pending age, retry count, and dead-letter count.
The outbox also fails closed before publishing a batch that would exceed its
hard capacity. Defaults are 64 MiB per batch, 1 GiB across pending, delivered,
dead-letter, and staging files, and 10,000 pending batches. Use
`--outbox-maximum-batch-bytes`, `--outbox-maximum-bytes`, and
`--outbox-maximum-pending-batches` to set operator-owned limits. When a new batch
would exceed the total size, the oldest delivered batches are removed to make room,
but only when that frees enough space. `.eventviewerx-outbox.delivered.json` keeps the
identifiers of the last 10,000 removed batches, so repeating one of them does not send
it again. Keep that file with the outbox.
Pending and dead-letter batches are never removed, and when they alone reach the
byte limit, checkpoint progress stops. Copy delivered batches elsewhere if you have
to keep them.
The immutable batch manifest also records whether external mail is required and the exact
compare-and-swap checkpoint boundary. A restart therefore cannot silently skip
mail because `--mail-profile` was omitted, or acknowledge source progress because
`--checkpoint-store` was omitted. Transport acknowledgement is persisted before
checkpoint advancement, so a crash after an accepted delivery resumes the
checkpoint without sending the acknowledged batch again. Mail remains
at-least-once because a crash can still occur after a provider accepts a message
but before local acknowledgement is durable.

In the exact-artifact, five-launch cold-start matrix, the framework-dependent
and portable hosts reached their command in 115 ms and 116 ms median. Importing
the unpacked PSEventViewer module and a fresh `Get-WinEvent` process both took
590 ms median. That was version 5.0. Since 5.1 the module also loads its views, so
`Get-WinEvent` starts faster when a new process reads only a few events. Use the module for interactive composition and the CLI—about
5.1 times faster in this startup workload—where task-trigger latency matters.

## Native PowerShell parity

The goal is parity with the event-log automation contracts that belong in a
library and module, then a stronger reusable surface. A GUI clone of
`Show-EventLog` is intentionally outside that scope.

| Native surface | PSEventViewer/EventViewerX status | Added capability |
| --- | --- | --- |
| `Get-WinEvent` live, remote, path, XPath, hashtable, XML, list log/provider | Covered | Bounded multi-source engine, named data filters, deterministic culture, typed filters, explicit diagnostics, direct exports. |
| `Get-WinEvent` provider messages and raw event data | Covered | Six explicit read modes, render status, event-specific fallback culture, lazy expensive projections. |
| `New-WinEvent` manifest provider writes | Exceeded by `Write-EVXEvent` | Positional compatibility plus named dictionaries, typed payloads, cached registration, package event names, strict schema conversion, structured result. |
| Custom manifest provider authoring and deployment | Additional capability | Typed/hashtable definitions, localization/maps, deterministic builds, signed portable package, SDK-free transactional install/upgrade/rollback/uninstall, immutable schema checks. |
| `Get/New/Remove/Clear/Limit/Write-EventLog` classic APIs | Covered by canonical EVX administration cmdlets | Explicit source ownership, verification results, backup-before-clear, consistent local/remote boundaries. |
| `EventLogWatcher` / native subscription | Covered | Bounded backpressure, cancellation, bookmarks, watcher lifecycle and PowerShell actions. |
| `wevtutil` channel/export work | Covered for query, policy, archive, and export | Atomic output, hashes, culture/projection choices, compiled streaming. |
| Windows Event Collector subscriptions | Additional capability | Typed inventory and local mutation with truthful remote limits. |
| Scenario interpretation | Additional capability | Reusable event-type rules and optional bounded DnsClientX enrichment. |

## PowerShell command surface

There is one command for each task:

| Area | Commands |
| --- | --- |
| Query, report, and export | `Get-EVXEvent`, `Show-EVXEvent`, `New-EVXFilter`, `Export-EVXEvent` |
| Detection and Sigma | `Get-EVXDetectionPack`, `Test-EVXDetectionPack`, `Compare-EVXDetectionPack`, `Get-EVXDetectionCoverage`, `Invoke-EVXDetection`, `Test-EVXSigmaRule`, `Import-EVXSigmaRule` |
| Analysis | `Measure-EVXEvent`, `Get-EVXKerberosImpact`, `Get-EVXAnalysisContract` |
| Investigations | `Invoke-EVXInvestigation`, `Open-EVXInvestigation`, `Export-EVXInvestigation`, `Get-EVXDiagnostic` |
| Local history | `Get-EVXStoredEvent`, `Invoke-EVXStoreRetention`, `Test-EVXStore`, `Backup-EVXStore`, `Restore-EVXStore` |
| Catalog and diagnostics | `Get-EVXLog`, `Get-EVXProvider`, `Test-EVXLog` |
| Readiness and target discovery | `Test-EVXReadiness`, `Get-EVXRequirement`, `Get-EVXTarget` |
| Watchers and checkpoints | `Watch-EVXEvent`, `Start-EVXWatcher`, `Get-EVXWatcher`, `Stop-EVXWatcher`, `Reset-EVXEventCheckpoint` |
| Forensic script recovery | `Get-EVXPowerShellScript` |
| Log and source administration | `New-EVXLog`, `Set-EVXLog`, `Clear-EVXLog`, `Remove-EVXLog`, `New-EVXSource`, `Remove-EVXSource`, `Update-EVXLogArchive` |
| Event writing and forwarding | `Write-EVXEvent`, `Send-EVXEvent` |
| Custom providers | `Test-EVXProviderDefinition`, `New-EVXProviderPackage`, `Get-EVXProvider`, `Install-EVXProviderPackage`, `Uninstall-EVXProviderPackage` |
| Collector subscriptions | `Install-EVXCollector`, `Test-EVXCollector`, `Uninstall-EVXCollector`, `Add-EVXCollectorSource`, `Remove-EVXCollectorSource`, `Get-EVXForwarding`, `Enable-EVXForwarding`, `Disable-EVXForwarding`, `New-`, `Get-`, `Set-`, `Enable-`, `Disable-` and `Remove-EVXCollectorSubscription` |
| PowerShell recovery | `Get-EVXPowerShellScript` (`-Execution` selects execution records) |

Commands are workflows, and event types are values that you use in them. A new event type therefore needs no new command
for queries, reports, watchers or collectors. Composite types select a group of related types for common reports.

Three migration aliases remain: `Find-WinEvent` maps to `Get-EVXEvent`,
`Get-EVXFilter` maps to `New-EVXFilter`, and `Write-EVXEntry` maps to the
classic parameter set of `Write-EVXEvent`. Existing classic calls such as
`Write-EVXEntry -LogName Application -Source LegacyApp -EventId 1000 -Message 'Started'`
continue to bind; `-Source` is an alias of `-ProviderName`.

## Native AOT

The .NET 10 targets of EventViewerX, Detection, Evtx, Reporting and Storage are trim and Native AOT compatible. Library builds enable the trim, single-file and AOT analyzers and treat warnings as errors. Built-in rules use static factories in every discovery mode. Typed member access preserves the required properties and fields.

The Windows native smoke publishes for .NET 10 and exercises the default catalog, fixture-backed crash queries, managed predicates, crash timestamps and packed WER fields, observations, generated JSON, storage, evidence bundles, CSV/HTML/email reports, Sigma rules and saved EVTX templates. It also runs a bounded read-only System-log query. Fixture assertions run even when the machine has no crash events.

Library-owned JSON uses generated contracts. Native applications supply generated value contracts when calling the observation `EventAnalysisJson.Serialize` overload, `EventEvidenceBundle.Write`, or `new EventStore(path, valueTypes)`. An empty collection selects the built-in value contracts. Caller-owned field types require their own generated `JsonTypeInfo` entries.

The existing general-purpose APIs remain available with trim/AOT annotations where they inspect arbitrary runtime models or instantiate runtime types. These include expression translation, arbitrary-object predicate matching, DataTable conversion, generic provider-payload writing, general CLR schema rehydration, and overloads that serialize arbitrary values without supplied contracts. Native reading paths use declarative predicates, typed records, field dictionaries and generated contracts. See the method annotations for the supported alternative at each boundary. Automatic typed-provider schema inference preserves managed metadata-token field order and is annotated for dynamic code. Native consumers define manifest fields explicitly and write named dictionaries.

## Runtime dependencies

On .NET 10, EventViewerX needs only DnsClientX, from the same team, for optional
DNS names. It reads logs and finds domain controllers with the functions of
Windows itself. .NET Framework also needs a few packages of .NET, such as
`System.Text.Json`. `EventViewerX.Detection` adds OfficeIMO.Yaml for Sigma import, while
`EventViewerX.Storage` adds the DbaClientX SQLite provider. `EventViewerX.Evtx`
adds the cross-platform EVTX reader, without further packages, and the optional
caller-owned `evtx_dump` process adapter. PSEventViewer composes those
assemblies into one user-facing module and exposes them through
`-PortableEvtx` and `-PortableEvtxExecutable`; it has no PowerShell helper-module
dependency. The PowerShell 7 managed payload is architecture-neutral for
query, detection, reporting, portable EVTX analysis, and storage; SQLite is
selected from bundled win-x64, win-x86, or win-arm64 native assets at runtime.
The Windows PowerShell 5.1 payload remains x64 and the module entry script
rejects a 32-bit Desktop host before loading it.

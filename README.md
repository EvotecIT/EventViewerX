# EventViewerX

High-performance Windows Event Log tooling for .NET and PowerShell.

PSEventViewer is the thin PowerShell surface. EventViewerX is the reusable C#
engine underneath it. Live channels, remote sessions, WEC, provider messages,
and Windows configuration use the Windows Event Log APIs. Saved EVTX files can
also use an explicitly selected portable adapter.

In this project, **offline** means reading a saved `.evtx` file instead of an
active channel. The default saved-file path still uses Windows Eventing APIs.
`EventViewerX.Evtx` is an optional reader for Linux, macOS,
and Windows; it plugs into the core `ISavedEventReader` contract and therefore
feeds the same typed projection, detection, reporting, and storage pipeline.
It parses the file itself and adds no third-party packages. There is no
`EventViewerX.Offline` package.

Both portable adapters omit provider-formatted messages and support standard
XPath 1.0 rather than every Windows Event Log XPath extension. The managed
`EvtxSavedEventReader` requires no external executable. It is opt-in on Windows
because it can't add the provider's formatted messages. It keeps reading files that Windows rejects as
damaged and reports each damaged header, chunk, or record as a diagnostic.
Pass a diagnostic handler, because skipped data is not visible without one.
Files recognized as rendered forwarded events (`EVXEVTX005`) are stricter: a
damaged record or damaged chunk offsets stop the read with an
`InvalidDataException`. Chunks with an invalid signature are still skipped.
The [fidelity gate](Benchmarks/EvtxFidelity/README.md) compares both paths.

Values use the same text as Windows: timestamps such as
`2026-01-02T03:04:05.1234567Z`, GUIDs in braces, binary data as plain
hexadecimal digits, and one `Data` element per item of a string array.

Managed template records use compact XML with the original event namespace.
Use namespace-aware XML queries or the normalized `Data` and metadata fields;
raw XML whitespace and namespace declarations are not a stable serialization
contract. Avoiding an additional XML formatting pass reduced allocation by
about 40% on the retained 184-record fixture. The adapter preserves special
characters and XML-valid whitespace instead of applying the dependency's
display-oriented string cleanup. The larger fixture measurements
above still describe the earlier baseline; the managed adapter remains opt-in.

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

[![PowerShell Gallery](https://img.shields.io/powershellgallery/v/PSEventViewer.svg)](https://www.powershellgallery.com/packages/PSEventViewer)
[![PowerShell Gallery downloads](https://img.shields.io/powershellgallery/dt/PSEventViewer.svg)](https://www.powershellgallery.com/packages/PSEventViewer)
[![Test .NET](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-dotnet.yml/badge.svg)](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-dotnet.yml)
[![Test PowerShell](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-powershell.yml/badge.svg)](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-powershell.yml)
[![License](https://img.shields.io/github/license/EvotecIT/EventViewerX.svg)](https://github.com/EvotecIT/EventViewerX)

## One project, one home

PSWinReporting began as an Active Directory event-reporting module. Its second
generation, PSWinReportingV2, broadened that work, while PSEventViewer grew
into the focused PowerShell module and reusable EventViewerX .NET engine used
for modern Windows Event Log automation.

Those projects increasingly solved the same problems from different starting
points. In August 2026, the PSWinReporting and PSWinReportingV2 lines were
frozen and folded into the PSEventViewer/EventViewerX home. Their Git histories
were preserved rather than copied as a source-only snapshot, and the former
`EvotecIT/PSWinReporting` repository was renamed to
[`EvotecIT/EventViewerX`](https://github.com/EvotecIT/EventViewerX). The old
PSWinReporting URL redirects here; the former PSEventViewer repository is now
an archive that points here.

The names users install have not changed:

- PowerShell users continue to install `PSEventViewer`.
- .NET users continue to reference the `EventViewerX` packages.
- `PSWinReporting` and `PSWinReportingV2` remain available as frozen packages
  for existing deployments, but new development belongs here.

The final frozen sources remain available on dedicated branches:

- [`PSWinReporting`](https://github.com/EvotecIT/EventViewerX/tree/PSWinReporting)
  contains the final 1.x release, version 1.8.1.7.
- [`PSWinReportingV2`](https://github.com/EvotecIT/EventViewerX/tree/PSWinReportingV2)
  contains the final 2.x release, version 2.0.24.

The `master` branch is the active home of PSEventViewer and EventViewerX.

## Why use it

For portable evidence sessions, bounded detection checkpoints, coverage-aware absence,
watcher draining, rule-change previews, and clock uncertainty, see
[Reproducible investigations and bounded replay](Docs/Investigations.md).

[Captured endpoint investigations](Docs/Endpoint-Investigations.md) combine bounded
CMTrace/IME log reading, contextual error-code interpretation, application-attempt
analysis, captured DSRegCmd triage, and evidence-backed next checks in the same
verified session format.

- Stream local channels, remote channels, offline EVTX files, or structured
  QueryList XML without accumulating the complete result.
- Push event ID, provider, time, record ID, level, keyword, user, and event-data
  filtering into the Windows query engine.
- Choose exactly how much work each record needs: metadata, formatted message,
  structured payload, or the complete projection.
- Request deterministic provider messages such as `en-US`, with explicit
  fallback and render status.
- Query several hosts, channels, or files concurrently and merge results in a
  deterministic order with bounded memory.
- Export directly to CSV, JSON Lines, XML, or native EVTX without passing one
  PowerShell object per event through a file pipeline.
- Use native bookmarks, durable record checkpoints, subscriptions, watchers,
  provider and channel catalogs, classic log management, WEC subscription
  management, and both classic and manifest event writing.
- Query built-in typed event definitions and composite workflows such as
  failed logons, lockouts, group changes, Kerberos failures, AAD Connect
  health, IIS failures, and OS crashes.
- Evaluate versioned native detections and supported Sigma rules with bounded
  threshold, distinct-value, temporal, and ordered correlation state.
- Preserve finding evidence, rule provenance, source coverage, and three event
  clocks in reusable incident timelines. Short-window analysis needs no
  database; SQLite history is optional for restart-safe and long-lookback work.
- Turn the same normalized result into responsive HTML, an Excel workbook, or
  an email package without querying the event log again.

## Install

```powershell
Install-Module -Name PSEventViewer -Scope CurrentUser
Import-Module PSEventViewer
```

Update an older installed copy before using 4.0 features:

```powershell
Update-Module -Name PSEventViewer
```

The module supports 64-bit Windows PowerShell 5.1 and PowerShell 7.6+ on
Windows. Its payloads target net472 and net10.0. The five EventViewerX NuGet
libraries target net472 and net10.0.
The CLI project targets .NET 10. Its release configuration defines
framework-dependent and runtime-bundled `PortableCompat` ZIPs. Use the
[CLI commands](#portable-host-and-event-triggered-automation) for source builds and qualified artifact installation.

## Native AOT

The .NET 10 targets of EventViewerX, Detection, Evtx, Reporting and Storage are trim and Native AOT compatible. Library builds enable the trim, single-file and AOT analyzers and treat warnings as errors. Built-in rules use static factories in every discovery mode. Typed member access preserves the required properties and fields.

The Windows native smoke publishes for .NET 10 and exercises the default catalog, fixture-backed crash queries, managed predicates, crash timestamps and packed WER fields, observations, generated JSON, storage, evidence bundles, CSV/HTML/email reports, Sigma rules and saved EVTX templates. It also runs a bounded read-only System-log query. Fixture assertions run even when the machine has no crash events.

Library-owned JSON uses generated contracts. Native applications supply generated value contracts when calling the observation `EventAnalysisJson.Serialize` overload, `EventEvidenceBundle.Write`, or `new EventStore(path, valueTypes)`. An empty collection selects the built-in value contracts. Caller-owned field types require their own generated `JsonTypeInfo` entries.

The existing general-purpose APIs remain available with trim/AOT annotations where they inspect arbitrary runtime models or instantiate runtime types. These include expression translation, arbitrary-object predicate matching, DataTable conversion, generic provider-payload writing, general CLR schema rehydration, and overloads that serialize arbitrary values without supplied contracts. Native reading paths use declarative predicates, typed records, field dictionaries and generated contracts. See the method annotations for the supported alternative at each boundary. Automatic typed-provider schema inference preserves managed metadata-token field order and is annotated for dynamic code. Native consumers define manifest fields explicitly and write named dictionaries.

## Documentation

- [First run and scheduled report](Docs/First-Run.md): one bounded report from
  local, remote, collector, or offline evidence, followed by a PowerShell task
  recipe.
- [Onboarding and prerequisites](Docs/Onboarding.md): local-first readiness,
  explicit Active Directory discovery, direct versus WEC collection, audit
  policy, permissions, firewall, and a complete scheduled daily AD-change
  report.
- [Five investigation workflows](Docs/Investigation-Workflows.md): lockouts,
  authentication modernization, Group Policy, collector health, saved EVTX, and
  automation that preserves incomplete-input evidence.
- [PowerShell guide](Docs/PowerShell-Guide.md): local, remote, offline, large
  logs, export, checkpoints, watchers, administration, WEC, script recovery,
  and writes.
- [EventViewerX .NET guide](Docs/EventViewerX-Guide.md): typed synchronous and
  asynchronous reads, batching, subscriptions, exports, administration, and
  writes.
- [Legacy report API inventory](Docs/Legacy-Reports-Inventory.md): published
  `EventViewerX.Reports.*` facades and migration work for the reporting redesign.
- [Custom provider guide](Docs/Custom-Providers.md): PowerShell hashtables,
  JSON, typed C#, build/install, signing/trust, named writes, upgrades, repair,
  rollback, and removal.
- [Custom event definitions](Docs/Event-Definitions.md): one portable typed
  schema shared by query, reports, watchers, WEC, C#, and `evx.exe`.
- [Operational detection packs](Docs/Operational-Packs.md): the five built-in,
  versioned admin workflows, their coverage contracts, fixture gates, and
  tuning path without adding cmdlets per scenario.
- [Sigma compatibility](Docs/Sigma-Compatibility.md): strict compilation,
  the opt-in Sysmon/PowerShell telemetry profile, pinned SigmaHQ audit results,
  and the remaining unsupported semantics.
- [WEC fleet operations](Docs/WEC-Fleet-Operations.md): planning, readiness,
  drift, heartbeat lag, end-to-end completeness proof, rollback, and truthful
  local/remote boundaries.
- [Performance regression gates](Docs/Performance-Gates.md): reproducible
  watcher, storage, reporting, and detection budgets and their update policy.
- [Troubleshooting](Docs/Troubleshooting.md): performance, permissions,
  remoting, message resources, EVTX, checkpoints, and provider deployment.
- [Security and ownership boundaries](Docs/Security.md): remote credentials,
  pack trust, regex policy, sensitive reports, database encryption and backup,
  durable outbox state, portable parsers, and provider installation.
- [Migrating to 4.0](Docs/Migration-4.0.md): replace legacy schedules safely,
  use presets, aggregation, persistent Group Policy context, and interpret
  completeness evidence.
- [Roadmap](Docs/Roadmap.md): current capability ownership, the active backlog, and
  product decisions that need a separate operating model.
- [Documentation index](Module/Docs/README.md),
  [event query benchmark contract](Benchmarks/EventLogParsing/README.md), and
  [local history benchmark contract](Benchmarks/EventStore/README.md).

For typed application, service, storage, hardware and startup/shutdown events, see
[Workstation health events](Docs/WorkstationHealth.md).

## PowerShell quick start

```powershell
# Fast system-field scan. No provider message or XML is materialized.
Get-EVXEvent -LogName Security -EventId 4624, 4625 `
    -TimePeriod Last24Hours -ReadMode Metadata -MaxEvents 1000

# Deterministic English messages.
Get-EVXEvent -LogName System -Level 1, 2 `
    -ReadMode Message -MessageCulture en-US -MaxEvents 100

# Provider-only discovery searches all channels linked to the provider.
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
# Provider-formatted Message is unavailable. Events come from the end of the file
# backwards, and -MaxEvents stops there. Only the header of the earlier 64 KB chunks
# is checked. In a log that has wrapped, the end of the file does not hold the newest
# events.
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
$typed.Fields.Who |
    Select-Object Name, Description, ValueType, FilterStage, SupportedOperators
Get-EVXEvent -Type ADUserLogonFailed `
    -Where { $_.Who -like 'CONTOSO\*' -and $_.IpAddress -notin @('-', '::1') } `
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

See the focused scripts in [Examples](Module/Examples/) for live, remote, offline,
export, watcher, catalog, administration, collector, event-writing, and
PowerShell-script-recovery workflows.

### Source availability

The catalogue retains all published event type identifiers. `evx types` includes
provider names and `UnavailableReason`; the same reason is available through
`EventTypeCatalog.GetDefinition(type)` and `Get-EVXRequirement` prerequisites.

Five historical definitions are unavailable because their registered telemetry
does not establish the advertised event: `DhcpLeaseCreated`,
`SqlDatabaseCreated`, `NetworkPromiscuousMode`, `HyperVCheckpointCreated` and
`AADConnectRunProfile`. DHCP code 10 belongs to a text audit log. SQL 17137 is
startup and 1802 is a failed CREATE DATABASE. NDIS 10400/10401 describe reset or
timestamping activity. Neither the old checkpoint selector nor Directory
Synchronization error 906 proves the claimed successful operation.

Typed queries reject these definitions with an explanation. Composites containing
one of them (`NetworkSecurity`, `InfrastructureHealth` and `EntraConnectHealth`)
also fail explicitly, rather than silently reporting partial coverage. Select
verified leaf definitions for the required workflow. For example:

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

Bookmarks are opt-in with `-IncludeBookmark`. The returned event's
`BookmarkXml` property is portable across Windows PowerShell 5.1 and
PowerShell 7 and can be passed directly to a later `-BookmarkXml` query.
Provider formatting is often the largest per-record cost; use `Metadata`,
`RawXml`, or `StructuredData` when a formatted message is not needed.

```powershell
# English first, then another installed resource culture if English is absent.
Get-EVXEvent -LogName Application -ReadMode Message `
    -MessageCulture en-US -FallbackMessageCulture de-DE
```

An event exposes message-render status, so a missing provider resource is not
silently treated as a valid empty message.

## Filtering parity

`Get-EVXEvent` supports the natural `Get-WinEvent` query forms:

- `-LogName`, `-ProviderName`, `-Path`, `-FilterXPath`,
  `-FilterHashtable`, and `-FilterXml`;
- arrays and wildcards for channels, providers, and files;
- ID, record ID, time, level, keyword, user, unnamed `Data`, and named
  EventData keys;
- QueryList `Select` and `Suppress` clauses, with truthful per-query
  diagnostics through `-TolerateQueryErrors`;
- credentials and authentication for remote Windows Event Log sessions;
- newest-first or `-Oldest`, `-MaxEvents` as a 64-bit count, and cancellation.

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
    -Where { $_.Who -like 'CONTOSO\*' } -Explain
```

`-Explain` returns the planned native/managed stages without reading events.
Common metadata is pushed into Windows Event Log or indexed SQLite columns;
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
$auth.Fields.Who.MatchesWildcard('CONTOSO\*').ToJson() |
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
Clear-EVXLog -LogName Contoso-App -BackupPath C:\EventBackups
Remove-EVXSource -LogName Application -SourceName Contoso-App
Remove-EVXLog -LogName Contoso-App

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
| Named, typed fields that people can filter on | [Your own provider](#custom-providers-without-sdk-work-on-target-machines) and `Write-EVXEvent -Data` | 491 µs |
| Many of those events | Pipe the hashtables to one `Write-EVXEvent`, or keep a `ResolvedManifestEventWriter` open in C# | 4.7 µs, C# 2 µs |
| A text message in a classic log such as Application | `Write-EVXEvent -LogName` | 279 µs |
| Many text messages | Pipe them to one `Write-EVXEvent`, or keep a `ClassicEventWriter` open in C# | 39 µs, C# 32 µs |

For comparison, `New-WinEvent` took 7,391 µs per event, and `Write-EventLog` in
Windows PowerShell 5.1 took 418 µs. The other numbers are from PowerShell 7 and
.NET 10; the [event writing benchmark](Benchmarks/EventWriting/README.md) has
all of them.

```powershell
# One connection for all lines. Objects with Message, Id and EntryType also work.
Get-Content .\import.log |
    Write-EVXEvent -LogName Application -ProviderName Contoso-App -Id 1000
```

## Custom providers without SDK work on target machines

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

The [custom provider guide](Docs/Custom-Providers.md) covers PowerShell, JSON,
typed C#, advanced schemas, signing/trust, remote deployment, named writes,
version compatibility, transactional upgrades, repair, rollback, inventory,
uninstall, security boundaries, and CI/CD. Runnable starting points are
[`Build-CustomProvider.ps1`](Module/Examples/Build-CustomProvider.ps1) and
[`CustomProvider.definition.json`](Module/Examples/CustomProvider.definition.json).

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
evx detect --type ActiveDirectoryAuthentication --since 1.00:00:00 `
    --sigma .\Rules\SuspiciousLogon.yml --include-built-in `
    --jsonl .\Findings.jsonl --report-kind AuthenticationPosture `
    --report-html .\Authentication-Posture.html
```

`--sigma` also accepts a rule folder. Unsupported rules are skipped and listed;
`--sigma-require-all` fails instead. See
[Sigma compatibility](Docs/Sigma-Compatibility.md#rule-sets-with-unsupported-rules).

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

[Splunk, Microsoft Sentinel and syslog](Docs/Forwarding.md) describes how to send
events and findings to a SIEM, once or continuously.

[Privacy policies and evidence exports](Docs/Evidence-Exports.md) describe detached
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
    --since 1.00:00:00 --html .\Authentication.html `
    --excel .\Authentication.xlsx --mail-profile evx-graph `
    --mail-to operations@contoso.com --mail-dry-run
```

Remove `--mail-dry-run` only after the profile and recipients have been
verified. `--mail-profile` selects a Mailozaurr profile ID created with
`New-MailProfile`. `--mail-profile-store` can select a Mailozaurr `profiles.json`
store instead of the default store. See the [Graph certificate and SMTP relay
recipes](Docs/First-Run.md#send-the-report-with-mailozaurr).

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
    -Where { $_.Who -like 'CONTOSO\*' } `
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
available from source builds or qualified tool packages and platform archives.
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
    --interval 00:05:00 --mail-profile evx-graph `
    --mail-to operations@contoso.com `
    --outbox C:\EVX\outbox --notification-buffer-capacity 8192 `
    --ready-file C:\EVX\ready --summary-file C:\EVX\last-run.json

# Inspect or manage collector definitions without adding more PowerShell cmdlets.
evx collector create --name FailedLogons --source DC01,DC02 `
    --type ADUserLogonFailed --output .\FailedLogons.xml --apply
evx collector remove --name FailedLogons

# Ingest once, summarize later, and prune explicitly.
evx query --type ActiveDirectoryAuthentication --collector WEC01 `
    --since 00:15:00 --write-store C:\EVX\events.db
evx report --store C:\EVX\events.db --type ADUserLogonFailed `
    --summary Day --html C:\Reports\FailedLogons-Daily.html
evx store prune --path C:\EVX\events.db --before 2026-01-01T00:00:00Z
```

Query output is JSONL event rows. Queries write bounds and source failures to
standard error. Use `--summary-file query.json` to retain a versioned summary with
row and candidate counts, coverage, and `IsComplete`; use `--require-complete` to
return exit code 2 when the selected input is incomplete. This also works with
`--stream` queries over channels, files, and stored history. Exit code 1 indicates a command failure and 130 indicates
cancellation.

No `evx` option writes over a file that the same command reads, and two outputs
cannot share a file. The command stops before it reads or writes anything and names
both options, also when the paths differ only in spelling or lead to the same file
through a link. `--force` does not change this. Files that are updated in place,
such as `--write-store`, keep working.

Use `--stream` to deliver each normalized row as it arrives without retaining the
selected window in a report snapshot:

```powershell
evx query --path .\Security.evtx --stream --read-mode StructuredData `
    --max 100000 --summary-file .\query-summary.json --require-complete
evx query --type ADUserLogonFailed --collector WEC01 --since 01:00:00 `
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

`--stream` requires `--duplicates None` and cannot accompany `--explain`,
`--write-store`, `--checkpoint`, or `--context-store`. Those operations require
their snapshot or transactional contract. Streaming history uses the payload
already retained in the store; `--read-mode` applies to channel and file sources.

The default read mode is `StructuredDataAndMessage`. Select `StructuredData` to
skip provider-message formatting; `Message` and fields derived from the message
are then unavailable. Generic queries also accept `Metadata` and `Message`.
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
[streaming benchmark](Benchmarks/EventReportStreaming/README.md) for a reproducible
snapshot/stream retention comparison.

Single CSV exports write a companion `file.csv.metadata.json` containing the same
completion summary and the CSV SHA-256. Keep both files when sharing an export and
verify the checksum before trusting the metadata. A CSV and its companion are
separate files; use the ZIP export when one atomic artifact is required. ZIP
manifests also include the completion summary, even when a coverage table is omitted.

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
`--outbox-maximum-pending-batches` to set operator-owned limits. Delivered and
dead-letter evidence is never silently deleted; retention or archival remains
an explicit host policy, and reaching the byte limit stops checkpoint progress.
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
590 ms median. Use the module for interactive composition and the CLI—about
5.1 times faster in this startup workload—where task-trigger latency matters.

## Native PowerShell parity

The goal is parity with the event-log automation contracts that belong in a
library and module, then a stronger reusable surface. A GUI clone of
`Show-EventLog` is intentionally outside that scope.

| Native surface | PSEventViewer/EventViewerX status | Added capability |
| --- | --- | --- |
| `Get-WinEvent` live, remote, path, XPath, hashtable, XML, list log/provider | Covered | Bounded multi-source engine, named data filters, deterministic culture, typed filters, explicit diagnostics, direct exports. |
| `Get-WinEvent` provider messages and raw event data | Covered | Five explicit read modes, render status, event-specific fallback culture, lazy expensive projections. |
| `New-WinEvent` manifest provider writes | Exceeded by `Write-EVXEvent` | Positional compatibility plus named dictionaries, typed payloads, cached registration, package event names, strict schema conversion, structured result. |
| Custom manifest provider authoring and deployment | Additional capability | Typed/hashtable definitions, localization/maps, deterministic SDK build, signed portable package, SDK-free transactional install/upgrade/rollback/uninstall, immutable schema checks. |
| `Get/New/Remove/Clear/Limit/Write-EventLog` classic APIs | Covered by canonical EVX administration cmdlets | Explicit source ownership, verification results, backup-before-clear, consistent local/remote boundaries. |
| `EventLogWatcher` / native subscription | Covered | Bounded backpressure, cancellation, bookmarks, watcher lifecycle and PowerShell actions. |
| `wevtutil` channel/export work | Covered for query, policy, archive, and export | Atomic output, hashes, culture/projection choices, compiled streaming. |
| Windows Event Collector subscriptions | Additional capability | Typed inventory and local mutation with truthful remote limits. |
| Scenario interpretation | Additional capability | Reusable event-type rules and optional bounded DnsClientX enrichment. |

## PowerShell command surface

Version 4 intentionally exposes one canonical command for each responsibility:

| Area | Commands |
| --- | --- |
| Query, report, and export | `Get-EVXEvent`, `Show-EVXEvent`, `New-EVXFilter`, `Export-EVXEvent` |
| Detection and Sigma | `Get-EVXDetectionPack`, `Invoke-EVXDetection`, `Test-EVXSigmaRule`, `Import-EVXSigmaRule` |
| Analysis | `Measure-EVXEvent` |
| Catalog and diagnostics | `Get-EVXLog`, `Get-EVXProvider`, `Test-EVXLog` |
| Readiness and target discovery | `Test-EVXReadiness`, `Get-EVXRequirement`, `Get-EVXTarget` |
| Watchers and checkpoints | `Start-EVXWatcher`, `Get-EVXWatcher`, `Stop-EVXWatcher`, `Reset-EVXEventCheckpoint` |
| Forensic script recovery | `Get-EVXPowerShellScript` |
| Log and source administration | `New-EVXLog`, `Set-EVXLog`, `Clear-EVXLog`, `Remove-EVXLog`, `New-EVXSource`, `Remove-EVXSource`, `Update-EVXLogArchive` |
| Event writing | `Write-EVXEvent` |
| Custom providers | `Test-EVXProviderDefinition`, `New-EVXProviderPackage`, `Get-EVXProvider`, `Install-EVXProviderPackage`, `Uninstall-EVXProviderPackage` |
| Collector subscriptions | `New-EVXCollectorSubscription`, `Get-EVXCollectorSubscription`, `Set-EVXCollectorSubscription` |
| PowerShell recovery | `Get-EVXPowerShellScript` (`-Execution` selects execution records) |

The 35 cmdlets and 80 leaf event types are intentionally different counts.
Cmdlets are reusable workflows; event types are catalog values within those
workflows. Adding a type does not add another query, report, watcher, or WEC
cmdlet. Ten composite types select coherent groups of leaf types for common
operational reports.

Three migration aliases remain: `Find-WinEvent` maps to `Get-EVXEvent`,
`Get-EVXFilter` maps to `New-EVXFilter`, and `Write-EVXEntry` maps to the
classic parameter set of `Write-EVXEvent`. Existing classic calls such as
`Write-EVXEntry -LogName Application -Source LegacyApp -EventId 1000 -Message 'Started'`
continue to bind; `-Source` is an alias of `-ProviderName`.

## Version 4 migration

Version 4 is a deliberate API cleanup:

- C# callers use `EventLogEngine`, `EventTypeEngine`,
  `ClassicEventLogManager`, `EventLogCatalog`, `EventLogSubscription`,
  `EventLogExporter`, and `ManifestEventWriter`; the monolithic
  `SearchEvents` API is removed.
- PowerShell uses the canonical commands above. Provider package inventory is
  part of `Get-EVXProvider`; script and execution recovery share
  `Get-EVXPowerShellScript`; classic and manifest writes share
  `Write-EVXEvent`.
- Typed results are `EventTypeRecord` objects with a stable
  `SourceEvent`, `TypeName`, `EventId`, `RecordId`, `MachineName`, and
  `SourceLogName` envelope. These detached records can be selected, serialized,
  or handed to mail and Teams adapters without adding either dependency.
- General queries default to `ReadMode Message`, not eager `Full`.
- Bookmarks are opt-in. Durable polling uses explicit checkpoint files/keys.
- `MaxEvents` and counters are 64-bit.
- Payload and parsed message projections are lazy where the chosen mode allows
  it.
- Native EVTX export is local-only; remote CSV, JSON Lines, and XML are
  supported and written locally.

These are breaking changes intended to remove duplicate behavior and make cost,
ownership, and failure boundaries predictable.

## Performance

These measurements answer four practical questions: how query cost scales,
what a remote query costs in one lab, how quickly a new process starts, and how
much each report format adds. They are not a universal ranking. Event log
contents, provider message rendering, filters, storage, network latency, and
machine state can change the result.

The [PowerForge event-query suite](Benchmarks/EventLogParsing/README.md) runs at
least three rotated iterations and validates event count, identity, and order
before it updates a published table. Comparison cells show elapsed time and a
ratio to the row's `1.00x` reference; lower is faster. `Skipped` means that a
lane was deliberately not measured, not that it failed.

The current scale and report measurements use a 225,513,472-byte Security EVTX
containing 201,672 readable events on a 32-logical-processor Windows host with
.NET SDK 10.0.400 and PowerShell 7.6.4. The cold-start case uses the committed
184-event smoke fixture and reads one event so it measures process and module
startup rather than large-log throughput. Results describe those fixtures and
that host.

### Query throughput

The scale matrix reads fixed 1,000, 10,000, and 100,000-event windows. It
compares equivalent public jobs, although the returned object schemas are not
byte-identical. EventViewerX was fastest in every measured row. The largest
gain appears in `Metadata`; formatted messages and full materialization narrow
the gap because Windows provider work becomes a larger part of the total cost.

<!-- event-log-scale-benchmark:start -->
| Scenario | Host | Operation | PSEventViewer | DotNet | EventViewerX | GetWinEvent | Result |
| --- | --- | --- | ---: | ---: | ---: | ---: | --- |
| Large-Scale-1000-Full | Core-7.6.4 | Scan | 1.00x (669ms) | 0.88x (590ms) | 0.39x (261ms) | 1.70x (1.14s) | Fastest: EventViewerX |
| Large-Scale-1000-Metadata | Core-7.6.4 | Scan | 1.00x (498ms) | 0.23x (116ms) | 0.22x (109ms) | 1.59x (794ms) | Fastest: EventViewerX |
| Large-Scale-1000-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (680ms) | 0.90x (613ms) | 0.37x (252ms) | 1.68x (1.14s) | Fastest: EventViewerX |
| Large-Scale-10000-Full | Core-7.6.4 | Scan | 1.00x (2.49s) | 1.88x (4.69s) | 0.63x (1.56s) | 2.26x (5.63s) | Fastest: EventViewerX |
| Large-Scale-10000-Metadata | Core-7.6.4 | Scan | 1.00x (616ms) | 0.35x (218ms) | 0.30x (183ms) | 4.50x (2.77s) | Fastest: EventViewerX |
| Large-Scale-10000-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (2.46s) | 1.95x (4.79s) | 0.60x (1.49s) | 2.33x (5.72s) | Fastest: EventViewerX |
| Large-Scale-100000-Full | Core-7.6.4 | Scan | 1.00x (14.63s) | 2.97x (43.40s) | 0.75x (10.92s) | 3.32x (48.59s) | Fastest: EventViewerX |
| Large-Scale-100000-Metadata | Core-7.6.4 | Scan | 1.00x (1.80s) | 0.61x (1.09s) | 0.48x (859ms) | 10.85x (19.49s) | Fastest: EventViewerX |
| Large-Scale-100000-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (14.44s) | 3.00x (43.27s) | 0.73x (10.56s) | 3.37x (48.65s) | Fastest: EventViewerX |
<!-- event-log-scale-benchmark:end -->

### Remote queries

Remote measurements include connection, session, and network cost. The suite
pins one record boundary and requires every engine to return the same ordered
records. These AD0 results describe one lab at one point in time; use the local
scale table for reproducible throughput comparisons.

<!-- event-log-remote-benchmark:start -->
| Scenario | Variables | Host | Operation | PSEventViewer | EventViewerX | GetWinEvent | Result |
| --- | --- | --- | --- | ---: | ---: | ---: | --- |
| Remote-AD0-Security-Latest-100-Metadata | EventCount=100, LogName=Security, MachineName=AD0 | Core-7.6.4 | Query | 1.00x (69ms) | 0.70x (48ms) | 7.89x (546ms) | Fastest: EventViewerX |
| Remote-AD0-Security-Latest-1000-Metadata | EventCount=1000, LogName=Security, MachineName=AD0 | Core-7.6.4 | Query | 1.00x (377ms) | 0.93x (350ms) | 19.42x (7.32s) | Fastest: EventViewerX |
<!-- event-log-remote-benchmark:end -->

### Process startup

Cold-start measurements launch a fresh process for every sample. They answer
the Task Scheduler and event-triggered automation question separately from
steady-state scan throughput. In this run, both CLI forms started in about
115ms; the PowerShell command paths took about 590ms.

<!-- event-log-cold-start-benchmark:start -->
| Scenario | Host | Operation | EventViewerXCli | EventViewerXCliPortable | GetWinEvent | PSEventViewer | Result |
| --- | --- | --- | ---: | ---: | ---: | ---: | --- |
| Smoke-Command-Cold-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (115ms) | 1.01x (116ms) | 5.15x (590ms) | 5.14x (590ms) | Fastest: EventViewerXCli, EventViewerXCliPortable (tie) |
<!-- event-log-cold-start-benchmark:end -->

### Report generation

Reporting measurements include the typed query and the requested renderer.
`All` creates the interactive HTML report, Excel workbook, and compact email
body in one operation. On the measured 1,000-event window, HTML and email each
completed in under 0.7s. At this size the Excel workbook takes about as long to
write as the HTML report; with 10,000 events or more it takes longer. Request
only the formats you need.

<!-- event-log-reporting-benchmark:start -->
| Scenario | Host | Operation | EventViewerXReport |
| --- | --- | --- | ---: |
| Typed-Report-Email | Core-7.6.4 | Scan | 510ms |
| Typed-Report-Html | Core-7.6.4 | Scan | 689ms |
<!-- event-log-reporting-benchmark:end -->

The benchmark guide keeps the byte-identical export results, different-schema
native export comparisons, commands, and full provenance. Those details are
useful when changing the engine or exporter, but they are not presented here
as general EventViewerX performance claims. The
independent [local history suite](Benchmarks/EventStore/README.md) covers
transactional ingestion, indexed queries, summaries, and typed CSV generation.

## Runtime dependencies

EventViewerX uses the Windows `wevtapi` contract, DnsClientX for optional
bounded DNS enrichment, and Microsoft/BCL packages such as
`System.Diagnostics.EventLog`, `System.DirectoryServices` for optional Group
Policy enrichment, and compatibility packages required by the .NET Framework
target. `EventViewerX.Detection` adds OfficeIMO.Yaml for Sigma import, while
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

## Development and release

The build wrappers delegate versioning, library packaging, module packaging,
signing, artifacts, NuGet, PowerShell Gallery, and GitHub release coordination
to PSPublishModule/PowerForge. EventViewerX and PSEventViewer use one version
source and are validated as packed artifacts. The package/module release is
independent from the standalone CLI archives.

Install or update PSPublishModule to the latest version before running the release wrappers.

```powershell
# Inspect the EventViewerX NuGet and PSEventViewer release without producing assets.
.\Build\Build-Module.ps1 -RunMode Plan

# Produce and validate those packages without publishing standalone CLI archives.
.\Build\Build-Module.ps1 -RunMode Build

# Resolve the configured 4.0.X version, publish the EventViewerX libraries to
# NuGet and PSEventViewer to PowerShell Gallery, then create a GitHub release
# with the signed packages, module archive, and generated release notes.
.\Build\Build-Module.ps1 -RunMode Publish

# Build the standalone CLI archives locally. This command does not upload them.
.\Build\Build-Cli.ps1 -RunMode Build

# Build only the two archive styles for a selected runtime.
.\Build\Build-Cli.ps1 -RunMode Build -Runtimes win-arm64

# Plan the complete package, module, CLI, and unified GitHub release.
.\Build\Build-All.ps1 -RunMode Plan
```

The native CLI archive workflow builds FrameworkDependent and PortableCompat
archives on Windows, Linux, and macOS, each on x64 and ARM64 hosts. It rejects
an OS or process architecture mismatch and checks the extracted executable's
version, help, event catalog, portable EVTX query, SQLite ingestion, stored
evidence, and integrity. Its retained JSON evidence includes the source revision
and archive SHA-256 hashes. These checks qualify built archives; public release
signing and publication use the release configuration separately.

Browse [the event query benchmark contract](Benchmarks/EventLogParsing/README.md),
[the local history benchmark contract](Benchmarks/EventStore/README.md),
[the event-type architecture](Sources/EventViewerX/Rules/README-Rules-System.md),
the PowerShell [examples](Module/Examples/), and the C#
[examples](Sources/EventViewerX.Examples/) for deeper integrations.

# PSEventViewer PowerShell guide

This guide is organized by task. All examples work in Windows PowerShell 5.1
and PowerShell 7.6 or later on Windows unless a permission or feature is
explicitly required.

```powershell
Install-Module -Name PSEventViewer -Scope CurrentUser
Import-Module PSEventViewer
```

## Read events

### Local channels

Use native filters whenever possible. They reduce the records Windows must
return and the work PowerShell must perform.

```powershell
Get-EVXEvent `
    -LogName Security `
    -EventId 4624, 4625 `
    -StartTime (Get-Date).AddHours(-1) `
    -ReadMode Metadata `
    -MaxEvents 1000
```

Provider-only discovery finds the channels linked to that provider:

```powershell
Get-EVXEvent `
    -ProviderName Microsoft-Windows-Kernel-General `
    -EventId 12 `
    -MaxEvents 10
```

`New-EVXFilter` creates a reusable `EventViewerX.EventFilter` by default. The
same object can be passed to query, export, watcher, and collector commands.
Use `-AsXPath`, `-LogName`, or `-Path` only when another Windows tool needs
native query text.

```powershell
$filter = New-EVXFilter `
    -EventId 4624, 4625 `
    -StartTime (Get-Date).AddHours(-1) `
    -Level Error, Warning

Get-EVXEvent -LogName Security -Filter $filter -ReadMode Metadata
```

Named-data exclusion uses a native `Suppress` clause so events without the
named field remain in the result:

```powershell
$queryXml = New-EVXFilter `
    -LogName Security `
    -EventId 4624, 4625 `
    -NamedDataExcludeFilter @{
        TargetUserName = 'svc-noisy'
    }

Get-EVXEvent -FilterXml $queryXml -ReadMode StructuredData
```

Do not combine `-NamedDataExcludeFilter` with `-AsXPath`. The Windows Event
Log XPath subset cannot safely express “exclude this value but keep events
where the field is absent,” so the command fails explicitly instead.

### Get-WinEvent-compatible filter hashtables

The familiar keys `LogName`, `ProviderName`, `Path`, `Id`, `Level`,
`Keywords`, `StartTime`, `EndTime`, `UserId`, and `Data` are supported. Extra
keys are treated as named `EventData` fields.

```powershell
Get-EVXEvent -FilterHashtable @{
    LogName       = 'Security'
    Id            = 4625
    StartTime     = (Get-Date).AddHours(-1)
    TargetUserName = 'alice'
} -MaxEvents 100
```

Differences from `Get-WinEvent`:

- A key with an empty list, such as `Id = @()`, is refused. `Get-WinEvent` finds
  nothing then. Null is refused by both.
- Numbers can also be hexadecimal text, such as `'0x1B80'`. Anything but a whole
  number is refused.
- `StartTime` and `EndTime` keep the fraction of a second. `Get-WinEvent` cuts it
  off, so it also returns events from just before the start and leaves out those
  in the last second before the end.

Use `SuppressHashFilter` when a broad native selection needs native
suppressions:

```powershell
Get-EVXEvent -FilterHashtable @{
    LogName           = 'System'
    StartTime         = (Get-Date).AddDays(-1)
    SuppressHashFilter = @{
        Id = 7036
    }
} -MaxEvents 500
```

Offline provider wildcards that must be expanded before a structured
Select/Suppress query are discovered with metadata-only reads. Discovery is
cancellable and stops at `-MaxEventsScanned`, or at 65,536 records when no
explicit scan bound is supplied. If the file is larger, the command fails
instead of silently compiling an incomplete provider list. Use exact provider
names for the fastest large-file path, or raise `-MaxEventsScanned`
deliberately.

### Discoverable typed predicates

Hashtable filters are useful for native event metadata, but typed reports have
domain fields. Ask the definition for those fields instead of guessing XML
names:

```powershell
$filter = New-EVXFilter -Type ADUserLogonFailed
$filter.Fields | Get-Member -MemberType Property
$filter.Fields.ObjectAffected |
    Select-Object Name, Description, ValueType, FilterStage, SupportedOperators

$filter.AllOf(
    $filter.Fields.ObjectAffected.MatchesWildcard('CONTOSO\*'),
    $filter.Fields.IpAddress.NotIn('-', '::1'))

Get-EVXEvent -Filter $filter -TimePeriod Last24Hours
```

For an interactive expression, use the restricted script-block form:

```powershell
Get-EVXEvent -Type ADUserLogonFailed `
    -Where { $_.ObjectAffected -like 'CONTOSO\*' -and $_.IpAddress -notin @('-', '::1') }

Get-EVXEvent -Type ADUserLogonFailed `
    -Where { $_.ObjectAffected -like 'CONTOSO\*' } -Explain

Get-EVXEvent -Type ADUserLogonFailed -Describe

New-EVXFilter -Type ADUserLogonFailed `
    -Where { $_.ObjectAffected -like 'CONTOSO\*' } -Explain
```

The expression is parsed and never invoked. It supports comparison,
membership, wildcard, regex, collection, and Boolean operators but rejects
commands and unrelated variables. `-Explain` shows which comparisons Windows
can prefilter and which require exact managed verification.

Predicates serialize to the same enum-named JSON used by `evx --where`. Let
the builder validate fields and values before saving the file:

```powershell
$filter = New-EVXFilter -Type ADUserLogonFailed
$filter.Fields.ObjectAffected.MatchesWildcard('CONTOSO\*').ToJson() |
    Set-Content -LiteralPath .\failed-logons.filter.json -Encoding utf8

evx query --type ADUserLogonFailed `
    --where .\failed-logons.filter.json --explain
```

### Structured QueryList XML

Use `-FilterXml` for several paths, explicit Select/Suppress combinations, or
an existing Windows Event Viewer custom view.

```powershell
$query = @'
<QueryList>
  <Query Id="0">
    <Select Path="System">*[System[(Level=1 or Level=2)]]</Select>
    <Suppress Path="System">*[System[EventID=10016]]</Suppress>
  </Query>
</QueryList>
'@

Get-EVXEvent -FilterXml $query -ReadMode Message -MaxEvents 100
```

### Resume from a bookmark

Bookmark creation is opt-in so ordinary large scans do not pay for it. Save
the event's `BookmarkXml` string rather than the framework-specific bookmark
object; the string works in Windows PowerShell 5.1 and PowerShell 7.

```powershell
$last = Get-EVXEvent `
    -LogName System `
    -ReadMode Metadata `
    -IncludeBookmark `
    -MaxEvents 1

$last.BookmarkXml | Set-Content -LiteralPath .\system.bookmark.xml

Get-EVXEvent `
    -LogName System `
    -ReadMode Metadata `
    -BookmarkXml (Get-Content -LiteralPath .\system.bookmark.xml -Raw)
```

The query returns the events after the saved one, from the oldest to the newest.
`-Oldest:$false` goes back to the events before it instead. Use
`-BookmarkOffset 0` when the saved event itself must be returned again.

### Offline EVTX files

```powershell
Get-EVXEvent `
    -Path C:\Logs\Security.evtx `
    -Oldest `
    -ReadMode StructuredData `
    -NamedDataFilter @{ TargetUserName = 'alice' } `
    -MaxEvents 100
```

Several files can be read as one deterministic stream:

```powershell
Get-EVXEvent `
    -Path C:\Logs\DC01-Security.evtx, C:\Logs\DC02-Security.evtx `
    -Oldest `
    -ReadMode Metadata `
    -MaxConcurrency 2
```

### Remote computers

```powershell
Get-EVXEvent `
    -LogName Security `
    -MachineName DC01, DC02 `
    -EventId 4740 `
    -MaxConcurrency 4 `
    -ContinueOnError `
    -MaxEvents 500
```

`-ContinueOnError` isolates a failed source so healthy hosts can continue.
Use `-Credential`, `-Authentication` and `-SessionTimeoutMs` when the default
Windows Event Log session is not appropriate. Results retain both the queried source and the computer recorded
inside the event.
When selecting an explicit authentication package for catalog or administration
commands, also provide `-Credential`; the managed Windows catalog API cannot
enforce Kerberos, NTLM, or Negotiate while using its current-identity overload.

### Typed event definitions

Built-in types turn common event families into useful typed objects. A type
owns its source logs, providers, event IDs, filters, and projection, so do not
combine `-Type` with `-LogName`. Use `-LogName` for generic queries. An offline
`-Path` can be combined with `-Type` because the file supplies the container
while the type still supplies the event semantics.

```powershell
Get-EVXEvent `
    -Type ADUserLogonFailed, ADUserLockouts `
    -MachineName DC01, DC02 `
    -TimePeriod Last24Hours `
    -MaxEvents 500 |
    Select-Object TimeCreated, TypeName, MachineName, ObjectAffected, IpAddress
```

DNS enrichment is opt-in and bounded:

```powershell
Get-EVXEvent `
    -Type ADSMBServerAuditV1 `
    -MachineName DC01, DC02 `
    -TimePeriod Last3Days `
    -ResolveDns `
    -DnsTimeoutMs 1000 `
    -DnsMaxConcurrency 8
```

EventViewerX uses DnsClientX for this optional layer because reporting and
multi-host automation need explicit request timeouts, bounded concurrency,
retry classification, stable result status, and testable resolver behavior.
`System.Net.Dns` remains appropriate for simple one-off lookups, but it does
not provide that complete operational contract. DNS failure annotates the
typed event and never removes it from the result stream.

See [`Query-EventTypes.ps1`](../Module/Examples/Query-EventTypes.ps1).

Use `-Definition` when the desired type is not built in. The same JSON can be
queried, reported, watched, or compiled into a WEC subscription without adding
another command:

```powershell
Get-EVXEvent -Definition .\ServiceChanges.json `
    -MachineName SRV01, SRV02 -TimePeriod Last24Hours

Start-EVXWatcher -Definition .\ServiceChanges.json `
    -Action { $_ | ConvertTo-Json -Depth 5 }
```

See [custom event definitions](Event-Definitions.md) and
[`Query-CustomDefinition.ps1`](../Module/Examples/Query-CustomDefinition.ps1).

### Create HTML, Excel, and email output

`Show-EVXEvent` is the one report command. It queries once and renders each
selected output from the same normalized snapshot.

`-Type` and `-Definition` create domain tables. Each populated leaf type has
its own columns and, in Excel, its own worksheet. A composite type therefore
keeps logons, group-policy changes, Kerberos activity, and other incompatible
schemas separate. The primary typed tables do not add Event ID, provider, log
name, or raw message columns. Excel records those technical fields in the
separate `Event Provenance` worksheet. `-LogName` is the generic path and keeps
the familiar Windows event metadata for browsing an arbitrary channel.

```powershell
Show-EVXEvent -Type ActiveDirectoryAuthentication `
    -Collector WEC01 -TimePeriod Last24Hours `
    -HtmlPath .\Authentication.html `
    -ExcelPath .\Authentication.xlsx `
    -EmailPackage -PassThru

Get-EVXEvent -LogName System -EventId 41, 6008 -TimePeriod Last7Days |
    Show-EVXEvent -HtmlPath .\Startup.html
```

With no explicit output and no `-PassThru`, the command creates and opens a
temporary HTML report. `-EmailPackage` returns transport-neutral HTML, plain
text, inline resources, and attachments for delivery adapters; PSEventViewer
itself does not send or own credentials. Its compact
digest distributes the row limit across populated typed sections instead of
letting the first event type consume the entire email.

```powershell
Install-Module Mailozaurr -MinimumVersion 3.0.5 -Scope CurrentUser
Import-Module Mailozaurr -MinimumVersion 3.0.5 -ErrorAction Stop
$email = Show-EVXEvent -Type ADUserLogonFailed `
    -TimePeriod Last24Hours -EmailPackage

$builder = New-Object -TypeName Mailozaurr.MailApplicationBuilder
$mail = $builder.Build()
$profileId = 'evx-graph'
$profile = $mail.Profiles.GetProfileAsync($profileId).GetAwaiter().GetResult()
if (-not $profile) { throw "Mailozaurr profile '$profileId' was not found." }
$message = New-Object -TypeName Mailozaurr.DraftMessage
$message.ProfileId = $profileId
$message.From = New-Object -TypeName Mailozaurr.MessageRecipient `
    -Property @{ Address = $profile.DefaultSender }
$message.To.Add((New-Object -TypeName Mailozaurr.MessageRecipient `
    -Property @{ Address = 'operations@contoso.com' }))
$message.Subject = $email.Subject
$message.HtmlBody = $email.Html
$message.TextBody = $email.PlainText
$request = New-Object -TypeName Mailozaurr.SendMessageRequest
$request.ProfileId = $profileId
$request.Message = $message
$result = $mail.Send.SendAsync($request).GetAwaiter().GetResult()
if (-not $result.Succeeded -or $result.Queued) {
    throw "Mail delivery was not acknowledged: $($result.Message)"
}
```

Create `evx-graph` with the [Graph certificate recipe](First-Run.md#graph-with-an-app-registration-and-certificate),
or change `$profileId` to the [SMTP relay profile](First-Run.md#smtp-relay).
Mailozaurr selects the handler and resolves protected secrets. The module
keeps only the rendered package and has no mail transport dependency.

### Retain and summarize typed history

Use `-StorePath` on the same `Show-EVXEvent` query that creates a report. The
normalized rows, homogeneous report schemas, and event provenance are written
transactionally through the optional DbaClientX-backed SQLite store:

```powershell
$store = 'C:\ProgramData\EventViewerX\events.db'

Show-EVXEvent `
    -Type ActiveDirectoryAuthentication `
    -Collector WEC01 `
    -TimePeriod Last15Minutes `
    -StorePath $store
```

Read retained history with the same typed properties and selectors. A
composite type expands to its stored leaf definitions; it is not treated as a
literal report-table name:

```powershell
$filter = New-EVXFilter -Type ADUserLogonFailed

Show-EVXEvent `
    -FromStore $store `
    -Type ADUserLogonFailed `
    -Where $filter.Fields.ObjectAffected.MatchesWildcard('CONTOSO\*') `
    -StartTime (Get-Date).AddDays(-7) `
    -HtmlPath .\FailedLogons.html `
    -ExcelPath .\FailedLogons.xlsx `
    -CsvPath .\FailedLogons.csv

Show-EVXEvent `
    -FromStore $store `
    -Type ActiveDirectoryAuthentication `
    -StartTime (Get-Date).AddMonths(-1) `
    -SummaryPeriod Day `
    -HtmlPath .\Authentication-Daily.html
```

Repeated collection is safe: reading the same event from the same log again adds
nothing. A copy from ForwardedEvents is kept next to the one from the original log. Retention remains explicit
through `evx store prune`; EventViewerX does not silently delete history.

## Results in the console

Events, typed records and detection findings appear as a summary with a table when you type a command in a local
console. One event shows its whole message and every value, and a
typed record shows every field. A long result is listed while it arrives, and its summary
follows at the end.

Variables and the pipeline get the same objects as before. Files, remote sessions and scheduled tasks get PowerShell's
standard formatting. Typed records have a table there too: the time, the computer and the properties that say most about
their event type.

```text
When                ObjectAffected  IpAddress     Who  LogonType  Computer
----                --------------  ---------     ---  ---------  --------
2026-12-29 08:27:14 CORP\alice      192.0.2.10    -\-  Network    DC01.corp.example
```

The column names are property names, so you can use them in `Select-Object`, `Where-Object` or `Group-Object`. PowerShell
uses one table for a result. When a result has several event types, records of the other types appear as short lists.

```powershell
# Summary and table.
Get-EVXEvent -Type ADUserLogonFailed -MachineName DC01 -MaxEvents 200

# Every row, or every property, with the standard formatting.
Get-EVXEvent -LogName System -MaxEvents 200 | Format-Table TimeCreated, Id, Message
Get-EVXEvent -LogName System -MaxEvents 1 | Format-List *
Get-EVXEvent -Type ADUserLogonFailed -MachineName DC01 -MaxEvents 1 | Format-List *

# Turn the views off for this session.
$env:CONSOLEMONSTER_DEFAULT_VIEWS = '0'
```

The `evx` command accepts the parameter names of the module in its own style, such as `--log-name` and `--max-events`,
and shorter forms such as `--log` and `--max`. `evx query --help` lists them.

`evx query`, `detect`, `measure`, `kerberos-impact` and `types` do the same in a terminal. They write JSON when the
output goes to a file or another program, or with `--json`. `evx query --stream` always writes JSON lines.

Add `--browse` to `evx query` or `evx detect` to open the results in a full-screen list. Type to filter, press F3 to
sort, and read the complete event or finding beside the list.

```powershell
evx detect --log Security --machine DC01 --since 24h --max 20000 --browse
```

`evx watch` keeps a live dashboard on screen until you press Ctrl+C: activity over time, the newest events, and the
accounts, computers and event types that appear most. A summary stays on screen afterwards. `Watch-EVXEvent` does the
same in PowerShell.

```powershell
evx watch --type ADUserLockouts,ADUserLogonFailed --machine DC01
```

To find out why an account keeps getting locked out, use the `AccountLockouts` preset on the domain controllers. It
collects lockouts, unlocks and the failed sign-ins around them, and `evx` lists the computers that the wrong passwords
came from.

```powershell
evx query --preset AccountLockouts --machine DC01,DC02 --since 24h
Get-EVXEvent -Preset AccountLockouts -MachineName DC01, DC02 -TimePeriod Last24Hours |
    Show-EVXEvent -HtmlPath .\Lockouts.html
```

There are presets for servers and their roles too, such as `RestartHistory`, `NtlmRetirement`, `DirectoryHealth` and
`SqlServerHealth`. See [Servers and their roles](Server-Roles.md).

## Choose a read mode

Select the least expensive mode that contains the fields the next step needs.

| Mode | Materialized data | Typical use |
| --- | --- | --- |
| `Metadata` | System fields only | Counts, IDs, timestamps, provider, record ID, large scans |
| `Message` | Metadata plus formatted provider message and labels | Human-readable reports and alerts |
| `StructuredData` | Metadata, typed payload, named data, and XML; no message formatting | Analysis and structured export |
| `RawXml` | Native event XML | Lowest-overhead, byte-stable interchange |
| `Full` | Message and complete structured projection | Interactive investigation |

Messages can be deterministic instead of following the machine locale:

```powershell
Get-EVXEvent `
    -LogName System `
    -ReadMode Message `
    -MessageCulture en-US `
    -FallbackMessageCulture de-DE `
    -MaxEvents 100
```

The result exposes render status. A missing provider resource is distinguishable
from an event whose message is genuinely empty.

### Read messages from remote computers

A remote computer needs a network round trip to write each message. So
`Get-EVXEvent` writes a message on this computer when both computers write the
same text. It compares the first three events of each kind and one in 256 after
that. Kinds that differ, or that only the remote computer knows, keep the remote
text. A code the remote computer can't name, such as `%%1936`, is named when this
computer knows it.

`Watch-EVXEvent` and `Start-EVXWatcher` do the same. Use `-RemoteMessageText` with
`Get-EVXEvent` or `Watch-EVXEvent` to get every message exactly as the remote
computer writes it. This is slower:

```powershell
Get-EVXEvent -MachineName DC01 -LogName Security -EventId 4688 `
    -MaxEvents 100 -RemoteMessageText
```

If you don't need messages, `-ReadMode StructuredData` is the fastest.

## Process large logs

### Stream instead of accumulating

`Get-EVXEvent` writes records as they are detached from Windows. Process the
pipeline incrementally and avoid wrapping the complete command in `@(...)`
unless all records really must be retained.

```powershell
Get-EVXEvent `
    -Path C:\Logs\Security.evtx `
    -Oldest `
    -ReadMode Metadata |
    ForEach-Object {
        # Process one record. Keep this block small.
        if ($_.Id -eq 4625) {
            $_
        }
    }
```

For a custom aggregation, keep only the state you need rather than retaining
event objects:

```powershell
$counts = @{}
Get-EVXEvent -LogName Security -ReadMode Metadata -MaxEvents 100000 |
    ForEach-Object {
        $key = '{0}/{1}' -f $_.ProviderName, $_.Id
        $counts[$key] = 1 + [int] $counts[$key]
    }
$counts.GetEnumerator() | Sort-Object Value -Descending | Select-Object -First 20
```

### Export directly

`Export-EVXEvent` keeps parsing, projection, serialization, buffering, and the
atomic destination-file replacement in compiled code.

```powershell
# Fastest byte-stable interchange.
Export-EVXEvent `
    -Path C:\Logs\Security.evtx `
    -OutputPath C:\Exports\Security.xml `
    -Format Xml `
    -Oldest `
    -Force

# Complete structured records plus deterministic English messages.
Export-EVXEvent `
    -Path C:\Logs\Security.evtx `
    -OutputPath C:\Exports\Security.jsonl `
    -Format JsonLines `
    -ReadMode Full `
    -MessageCulture en-US `
    -Oldest `
    -Force

# Bounded remote export written on the calling computer.
Export-EVXEvent `
    -LogName System `
    -MachineName DC01 `
    -OutputPath C:\Exports\DC01-System.csv `
    -Format Csv `
    -ReadMode Message `
    -BufferCapacity 64 `
    -Force
```

CSV and JSON Lines are projections, so their schemas and byte counts are not
equivalent to another tool unless the selected fields are identical. XML
comparison can use the exact-output contract documented in the
[benchmark guide](../Benchmarks/EventLogParsing/README.md).

Native EVTX export is local-only because Windows creates the file in the target
session. `-ArchiveResources` can retain provider resources needed to render the
archive later.

See [`Export-LargeLog.ps1`](../Module/Examples/Export-LargeLog.ps1).

## Resume and watch

### Durable polling checkpoints

Use a checkpoint when a scheduled task polls a channel repeatedly:

```powershell
Get-EVXEvent `
    -LogName Security `
    -EventId 4625 `
    -RecordIdFile C:\State\FailedLogons.json `
    -RecordIdKey FailedLogons `
    -ReadMode StructuredData
```

Progress is tied to the source and log generation. The engine handles
boundaries without replaying the last accepted event. Reset intentionally:

```powershell
Reset-EVXEventCheckpoint `
    -Path C:\State\FailedLogons.json `
    -Confirm:$false
```

A saved `ForwardedEvents` log has the events of several computers, each with its
own record IDs. `-RecordIdFile` refuses such a file, because it can't tell which
events came later. Read the file without it, or continue the log on the
collector with `-Collector`.

Structured queries can share one checkpoint file without mixing channel record
sequences. Each `Path` in the QueryList receives its own checkpoint entry:

```powershell
[xml] $query = @'
<QueryList>
  <Query Id="0" Path="System">
    <Select Path="System">*[System[Level &lt;= 2]]</Select>
  </Query>
  <Query Id="1" Path="Application">
    <Select Path="Application">*[System[Level &lt;= 2]]</Select>
  </Query>
</QueryList>
'@

Get-EVXEvent `
    -FilterXml $query `
    -RecordIdFile C:\State\CriticalEvents.json `
    -RecordIdKey CriticalEvents `
    -ReadMode StructuredData
```

Reset that workflow with the same key. The reset starts a new generation for
the base key and every existing per-source entry derived from it:

```powershell
Reset-EVXEventCheckpoint `
    -Path C:\State\CriticalEvents.json `
    -RecordIdKey CriticalEvents `
    -Confirm:$false
```

Use bookmarks when another component owns native bookmark XML. Use checkpoints
for a file-backed polling workflow owned by PSEventViewer.

### Watch events live

`Watch-EVXEvent` takes the logs, event types, presets, definitions and filters of `Get-EVXEvent` and stays online. At the
prompt it fills the screen with a live dashboard. Ctrl+C closes it and leaves a summary.

```powershell
Watch-EVXEvent -Type ADUserLogonFailed -MachineName DC01, DC02
Watch-EVXEvent -LogName System, Application -Level Error, Warning
```

`-StartTime` and `-TimePeriod` first show what is already in the logs:

```powershell
Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 -TimePeriod Last1Hour
```

In a pipeline, a variable or a script it returns the same objects as `Get-EVXEvent`, each one when it happens.
`-MaxEvents` and `-TimeOut` end the watch:

```powershell
Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 | ForEach-Object { "$($_.UserAffected) was locked out" }
$shutdown = Watch-EVXEvent -LogName System -EventId 1074 -MaxEvents 1 -TimeOut 01:00:00
```

Every log of every computer is watched on its own. One that can't be opened or stops answering is reported, on the
dashboard or as an error, and the others go on. A computer that was lost isn't connected again until the next watch.
Windows can't send the events of analytic and debug logs live, so a watch of a provider leaves those out.

### Watchers in the background

`Start-EVXWatcher` returns at once and runs a script block for every event while you do something else.

```powershell
$watcher = Start-EVXWatcher `
    -Name FailedLogons `
    -LogName Security `
    -EventId 4625 `
    -Start Future `
    -ReadMode Full `
    -StopAfter 10 `
    -TimeOut (New-TimeSpan -Minutes 30) `
    -Action {
        param($Event)
        $Event | Select-Object TimeCreated, Id, MachineName, Data
    }

Get-EVXWatcher -Id $watcher.Id
Stop-EVXWatcher -Id $watcher.Id -Confirm:$false
```

Watcher buffers are bounded. Keep the action fast; hand expensive downstream
work to another bounded queue when event arrival can be sustained.

See [`Watch-Events.ps1`](../Module/Examples/Watch-Events.ps1).

## Inspect and administer Windows Event Log

### Providers, channels, and health

```powershell
Get-EVXLog -LogName 'Microsoft-Windows-PowerShell/*' -Force |
    Select-Object LogName, IsEnabled, LogMode, MaximumSizeInBytes

Get-EVXProvider `
    -Name Microsoft-Windows-PowerShell `
    -IncludeEvents

Test-EVXLog -LogName System -MaxEventsToScan 10
```

`Get-EVXProvider -NameOnly` avoids materializing provider metadata when only
discovery is needed. `-IncludeEvents` is the expensive, explicit template
inventory. See [`Inspect-Catalog.ps1`](../Module/Examples/Inspect-Catalog.ps1).

### Manifest channel policy

```powershell
Set-EVXLog `
    -LogName Microsoft-Windows-PowerShell/Operational `
    -Enabled $true `
    -MaximumSizeMB 64 `
    -Mode Circular
```

`Update-EVXLogArchive` archives provider resources beside an EVTX file so
historical messages can be rendered on another machine.
Windows may require an elevated session for this operation and for EVTX exports
with `-ArchiveResources`. If Windows rejects resource archiving with error 5
(access denied) or 267 (invalid directory), retry from an administrator session.

### Message texts of other computers

A saved log has the values of an event, not its text. `Export-EVXProviderMessage`
saves the texts of the computers that have them, and `-MessageFile` uses them:

```powershell
Export-EVXProviderMessage `
    -Name 'Microsoft-Windows-Security-Auditing' `
    -MachineName DC01, DC02 `
    -Path .\Contoso.evxmessages

Get-EVXEvent -Path .\Security.evtx -MessageFile .\Contoso.evxmessages
Compare-EVXProviderMessage -Previous .\before.evxmessages -Current .\after.evxmessages
```

The command adds to an existing file. `Show-EVXEvent` and `Export-EVXEvent` take
`-MessageFile` too, and so do `evx query`, `report` and `measure` with `--messages`.
The file is used for messages that Windows does not have on this computer, or not
in the language of `-MessageCulture`. The portable reader shows messages only with
such a file. On Linux and macOS, error codes in them stay numbers, because only
Windows has the texts of its errors.

To read the texts of older providers and the words for numbers from another
computer, the account that runs PowerShell needs access to its administrative
shares (`admin$`, `C$`). A warning names what could not be read.

### Classic logs and sources

```powershell
New-EVXLog `
    -LogName Contoso-App `
    -ProviderName Contoso-App-Source `
    -MaximumKilobytes 20480 `
    -OverflowAction OverwriteAsNeeded

New-EVXSource -LogName Contoso-App -SourceName Contoso-Worker

Clear-EVXLog `
    -LogName Contoso-App `
    -BackupPath C:\EventBackups\Contoso-App.evtx `
    -Confirm:$false

Remove-EVXSource `
    -SourceName Contoso-Worker `
    -Confirm:$false

Remove-EVXLog -LogName Contoso-App -Confirm:$false
```

Creating/removing sources and logs changes machine-wide registry state and
normally requires elevation. See [`Manage-Logs.ps1`](../Module/Examples/Manage-Logs.ps1).

### Windows Event Collector

Collect events of other computers with one command. Run it as administrator on the collector:

```powershell
# See what would change, then do it.
Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02 -WhatIf
Install-EVXCollector -Name DomainControllers -Type ActiveDirectoryAuthentication -SourceComputer DC01,DC02

# Which computers report, and what is wrong with the others?
Test-EVXCollector

# Where do computers send their events, and does it work? This asks the computers.
Get-EVXForwarding -ComputerName DC01,DC02

# Add and remove computers, or stop for a while.
Add-EVXCollectorSource -Name DomainControllers -SourceComputer DC03
Remove-EVXCollectorSource -Name DomainControllers -SourceComputer DC01
Disable-EVXCollectorSubscription -Name DomainControllers
Enable-EVXCollectorSubscription -Name DomainControllers

# Watch or read what arrives.
Watch-EVXEvent -Type ADUserLogonFailed -Collector localhost

# Undo everything that was set up.
Uninstall-EVXCollector -Name DomainControllers
```

`Install-EVXCollector` starts the collector service, turns on the Forwarded Events
log, lets the collector service use the address on which events arrive, creates the
subscription and sets up the computers. Then it waits until they report. Nothing is
installed on the computers. Your account needs administrator rights there, their
Remote Registry service must run, and their firewall must let the collector manage
services and event logs remotely. Windows Remote Management restarts on
them, which closes open remote sessions.

`Test-EVXCollector` looks at one collector, `Get-EVXForwarding` at any computer that may
send events. The first counts what has arrived and says when the Forwarded Events log
is too small. The second also finds collectors that you did not know about. Windows
notes only failures on the computers, so `Working` there means that a subscription
arrived and no failure followed.

`Enable-EVXForwarding` and `Disable-EVXForwarding` change only the computers that
send events. Run them on such a computer when it can't be reached from the collector.
For many computers, allow a group with `-SourceGroup` and set the computers up with
the group policy setting that the command shows. A group policy that sets the list
of collectors replaces what these commands wrote.

Each computer and the collector keep a note of what was changed under
`HKLM\SOFTWARE\Evotec\EventViewerX\Forwarding`. `Uninstall-EVXCollector` undoes only
that, for the computers that `Install-EVXCollector` and `Add-EVXCollectorSource` set up.
Use `Disable-EVXForwarding` for those that you set up with `Enable-EVXForwarding`. A
setting that someone changed later stays as it is, and so does a subscription that
existed before, unless `Install-EVXCollector -Force` replaced it.

The subscription also stays while a computer whose settings have to be undone can't be
reached, so that you can repeat the command. `-Force` removes it anyway; the collector remembers the computer and
the next uninstall tries it again. `Remove-EVXCollectorSubscription` deletes only the
subscription and cleans nothing up. Collected events stay in the log, and connections to
Windows Remote Management stay allowed.

For full control, build and apply the definition yourself:

```powershell
# One-time collector setup and a read-only readiness check use the existing
# Set/Get cmdlets rather than adding WEC-specific command sprawl.
Set-EVXCollectorSubscription -InitializeCollector -Confirm:$false
Get-EVXCollectorSubscription -Readiness

# Source-initiated forwarding scales without maintaining a source list in WEC.
$domainControllersSid = (Get-ADGroup 'Domain Controllers').SID.Value
$definition = New-EVXCollectorSubscription `
    -Name 'Domain controller authentication' `
    -SubscriptionType SourceInitiated `
    -CollectorHostName WEC01.ad.contoso.com `
    -AllowedSourceSid $domainControllersSid `
    -Type ActiveDirectoryAuthentication `
    -Description 'Typed authentication events from domain controllers'

# Apply the returned value through the Windows Event Forwarding
# SubscriptionManager computer policy on the source domain controllers.
$definition.SourceSubscriptionManagerValue
$definition | Set-EVXCollectorSubscription `
    -InitializeCollector -Confirm:$false

Get-EVXCollectorSubscription `
    -Name $definition.SubscriptionId `
    -IncludeRuntimeStatus |
    Select-Object SubscriptionName, Enabled, RuntimeStatus

Set-EVXCollectorSubscription `
    -Name 'Domain controller authentication' `
    -Enabled $true `
    -Confirm:$false

Set-EVXCollectorSubscription `
    -Name 'Domain controller authentication' -Remove -Confirm:$false
```

Inventory can target a remote collector. Updates are intentionally local-only
because the Windows Event Collector write API has no remote-session contract.
`-IncludeRuntimeStatus` is also local-only because the WEC runtime API does not
accept a remote session; use PowerShell remoting to execute it on another
collector.

For source-initiated forwarding, deploy
`$definition.SourceSubscriptionManagerValue` through **Computer Configuration >
Administrative Templates > Windows Components > Event Forwarding > Configure
target Subscription Manager**. The module generates the exact HTTP/HTTPS URI
and refresh interval. The source authorization SDDL is generated from
`-AllowedSourceSid`, so a caller does not need to author SDDL by hand.

Security events are forwarded by Network Service. Preserve each source's
existing Security channel descriptor and grant Network Service read access if
it is missing. Domain controllers require their Domain Controllers group SID
(RID 516) or explicit computer-account SIDs; the inbox Domain Computers ACE
does not authorize domain controllers. `RuntimeStatus.Sources` then provides
per-source Active/Trying state, processed-event counts, heartbeat time, and the
native Windows error code. Do not treat a configured subscription as proven
until sources are Active and events are arriving in `ForwardedEvents`.
Affected Windows Server 2025 builds can terminate the Event Log service when
`ForwardedEvents` evaluates any filtered native XPath, not only a
`TimeCreated` predicate. `Get-EVXEvent -Collector` therefore opens that channel
once with `*` and applies the complete event ID, provider, original-channel,
data, checkpoint, and time selection while it reads. A time limit does not end
the read, because computers can deliver old events late. Direct live logs and
EVTX files retain their selective native-query fast path. Raw filtered
`-FilterXPath` and structured `QueryList` input for `ForwardedEvents` are
rejected before Windows can execute them; use the normal typed/filter
parameters and bound wide collector scans with checkpoints, `-MaxEvents`, or
`-MaxEventsScanned`.
See [`Manage-Collector.ps1`](../Module/Examples/Manage-Collector.ps1).

## Recover PowerShell script blocks

Reconstruct script block fragments from Windows PowerShell or PowerShell
operational events:

```powershell
Get-EVXPowerShellScript `
    -Edition WindowsPowerShell `
    -MachineName DC01, DC02 `
    -OutputPath C:\RecoveredScripts `
    -MaxScripts 100 `
    -MaxEventsScanned 50000 `
    -MaxPendingScripts 512 `
    -MaxCachedEvents 2048 `
    -IncludeQueryInfo
```

Use the `Execution` parameter set when execution context and event sequence are
needed rather than reconstructed source files:

```powershell
Get-EVXPowerShellScript `
    -Execution `
    -Edition WindowsPowerShell `
    -MachineName DC01 `
    -MaxEvents 100 `
    -MaxEventsScanned 50000
```

Use `-EventLogPath` without `-MachineName` to recover from one local exported
operational log. The file is queried exactly once:

```powershell
Get-EVXPowerShellScript `
    -Edition WindowsPowerShell `
    -EventLogPath C:\Logs\WindowsPowerShell-Operational.evtx `
    -OutputPath C:\RecoveredScripts `
    -MaxScripts 100
```

The scan limits are intentional resource bounds, not result counts. The engine
uses a one-record lookahead so hitting a limit is reported as truncation only
when another matching record actually exists. See
[`Restore-PowerShellScripts.ps1`](../Module/Examples/Restore-PowerShellScripts.ps1).

## Write events

### Classic Event Log

```powershell
Write-EVXEvent `
    -LogName Application `
    -ProviderName Contoso-App `
    -Id 1000 `
    -Message 'Service started' `
    -CreateSource `
    -Confirm:$false
```

Source registration is a separate administrative action. `-CreateSource`
makes that opt-in explicit; subsequent writes do not need elevation when the
registered source and log permissions allow them.

### Registered manifest providers

Write an existing provider by ID and ordered payload:

```powershell
Write-EVXEvent `
    -ProviderName Microsoft-Windows-PowerShell `
    -Id 4100 `
    -Payload @('Context', 'User data', 'Payload') `
    -Confirm:$false
```

For an EventViewerX-managed custom provider, write by stable event and field
names:

```powershell
Write-EVXEvent `
    -ProviderName Contoso.Scanner `
    -EventName ScanCompleted `
    -Data @{
        ComputerName = $env:COMPUTERNAME
        FindingCount = 7
    } `
    -Confirm:$false
```

The engine resolves the exact event version, orders named fields according to
the registered schema, converts declared native types, and enforces ETW size
limits. See [Custom providers](Custom-Providers.md) and
[`Write-Events.ps1`](../Module/Examples/Write-Events.ps1).

## Command map

| Job | Commands |
| --- | --- |
| Query/filter/report | `Get-EVXEvent`, `New-EVXFilter`, `Show-EVXEvent` |
| Direct export | `Export-EVXEvent` |
| Durable progress | `Reset-EVXEventCheckpoint` plus checkpoint parameters on `Get-EVXEvent` |
| Real-time events | `Watch-EVXEvent`, `Start-EVXWatcher`, `Get-EVXWatcher`, `Stop-EVXWatcher` |
| Provider/channel catalog | `Get-EVXProvider`, `Get-EVXLog`, `Test-EVXLog` |
| Channel/archive administration | `Set-EVXLog`, `Clear-EVXLog`, `Update-EVXLogArchive`, `Export-EVXProviderMessage`, `Compare-EVXProviderMessage` |
| Classic log/source lifecycle | `New-EVXLog`, `Remove-EVXLog`, `New-EVXSource`, `Remove-EVXSource` |
| Collector subscriptions | `Install-EVXCollector`, `Test-EVXCollector`, `Uninstall-EVXCollector`, `Add-EVXCollectorSource`, `Remove-EVXCollectorSource`, `Get-EVXForwarding`, `Enable-EVXForwarding`, `Disable-EVXForwarding`, `New-`, `Get-`, `Set-`, `Enable-`, `Disable-` and `Remove-EVXCollectorSubscription` |
| PowerShell recovery | `Get-EVXPowerShellScript` |
| Event writes | `Write-EVXEvent` |
| Provider definitions/packages | `Test-EVXProviderDefinition`, `New-EVXProviderPackage`, `Get-EVXProvider`, `Install-EVXProviderPackage`, `Uninstall-EVXProviderPackage` |

Use `Get-Help <command> -Full` for the parameter-level reference generated from
the compiled cmdlet XML documentation.

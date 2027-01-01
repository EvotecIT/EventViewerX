# EventViewerX and PSEventViewer

**Windows event logs you can actually use.** Ask a question such as "who was locked out, and from which computer?" and
get an answer in the console, a report to send around, or typed objects to work with, from PowerShell, .NET or the
command line.

**[Website](https://testimox.com/eventviewerx/)** · [Install](#install) · [Console](#ask-a-question) · [HTML reports](#send-a-report) ·
[Detections](#find-suspicious-activity) · [Live dashboard](#watch-it-live) · [.NET](#use-it-from-net) · [Documentation](#documentation)

[![PowerShell Gallery](https://img.shields.io/powershellgallery/v/PSEventViewer.svg?label=PowerShell%20Gallery)](https://www.powershellgallery.com/packages/PSEventViewer)
[![PowerShell Gallery downloads](https://img.shields.io/powershellgallery/dt/PSEventViewer.svg)](https://www.powershellgallery.com/packages/PSEventViewer)
[![NuGet](https://img.shields.io/nuget/v/EventViewerX.svg?label=NuGet)](https://www.nuget.org/packages/EventViewerX)
[![Test .NET](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-dotnet.yml/badge.svg)](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-dotnet.yml)
[![Test PowerShell](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-powershell.yml/badge.svg)](https://github.com/EvotecIT/EventViewerX/actions/workflows/test-powershell.yml)
[![License](https://img.shields.io/github/license/EvotecIT/EventViewerX.svg)](LICENSE)

![Live dashboard that fills with failed sign-ins, lockouts and group changes on a domain controller](Docs/Images/live-dashboard.gif)

| In the console | As an HTML report |
| --- | --- |
| [![Password spraying and other findings in the console](Docs/Images/detections.png)](#find-suspicious-activity) | [![HTML report that starts with what needs attention](Docs/Images/html-report.png)](#send-a-report) |

- **Answers instead of event IDs.** More than 170 built-in event types turn raw events into records with an account, an
  address, a reason and a computer: sign-ins, lockouts, group and policy changes, Kerberos, NTLM, replication, DNS,
  certificates, SQL Server, Hyper-V, failover clusters, crashes, updates and more.
- **Fast.** Filters run inside Windows, messages are formatted on several threads, and you choose how much of each event
  to read. See [the measurements](#performance).
- **Local, remote, collected or saved.** The same commands read live logs, many servers at once, Windows Event Forwarding
  collectors and `.evtx` files. Saved files can also be read on Linux and macOS.
- **Nothing else to install.** No agent, no server, no database and no outside log parser. EventViewerX uses the Windows
  event log interface directly, and has its own reader for `.evtx` files on other systems.
- **Your own events, without a compiler.** Describe named, typed fields in PowerShell and get a real Windows event
  provider. [See how](#write-your-own-events).
- **Reports people read.** One command creates an HTML report, an Excel workbook, CSV or an email.
- **Detections included.** 63 built-in rules, such as password spraying, and support for Sigma rules, mapped to MITRE ATT&CK.
- **Free and open source**, under the MIT license.

## Install

```powershell
Install-Module PSEventViewer -Scope CurrentUser
```

| You want | Get |
| --- | --- |
| PowerShell commands | [`PSEventViewer`](https://www.powershellgallery.com/packages/PSEventViewer) for Windows PowerShell 5.1 (64-bit) and PowerShell 7.6 or later |
| A command line tool without PowerShell | `evx` for Windows, Linux and macOS: `dotnet tool install -g EventViewerX.Cli` with the .NET 10 SDK, or a ZIP from the [releases page](https://github.com/EvotecIT/EventViewerX/releases) |
| A .NET library | [`EventViewerX`](https://www.nuget.org/packages/EventViewerX) and its [add-on packages](#use-it-from-net) for .NET 10 and .NET Framework 4.7.2 |

## Ask a question

Every picture on this page shows invented accounts, computers and addresses.

The Security log needs an elevated session or membership in Event Log Readers. An empty result can also mean that
auditing is off: `Test-EVXReadiness -Type ADUserLockouts` checks that.

```powershell
# Who failed to sign in, why, and from where?
Get-EVXEvent -Type ADUserLogonFailed -MachineName DC01, DC02 -TimePeriod Last24Hours
```

![Failed sign-ins as a summary: activity over time, the most frequent accounts and addresses, and the newest events](Docs/Images/failed-sign-ins.png)

```powershell
# Who changed group members?
Get-EVXEvent -Type ADGroupMembershipChange -MachineName DC01 -TimePeriod Last7Days
```

![Group changes with the group, the member, the action and who did it](Docs/Images/group-changes.png)

In a script or a pipeline you get normal objects, so everything you know about PowerShell works:

```powershell
Get-EVXEvent -Type ADUserLogonFailed -MachineName DC01 -TimePeriod Last24Hours |
    Group-Object IpAddress -NoElement | Sort-Object Count -Descending

# Who keeps getting locked out, and which computer causes it?
Get-EVXEvent -Type ADUserLockouts -MachineName DC01 -TimePeriod Last7Days |
    Select-Object When, UserAffected, CallerComputerName

# Why did the server restart, and who asked for it?
Get-EVXEvent -Preset RestartHistory -MachineName SRV01 -TimePeriod Last7Days

# Any log, any event ID, any saved file.
Get-EVXEvent -LogName System -EventId 41, 6008 -MaxEvents 20
Get-EVXEvent -Path .\Security.evtx -EventId 4624, 4625 -MaxEvents 100
```

Two defaults differ from `Get-WinEvent`. A plain query returns the message but not the fields, which is faster: add
`-ReadMode Full` when a script uses `.Data` or `.Properties[n].Value`. Event types always read their fields. And messages are in English
when Windows has them, whatever language you use: `-MessageCulture de-DE` changes that.

`Get-EVXEvent` also accepts the `-FilterHashtable`, `-FilterXPath` and `-FilterXml` queries that you use with
`Get-WinEvent`. `evx types` lists every event type, and the [PowerShell guide](Docs/PowerShell-Guide.md) has examples for each task.

## Send a report

```powershell
Get-EVXEvent -Preset AccountLockouts -MachineName DC01, DC02 -TimePeriod Last24Hours |
    Show-EVXEvent -HtmlPath .\Lockouts.html -ExcelPath .\Lockouts.xlsx
```

The report is one file that you can open or send without anything else. It starts with what needs attention and groups
repeated events into problems.

![First page of the HTML report: the numbers, when it happened and what to look at first](Docs/Images/html-report.png)

Each problem says why it matters, what probably caused it and what to do, with the evidence below.

![A problem in the report: one address failed to sign in to 16 accounts, with the likely cause, the next steps and the accounts](Docs/Images/html-problem.png)

There are pages for lockouts, sign-ins and other subjects when the events contain them:

| Lockouts | Sign-ins |
| --- | --- |
| [![Locked accounts and the computers that caused it](Docs/Images/html-lockouts.png)](Docs/Images/html-lockouts.png) | [![Refused sign-ins by reason, account and address](Docs/Images/html-sign-ins.png)](Docs/Images/html-sign-ins.png) |

The report also has search, filters, a light and a dark theme and a print layout. `-EmailPackage` returns the same result
as a ready email.

## Find suspicious activity

```powershell
evx detect --log Security --machine DC01 --since 1d

# The same rules in PowerShell, together with your own Sigma rules.
$rules = Import-EVXSigmaRule -Path .\Rules\*.yml
Get-EVXEvent -LogName Security -MachineName DC01 -TimePeriod Last24Hours -ReadMode StructuredDataAndMessage |
    Invoke-EVXDetection -Rule $rules -IncludeBuiltIn
```

![Detection findings with severity, accounts, times and ATT&CK techniques, and what could not be checked](Docs/Images/detections.png)

Add `--browse` to search all findings and read the evidence of each one in the terminal:

![Full-screen list of findings with the details and events of a password spray](Docs/Images/findings-browser.png)

A result also says what it could **not** check, such as a log that wasn't read, so an empty list never looks safer than
it is.

## Watch it live

```powershell
Watch-EVXEvent -Type ADUserLockouts, ADUserLogonFailed, ADGroupMembershipChange -MachineName DC01, DC02
```

This opens the dashboard at the top of this page and keeps it up to date until you press Ctrl+C. `Watch-EVXEvent` takes the
logs, event types and filters of `Get-EVXEvent`, but no saved files and no end time. In a pipeline it returns the events one by one, as they happen:

```powershell
Watch-EVXEvent -Type ADUserLockouts -MachineName DC01 | ForEach-Object { "$($_.UserAffected) was locked out" }
```

`evx watch` shows the same dashboard without PowerShell, and can also send mail and write files. `Start-EVXWatcher` runs
your script block in the background. To send events to Splunk, Microsoft Sentinel or syslog, use
[`evx forward`](Docs/Forwarding.md).

## Write your own events

Most scripts write one line of text to the Application log, and somebody later takes it apart again. With your own provider
an event has named, typed fields that can be filtered, collected and reported like those of Windows.

That normally takes the Windows SDK, its message compiler and a resource DLL. EventViewerX writes these files itself, so no
computer needs the SDK, a compiler or generated code, not even the one that builds the package:

```powershell
$provider = @{
    ProviderName = 'Contoso.Scanner'
    ProviderGuid = '7a87f315-4b5e-40a2-b748-b0cdd8adab41'
    Version      = '1.0.0'
    Events       = @{
        Name    = 'ScanCompleted'
        Id      = 1000
        Message = 'Scan of {ComputerName} found {FindingCount} issues.'
        Fields  = [ordered] @{ ComputerName = 'String'; FindingCount = 'UInt32' }
    }
}
New-EVXProviderPackage -Definition $provider -OutputPath .\Contoso.Scanner.evxprovider

# Once on every computer that writes these events, as an administrator.
Install-EVXProviderPackage -Path .\Contoso.Scanner.evxprovider

Write-EVXEvent -ProviderName Contoso.Scanner -EventName ScanCompleted -Data @{ ComputerName = 'SRV01'; FindingCount = 3 }
```

For a few plain messages, `Write-EVXEvent -LogName Application` is simpler and needs no package.
[Custom providers](Docs/Custom-Providers.md) covers signing, languages, upgrades and reading the events on other computers.

## And also

| | |
| --- | --- |
| **Define your own event types** | One [definition file](Docs/Event-Definitions.md) works in queries, reports, watchers and collectors. |
| **Manage logs and collectors** | Log size, retention and access, event sources, and [Windows Event Forwarding](Docs/PowerShell-Guide.md#windows-event-collector) in one command. |
| **Export large logs** | CSV, JSON lines, XML or `.evtx`, written directly to disk. |
| **Keep a history** | Optional local SQLite history for trends and long periods. |
| **Recover scripts** | Rebuild PowerShell scripts from script block logging. |
| **Investigate** | Repeatable [investigations](Docs/Investigations.md) with evidence bundles and checksums. |

## Use it from .NET

```csharp
using EventViewerX;

var query = new EventTypeQuery(new[] { EventType.ADUserLogonFailed, EventType.ADUserLockouts }) {
    MachineNames = new string?[] { "DC01", "DC02" },
    TimePeriod = TimePeriod.Last24Hours
};

await foreach (EventTypeRecord item in EventTypeEngine.ReadAsync(query)) {
    Console.WriteLine($"{item.TimeCreated:u} {item.TypeName} {item.MachineName}");
}
```

| Package | What it adds |
| --- | --- |
| [`EventViewerX`](https://www.nuget.org/packages/EventViewerX) | Reading, filtering, typed events, watching, exporting, writing, administration and detection rules |
| [`EventViewerX.Reporting`](https://www.nuget.org/packages/EventViewerX.Reporting) | HTML, Excel, CSV and email reports |
| [`EventViewerX.Detection`](https://www.nuget.org/packages/EventViewerX.Detection) | Sigma rules |
| [`EventViewerX.Evtx`](https://www.nuget.org/packages/EventViewerX.Evtx) | `.evtx` files on Linux, macOS and Windows, also damaged ones |
| [`EventViewerX.Storage`](https://www.nuget.org/packages/EventViewerX.Storage) | Local event history in SQLite |

The .NET 10 versions support trimming and [Native AOT](Docs/Feature-Guide.md#native-aot). There, `EventViewerX` needs only one other package: DnsClientX, from the same team.

## Performance

Time to read 100,000 events from a saved Security log with PowerShell 7:

| What is read | `Get-EVXEvent` | `Get-WinEvent` | Faster |
| --- | ---: | ---: | ---: |
| System fields (ID, time, provider, computer) | 1.8 s | 19.5 s | 10.9x |
| Event fields and message | 14.4 s | 48.7 s | 3.4x |
| Everything, including XML | 14.6 s | 48.6 s | 3.3x |

The numbers were measured on a PC with 32 logical processors, and every run has to return the same events in the same
order. [All measurements](Docs/Performance.md) also cover .NET, remote computers, startup time and reports, and the
[benchmark suite](Benchmarks/EventLogParsing/README.md) runs on your own logs.

## Documentation

The [website](https://testimox.com/eventviewerx/) gives an overview. Everything else is here:

| Start here | |
| --- | --- |
| [First run](Docs/First-Run.md) | Install the module and create a first report |
| [Scheduled reports](Docs/Scheduled-Reports.md) | A report by email every morning, with one command |
| [Onboarding](Docs/Onboarding.md) | Audit policy, permissions, firewall and collectors |
| [PowerShell guide](Docs/PowerShell-Guide.md) | Every task with examples |
| [.NET guide](Docs/EventViewerX-Guide.md) | The library |
| [Feature guide](Docs/Feature-Guide.md) | Every feature in detail, including read modes and the comparison with `Get-WinEvent` |
| [Command reference](Module/Docs/README.md) | All 68 commands |
| [Investigation workflows](Docs/Investigation-Workflows.md) | Lockouts, authentication, Group Policy and collector health |
| [Troubleshooting](Docs/Troubleshooting.md) | Permissions, remote access, missing messages and speed |

| Going further | |
| --- | --- |
| [Servers and their roles](Docs/Server-Roles.md) | Restarts, NTLM, directory health, certification authorities, SQL Server, Hyper-V and clusters |
| [Detection packs](Docs/Operational-Packs.md), [Sigma support](Docs/Sigma-Compatibility.md) | What the rules cover and how to tune them |
| [Captured endpoint investigations](Docs/Endpoint-Investigations.md), [workstation health](Docs/WorkstationHealth.md) | Client computers |
| [Evidence exports and privacy](Docs/Evidence-Exports.md), [security boundaries](Docs/Security.md) | Before you share a report |
| [Privacy](PRIVACY.md) | What EventViewerX reads, saves and sends |
| [Performance gates](Docs/Performance-Gates.md), [event query benchmarks](Benchmarks/EventLogParsing/README.md), [history benchmarks](Benchmarks/EventStore/README.md) | How we measure |
| [Migrating to 4.0](Docs/Migration-4.0.md), [legacy report API](Docs/Legacy-Reports-Inventory.md) | Coming from an older version |
| [Roadmap](Docs/Roadmap.md), [changelog](CHANGELOG.md), [development](Docs/Development.md) | The project |

PSWinReporting and PSWinReportingV2 became part of this project. Their last versions remain available; see
[the project history](Docs/Project-History.md).

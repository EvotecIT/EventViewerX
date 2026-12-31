# Migrating to EventViewerX 4.0

EventViewerX 4.0 is the active successor to PSWinReporting and PSWinReportingV2. The legacy modules remain available from the frozen `PSWinReporting` and `PSWinReportingV2` branches, but new reporting and monitoring work belongs in PSEventViewer and the EventViewerX engine.

This guide describes the EventViewerX 4.0 contract. Do not remove a working legacy schedule until its EventViewerX replacement passes readiness and produces an accepted report from the same sources.

## Package and runtime names

- PowerShell: install and import `PSEventViewer`.
- .NET: reference `EventViewerX`, `EventViewerX.Detection`, `EventViewerX.Evtx`, `EventViewerX.Reporting`, and `EventViewerX.Storage` as needed.
- CLI: build `EventViewerX.Cli` from source with `dotnet build Sources/EventViewerX.Cli/EventViewerX.Cli.csproj --configuration Release`, or use a qualified tool package or platform archive.
- 64-bit Windows PowerShell 5.1 and PowerShell 7.6 or later on Windows expose the same module commands and result contracts.

The five EventViewerX libraries and PSEventViewer use the public 4.0 version series. Check the installed module, package or CLI version when diagnosing behavior; library, module and CLI artifacts have separate delivery lanes. PSWinReporting 1.x and PSWinReportingV2 2.x keep their historical versions and are not upgraded into EventViewerX 4.0.

## Choose the collection path first

| Need | EventViewerX path |
| --- | --- |
| One local computer | Omit `-MachineName`; local is the default |
| Several known computers | `-MachineName` with explicit names |
| Current AD domain or forest | `Get-EVXTarget -ActiveDirectory CurrentDomain` or `CurrentForest`, then pass the successful targets |
| Central Windows Event Collector | `-Collector` and a verified subscription |
| Offline investigation | `-Path` with one or more EVTX files |
| Multi-run history and trends | Write normalized reports to `EventStore`, then query or measure the SQLite store |

Current forest and trusted forests are never implicit. Trusted-forest traversal requires its explicit option and returns per-domain failures rather than hiding partial discovery.

## Prove prerequisites before scheduling

Use `Get-EVXRequirement` to inspect what a type needs and `Test-EVXReadiness` to test the actual source/collector identity. Follow [Onboarding and prerequisites](Onboarding.md) for audit policy, event IDs, permissions, firewall, WEC, and scheduled-task setup.

Readiness is diagnostic. It uses the caller's available permissions and reports `Pass`, `Fail`, `Unknown`, and typed evidence; it does not silently configure Windows.

## Replace custom report scripts with typed definitions and presets

PSWinReporting commonly required custom script blocks because each report owned its own query and formatting logic. EventViewerX uses compiled event types, exact predicates, shared reports, and built-in presets.

```powershell
# Weak authentication signals: NTLMv1, RC4/DES Kerberos, and LDAP signing.
Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last24Hours

# Scheduled task, firewall, or Defender monitoring.
Get-EVXEvent -Preset ScheduledTaskActivity -TimePeriod Last7Days
Get-EVXEvent -Preset FirewallRuleActivity -TimePeriod Last7Days
Get-EVXEvent -Preset DefenderSecurity -TimePeriod Last7Days
```

## Observe Kerberos RC4 enforcement without duplicating domain assessment

EventViewerX 4.0 projects the current encryption evidence in Security events
4768 and 4769, including the ticket and session-key encryption types, processed
account/service/domain-controller supported-encryption masks, available keys,
and client-advertised encryption types. Missing values such as `N/A` remain
unknown; they are not converted into an RC4 or AES conclusion.

KDCsvc System events 201 through 209 are available as one bounded event family:

```powershell
$targets = Get-EVXTarget -ActiveDirectory CurrentDomain
Get-EVXEvent -Type KerberosKdcRc4Audit `
    -MachineName $targets.Targets.ComputerName `
    -TimePeriod Last7Days
```

Before collecting, `Test-EVXReadiness -Type KerberosKdcRc4Audit` verifies the
local KDCsvc provider schema when Windows exposes it. A remote target or a
provider whose event metadata cannot be read remains `Unknown`; an installed
schema is not proof that the rollout phase or traffic conditions will emit an
event.

Each result identifies the event-local issue and whether it is an audit
warning, an enforcement block, or an explicit insecure domain-default warning.
`KerberosActivity` and `AuthenticationHealth` include this family, so the same
contract works through C#, PowerShell, the CLI, WEC, and saved EVTX queries.

EventViewerX deliberately does not enumerate directory accounts, read registry
settings across domain controllers, merge per-controller policy values, or
decide whether an exception is acceptable. Those are assessment-policy jobs
for a consuming product. Keep every domain controller's observation separate
when correlating EventViewerX results with directory or host configuration.

Microsoft documents the [KDCsvc 201-209 rollout and event meanings](https://support.microsoft.com/en-us/topic/how-to-manage-kerberos-kdc-usage-of-rc4-for-service-account-ticket-issuance-changes-related-to-cve-2026-20833-1ebcda33-720a-4da8-93c1-b0496e1910dc)
and the [4768/4769 fields used to detect RC4 dependencies](https://learn.microsoft.com/en-us/windows-server/security/kerberos/detect-remediate-rc4-kerberos).

Portable custom event definitions remain declarative JSON. They cannot execute arbitrary PowerShell or C# code.

## Generate one report snapshot and reuse it

```powershell
$report = Show-EVXEvent -Type ActiveDirectoryAuthentication `
    -Collector WEC01 -TimePeriod Last24Hours `
    -HtmlPath .\Authentication.html `
    -ExcelPath .\Authentication.xlsx `
    -CsvPath .\Authentication.zip `
    -PassThru
```

All formats consume the same normalized rows and source-coverage evidence. A failed target remains visible without discarding successful independent targets.

### Where each PSWinReporting report went

One HTML report now covers these. Choose the types with `Show-EVXEvent -Type`; a page appears when there is something to show on it.

| PSWinReporting report | Event IDs | `-Type` | In the HTML report |
| --- | --- | --- | --- |
| User changes | 4720, 4738 | `ADUserCreateChange` | Users |
| User changes detailed | 5136, 5137, 5139, 5141 | `ADUserChangeDetailed` | Users, with the value before and after |
| User status | 4722, 4723, 4724, 4725, 4726 | `ADUserStatus` | Users |
| User lockouts and unlocks | 4740, 4767 | `ADUserLockouts`, `ADUserUnlocked` | Lockouts, with the computer that caused each one |
| User logon and failed logon | 4624, 4625 | `ADUserLogon`, `ADUserLogonFailed` | Sign-ins |
| Logon Kerberos | 4768, 4769 | `KerberosTGTRequest`, `KerberosServiceTicket` | Sign-ins, Service tickets |
| Computer changes and deletions | 4741, 4742, 4743 | `ADComputerCreateChange`, `ADComputerDeleted` | Computers |
| Computer changes detailed | 5136, 5137, 5139, 5141 | `ADComputerChangeDetailed` | Computers |
| Group membership changes | 4728, 4729, 4732, 4733, 4756, 4757 | `ADGroupMembershipChange` | Groups, with how long administrative access lasted |
| Group create, delete and change | 4727, 4730, 4731, 4734, 4735, 4737, 4755 | `ADGroupCreateDelete`, `ADGroupChange` | Groups |
| Group changes detailed | 5136, 5137, 5139, 5141 | `ADGroupChangeDetailed` | Groups |
| Group enumeration | 4798, 4799 | `ADGroupEnumeration` | Membership lookups |
| Group Policy changes | 5136, 5137, 5141 | `ADGroupPolicyChanges`, `ADGroupPolicyEdits`, `ADGroupPolicyLinks` | Group Policy |
| Organizational unit and other changes | 5136, 5137, 5139, 5141 | `ADOrganizationalUnitChangeDetailed`, `ADOtherChangeDetailed` | OUs and other objects |
| LDAP binding summary and details | 2887, 2889 | `ADLdapBindingSummary`, `ADLdapBindingDetails` | Problems |
| Logs cleared and log full | 1102, 104, 1104 | `LogsClearedSecurity`, `LogsClearedOther`, `LogsFullSecurity` | Logs and auditing, Problems |
| Network access (NPS) | 6272, 6273 | `NetworkAccessAuthenticationPolicy` | Events |
| Reboots and crashes | 12, 13, 41, 1001, 6008 | `OSStartup`, `OSShutdown`, `OSUncleanShutdown`, `OSCrash`, `OSBugCheck` | Restarts, Problems |

The event log size report isn't here because it never came from events. Use `Get-EVXLog` for the size and limits of a log.

## Understand normalization

Known directory and audit values expose a canonical typed value and readable display text while retaining the provider's raw value, normalizer/version, outcome, warnings, and lossless status. Unknown or malformed values are not silently replaced. Unknown `userAccountControl` bits remain explicit canonical flag tokens, so distinct masks cannot collapse into one normalized identity. Active Directory sentinel values remain states rather than invented timestamps: for example, `pwdLastSet = 0` means that a password change is required at next logon, while non-password FILETIME sentinel values retain their own never/not-set meaning.

CSV adds a raw companion field when canonical output differs. PowerShell and .NET callers can inspect `EventReportRow.Values` for raw evidence and `NormalizedValues` for canonical values.

CLI query rows keep event fields flat and place normalization evidence under
`_EventViewerX.Normalization`. The `_EventViewerX` name is reserved in custom
definition fields and aliases so EventViewerX metadata can never overwrite a
declared event value. A custom field named `Normalization` remains valid.

## Group observations without deleting evidence

Occurrence grouping is a view:

- transport grouping joins only exact source-event identity duplicated through direct/WEC collection;
- semantic grouping requires a compiled causal identifier and an explicit window;
- every group retains all observations and a deterministic representative;
- time proximity alone never joins events.

General incident reconstruction is not part of 4.0.

## Aggregate and chart consistently

```powershell
$trend = Get-EVXEvent -Preset AuthenticationHealth -TimePeriod Last7Days |
    Measure-EVXEvent -GroupBy Type,SourceComputer -Bucket Day -Top 10

$trend | Show-EVXEvent `
    -HtmlPath .\Authentication-Trend.html `
    -ExcelPath .\Authentication-Trend.xlsx `
    -CsvPath .\Authentication-Trend.csv
```

For stored history, use `Measure-EVXEvent -FromStore`. EventViewerX selects SQLite pushdown only when it can preserve the exact managed semantics and bounds; bounded `DistinctCount` state therefore uses the managed engine. A single `EventReport` piped to `Measure-EVXEvent` preserves its coverage evidence. Individual `EventReportRow` or typed-event pipeline inputs are accepted, but their completeness is `Unknown` because a loose pipeline cannot prove that it represents a complete source query. Inspect `ExecutionMode`, `InputCompleteness`, `AggregationComplete`, and `Diagnostic` before treating a result as exhaustive. CSV output carries these fields on every aggregation row and emits a metadata row when an incomplete or bounded aggregation has no data rows.

## Preserve Group Policy names across deletion and rename

```powershell
Show-EVXEvent -Type GroupPolicyDirectoryAudit `
    -ContextStorePath C:\ProgramData\EventViewerX\context.db `
    -TimePeriod PastMonth `
    -HtmlPath .\GroupPolicy-Audit.html `
    -ExcelPath .\GroupPolicy-Audit.xlsx
```

The context database is populated only from selected Group Policy audit events. It resolves name-at-event-time, last-known name, current name, state, and reason. It does not enumerate AD or SYSVOL. Keep the database across scheduled runs; deleting it discards the historical context that later deletion events may need.

## Scheduling cutover checklist

- [ ] The selected event types and sources pass readiness for the unattended identity.
- [ ] The first EventViewerX collection covers the intended direct or WEC sources.
- [ ] The SQLite event/context databases are on durable storage with appropriate ACLs and backup policy.
- [ ] A manual report produces accepted HTML/Excel/CSV output.
- [ ] A one-time scheduled readiness/report task succeeds under the real identity.
- [ ] The first closed reporting window is complete; a partial onboarding day is not mistaken for a complete daily report.
- [ ] Only then disable the matching PSWinReporting or PSWinReportingV2 task.

## API changes

Version 4 is a deliberate API cleanup:

- C# callers use `EventLogEngine`, `EventTypeEngine`,
  `ClassicEventLogManager`, `EventLogCatalog`, `EventLogSubscription`,
  `EventLogExporter`, and `ManifestEventWriter`; the monolithic
  `SearchEvents` API is removed.
- PowerShell uses one command for each task. Provider package inventory is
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

## Intentionally deferred

EventViewerX 4.0 does not reserve incomplete public contracts for incidents, built-in notification transports, custom branding/licensing, SQL Server central storage, a Windows service agent, or arbitrary user code inside normalization/grouping. See the [roadmap](Roadmap.md) for the current decision boundary.

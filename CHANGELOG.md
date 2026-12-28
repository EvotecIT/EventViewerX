# Changelog

## Unreleased

- **Breaking:** .NET 8 and PowerShell 7.4 and 7.5 are no longer supported. The libraries target .NET Framework 4.7.2 and .NET 10, and PSEventViewer runs in Windows PowerShell 5.1 and PowerShell 7.6 or later.
- Events, typed records and detection findings appear as a summary with a table in a local console, instead of a list of about 40 properties for every event. Variables, the pipeline, files and remote sessions get the same objects and text as before. Set `CONSOLEMONSTER_DEFAULT_VIEWS` to `0` to turn it off.
- `evx query`, `detect`, `measure`, `kerberos-impact` and `types` show a readable view in a terminal. Add `--json` to get JSON there too. Output to a file or another program is still JSON.
- `evx watch` shows a live view in a terminal: totals, what stands out and the newest events, updated as they arrive. Add `--json` for JSON lines there. `--jsonl` still writes the file.
- The new preset `AccountLockouts` collects lockouts, unlocks and the failed sign-ins around them. `evx query` then also lists each locked account with the computers that the wrong passwords came from.
- **Breaking:** `FailureReason` in `ADUserLogonFailed` now matches the reasons that Windows records. Before, only "account locked out" was right: an expired password was reported as a logon type that is not granted, and a wrong password as the number 2313. `AccountRestrictions` is gone because Windows has no such reason.
- `ADUserLockouts` now has the computer that caused the lockout in `CallerComputerName`, and `UserAffected` has the domain of the account. Before, the computer was missing and its name appeared as the domain. The account lockout report also counts these computers now.
- **Breaking:** `ADUserUnlocked` no longer has `ComputerLockoutOn`. It contained the domain of the account.
- `evx detect` says in a terminal what it could not read when the result is incomplete and the exit code is 2.
- `Write-EVXEvent` stores the values that cmdlets return. Before, a date from `Get-Date` in `-Data` was stored off by the time zone offset and without fractions of a second, and results of commands such as `Test-Path` or `Get-Random` failed. Switches and arrays of bytes work too. Events already written with such a date keep the wrong time.
- Provider packages now contain the names of standard levels, opcodes and keywords, the right channel for every event, and value maps that Windows can find. Before, trace tools could not read a provider built with `New-EVXProviderPackage`. Installed packages keep working and can be removed as before. To correct one, raise its version, then build and install it again.
- Writing an event now fails with a clear error instead of storing wrong data when text contains a null character, when an ANSI field cannot store a character, when a number is too large for a `Float` field, or when the template contains a structure.
- ANSI fields with the output type `win:Utf8`, `win:Json` or `win:Xml` are written as UTF-8, which is how Windows reads them. Fields with a length accept text of exactly that length, and hexadecimal fields accept unsigned numbers.
- The size limit for the fields of one event is 65,448 bytes, the most that Windows accepts. Before, slightly larger events passed our check and were refused by Windows.
- `New-EVXProviderPackage` and `Test-EVXProviderDefinition` warn when the fields of an event come from a plain hashtable, because its order can change between builds. Use `[ordered] @{ ... }`.
- Queries that return more than 64 events with messages now format them on up to eight threads (four for a remote computer), so `Get-EVXEvent` and `EventLogEngine` finish sooner on a computer with free processors. Events keep their order and text, and small queries work as before. The total processor work can grow by up to about 30 percent. Remote logs gain less, because the network takes most of that time.
- `-MaxConcurrency` now also limits these threads. Use `-DisableParallel`, or `MaxConcurrency = 1` on a query, to stay on one thread.
- `Get-EVXEvent` hands events to the PowerShell pipeline with about half the processor work per event.
- Reading a saved file newest first, the default order, is much faster with `-PortableEvtx`, `evx --portable-evtx` and `EvtxSavedEventReader`. They now start at the end of the file, so `-MaxEvents` decodes only the 64 KB chunks it needs and checks just the header of the others, and a read without a limit no longer keeps every event in memory. The events and their order are the same, which is the reverse of the order in the file. Two things differ when a file is damaged: a read with a limit does not report damaged records in chunks it did not read (`EVXEVTX101` says so), and an error that stops the read now comes after the newer events instead of before all of them. An export with a limit can therefore finish, and replace an existing file, without reaching such damage. Exports with `-Oldest` already worked that way.
- `evx query --portable-evtx --stream` works without `--oldest`. `--portable-evtx-executable` still needs it.
- `EventLogExporter` also writes XML directly from `EvtxSavedEventReader` when events are read newest first.
- The portable reader keeps the templates it has read, instead of reading them again in every 64 KB chunk of a file. Logs with many kinds of events gain most. Writing a file as XML needs about a fifth less processor time in a new .NET 10 process, somewhat less with Native AOT, and about 15 MB less memory. The output is unchanged.
- CSV, JSON and XML exports compute the SHA-256 while they write the file, instead of reading it again at the end.
- Reading a remote log without a filter gets the events in up to four parts at the same time after the first 64. Reading 2,000 to 8,000 Security events from three domain controllers took about a fifth to a half less time. Most of it is waiting for the network, so computers with one processor gain too. Events and their order are the same. Reads with a filter stay in one part, since the remote computer would have to repeat the search. `-DisableParallel`, or `MaxConcurrency = 1`, turns this off.
- Reading events needs less memory: names and SIDs that repeat in nearly every event are kept once.
- `EventStore` writes events in about a third less time and with half the memory allocations. Existing stores keep working and still recognize the events they hold.
- JSON Lines exports write to disk in large blocks instead of once or twice for every event. HTML and Excel reports do less work for each text value.
- Reading a saved file for event types or definitions with many providers no longer fails with "The specified query is invalid". `ClientGroupPoliciesApplication` always failed on a file, and so did every query that included it.
- The HTML report shows its problems and changes over time on the first page, with the computers and accounts behind them. The lockout and sign-in pages show sources and hours at a glance, and point out an address that was refused for several accounts.
- Detection reports have a page for the findings: what a match of each built-in rule means, what to check first, and the accounts, addresses and days involved. Exports of findings have the new columns `Account`, `Target` and `Address`.
- Detection reports no longer count findings and timeline entries as events.
- `Invoke-EVXDetection` warns when events were read without their fields, which is the default of `Get-EVXEvent -LogName`. Rules that look at fields could not match such events, and nothing said so. Add `-ReadMode StructuredDataAndMessage`.

## 5.0.0

- **Breaking:** the portable reader now writes values the way Windows does: ISO 8601 timestamps ending in `Z`, GUIDs in braces, binary data without dashes, lowercase hexadecimal numbers, and one `Data` element per item of a string array. Optional elements without a value are left out. Update filters and scripts that match the old text or expect an empty element.
- **Breaking:** `Get-EVXEvent` and `Export-EVXEvent` no longer leave out a log name that does not exist without telling you. The command fails and names the log. With `Get-EVXEvent -ContinueOnError` you get the other logs and an error for the missing one.
- **Breaking:** `evx detect --sigma` and `Import-EVXSigmaRule` run the supported rules of a set and skip the rest. Before, one unsupported rule or malformed file stopped everything. Each skipped rule is listed with its reason, the total is part of the coverage, and `evx` returns exit code 2. `--sigma-skipped-jsonl` writes the list to a file. Use `--sigma-require-all` or `-RequireAll` to fail as before.
- Send events and detection findings to Splunk (HTTP Event Collector), Microsoft Sentinel (Logs Ingestion API) or a syslog server (RFC 5424 over TLS, TCP or UDP) with `Send-EVXEvent`, `evx forward`, `evx detect --to` or `EventForwarder`. `evx forward --follow` keeps sending new events, waits out an unavailable server without queueing on the computer, and continues after a restart. See [Docs/Forwarding.md](Docs/Forwarding.md).
- Read saved files with our own parser in `-PortableEvtx`, `evx --portable-evtx` and `EvtxSavedEventReader`. It returns records the `evtx` package skipped, reads most logs at least five times faster and allocates far less memory. On .NET Framework it no longer needs a binding fix for ServiceStack.Text. The `evtx`, ServiceStack.Text, Serilog, FluentValidation and Crc32.NET packages are gone.
- The portable reader now needs about a third of the processor time and a fifth of the memory allocations to read a whole file, and filters by level, provider, time or event data no longer slow it down. Large files are read on up to four processors. Set `EvtxSavedEventReader.MaximumParallelism` to change this, or to 1 to stay on the calling thread. Events keep their order.
- Read `Data` from events with less than half the memory allocations, for Windows and portable reads. The portable reader also skips an event as soon as its `System` values fail the filter. Damage or unreadable text in the rest of such an event is no longer reported and no longer stops the read.
- Report a chunk whose data does not match its checksum as `EVXEVTX006`. Its readable records are still returned.
- Write Excel reports much faster: a 1,000-event workbook takes about as long as the HTML report instead of several seconds. Reports above one million cells (about 83,000 events) no longer fail.
- `New-EVXLog` and `ClassicEventLogManager.EnsureLog` now apply the maximum size and overflow behavior to the Event Log service, on new and existing logs. Before, they changed only the registry, so a log stayed at its old size, usually 1 MB, and lost older events until the service restarted. Run the command again on affected logs.
- `-OverflowAction DoNotOverwrite` no longer fails. `OverwriteOlder` now takes effect at once instead of after a restart: Windows no longer overwrites events by age, so a full log refuses new events until it is cleared. Logs with automatic backup keep it with either action.
- Classic log state reports the size and overflow behavior the service uses. Sizes below 1028 KB are reported as 1028, the smallest size Windows uses.
- Run Sigma process creation rules without Sysmon: the new `WindowsSecurity` telemetry profile (`--sigma-profile windows-security`) reads Security event 4688. It supports 741 of 2,410 public Windows rules, compared with 256 in strict mode, and refuses rules that need fields the event does not hold.
- `EventLogExporter` writes XML from `EvtxSavedEventReader` without creating an object for each event. This needs about a third less processor time and half the memory.
- The portable reader no longer asks Windows about every timestamp and prepares the fixed parts of an event once per template. Writing a file as XML with Native AOT takes about an eighth less processor work, and reading its fields about a tenth less.
- Writing a portable file as XML takes about another quarter less processor work with Native AOT, and about a tenth less in a new .NET 10 process. After the first records of a template, the text that is the same in every event is copied in one piece. The XML is unchanged.
- `EventLogExporter.ExportFile` as XML and `ExportBatch` now use the `SavedEventReader` of the query. Before, they read the file with Windows and gave no warning.
- `evx detect` checks rules while it reads and keeps only the events that a rule can use. With 40,000 sign-ins and 8,440 findings it needs about half the processor time and 213 MB instead of 566 MB. Findings, evidence and limits are the same. Commands with a trace or report file still keep every evaluated event.
- `evx detect` now needs about half of that processor time and a third less memory again. With `--portable-evtx`, the rules check an event before its XML and `Data` are created. Files read with Windows and live logs gain from the cheaper field lookups. Findings and evidence stay the same.
- `evx detect` keeps matching events in a smaller form until they are evaluated, so 8,440 matches in 40,000 sign-ins need about 20 MB less memory.
- `evx` needs much less memory. In a run with 9,680 matches among 40,000 sign-ins, `evx detect` went from 126 to 74 MB: findings are written one at a time, and an event is released once every rule that uses it has decided. Other commands that read many events gain too, because .NET now collects memory earlier: reading the same file with `evx query` went from 105 to 65 MB.
- The `evx` archives now contain precompiled code for their platform, so short commands need about a third less processor time. The Windows x64 downloads grow by about 4 MB. The .NET tool package is unchanged.
- `evx detect` with `--log` or `--path` no longer asks Windows for the message text of every event when no rule reads it. Checking 2,870 process events on a remote computer took about 3 seconds instead of 11 or more, with the same findings. Traces and reports still show the message. In C#, `EventDetectionPlan.ReadMode` says what the rules need.
- Sigma rules can use `windash` with a text comparison and `base64offset` with `contains`. A rule can now hold 2,048 conditions instead of 512.
- `-ContinueOnError` now returns events from the readable logs when several are read together. Before, one refused log, such as Security for a standard user, could leave the result empty. Every failed log is reported by name with the reason.
- `Get-EVXPowerShellScript -OutputPath` can run again with the same folder. Before, it stopped at the first script it had already saved. A file with other content is still never replaced: it is reported and the other scripts are saved.
- Reading messages from remote computers is much faster. When both computers write the same text, it is written on this computer instead of over the network. The first events of each kind and one in 256 after that are compared, and kinds that differ keep the remote text. Codes such as `%%1936` that the remote computer can't name are now named: update scripts that search messages for the code. `-RemoteMessageText`, `evx --remote-message-text` and `EventLogQueryOptions.RemoteMessageText` return the remote text as before.
- `--sigma` accepts folders and wildcards, and `Import-EVXSigmaRule` and `Test-EVXSigmaRule` accept folders.
- `evx`, `Show-EVXEvent`, `Export-EVXEvent`, `Get-EVXEvent -RecordIdFile`, `New-EVXProviderPackage`, `Backup-EVXStore` and `Restore-EVXStore` now refuse to write over a file that the same command reads, or to use one file for two outputs. This also covers relative paths, different letter case, links and overwrite options such as `-Force`. The check runs before anything is read or written and names both options. Stores and checkpoint files are still updated in place.
- A watcher with `-StopOnMatch` or `-StopAfter` no longer fails to start with "The operation was canceled" when the last event it waits for arrives while it is starting.
- A Sigma rule that several correlations name now runs on its own when any of them sets `generate: true`. Before, another correlation without it kept the rule from running.
- `Invoke-EVXDetection` fails when `-Rule` and `-Pack` supply only empty lists and `-IncludeBuiltIn` is not set. Before, it ran the built-in packs instead.
- Saved events with a negative event ID are skipped and reported as damaged. Before, `EvtxSavedEventReader` stopped with an error.
- `evx detect` with `--log` or `--path` now accepts rules with any number of event IDs. Before, more than 22 failed, so `--include-built-in` needed `--event-id`. `--collector` now works; it always failed. `--log ForwardedEvents` now works with event IDs, providers and time limits.
- Queries of `ForwardedEvents` with a time limit now find events that arrived late. Before, reading stopped at the first event outside the time range. Such queries now read the whole log, so set a scan limit such as `-MaxEventsScanned` when a large log takes too long.
- `evx detect` reads every event when one of its rules names no event ID. Before, another rule's event IDs limited what was read, and the rule missed events without a warning.
- A computer that answers on port 135 but blocks the port of its event log service no longer holds up every other computer for about 42 seconds. It is now refused within about 3 seconds, and the error names the port and the firewall rules to enable. This applies to reading, exporting, clearing, subscriptions, log details and settings. `EventLogPortBlockedException` holds the computer and the port.
- Add the `ProcessCreation` event type. `Test-EVXReadiness -Type ProcessCreation` checks the audit policy and whether command lines are recorded.
- Sigma rules are now read with OfficeIMO.Yaml instead of YamlDotNet, and checked against the Sigma schemas without JsonSchema.Net. Rule IDs and source hashes stay the same. YAML nested deeper than 64 levels returns `EVXSIGMA001` instead of throwing.
- Excel and CSV reports now use OfficeIMO 4.1.0, which no longer needs the Open XML SDK. `evx` now sends email with Mailozaurr 4.0.0.
- Write many classic events through one connection: add `ClassicEventWriter` and pipeline input for classic `Write-EVXEvent` calls. In the write benchmark this is about seven times faster than one call per event.
- Classic writes no longer fail at random with "Access is denied" while a log or source is being added or removed, for example right after `New-EVXLog`. Windows can refuse a single write to any log at that moment, so the write is repeated for a few milliseconds. A real missing permission is still reported.
- Listing channel policies, log details or providers no longer fails, or reports an error, for a log or provider that is removed at that moment. One you name yourself still gives an error, and so does every other failure.
- Subscriptions deliver events without delay when the program keeps the .NET thread pool busy. Installing a provider no longer fails then with "redirected output did not close within 5 seconds".
- A cancelled or timed-out export, archive or subscription now removes its temporary files and handles as soon as Windows returns, even when the thread pool is busy.
- Events written right after `New-EVXLog`, `New-EVXSource`, `EnsureLog` or `EnsureSource` no longer end up in the Application log. Windows can open a new log before it knows the log's source, so these now wait until it does.
- A registered classic source is no longer reported as missing at random while other logs are being removed.
- Set `ActivityId` and `RelatedActivityId` on manifest events, in C# and with `Write-EVXEvent`.
- Show when Windows accepts a manifest event that nothing listens for, for example because the channel is disabled: `ManifestEventWriteResult.HasListener` is false and `Write-EVXEvent` warns.
- Fix `ResolvedManifestEventWriter.Write` for variables declared as `Dictionary<string, object?>`, which were read as a typed payload and rejected.

## 4.2.3

- The HTML report now leads with the problems it found, their impact, evidence, likely cause and next steps. Repeated events are one problem, and every event stays in a filterable table.
- Reports show who changed which users, groups, computers, Group Policy objects and OUs with the value before and after, where accounts were locked out, sign-ins and their results, Kerberos service tickets with outdated encryption, who looked up group members, restarts with their downtime, and how long administrative access lasted.
- The email explains the first problems and lists the others by title instead of repeating event rows.
- Add `EventReportAnalyzer`, which returns the same problems and activity as objects.
- Explain more sign-in failure codes, read the calling process of group membership lookups, and keep the requested period in Group Policy audit reports.
- Read the old and new location of moved users, computers, groups, OUs and other objects in every Windows language, not only English.
- Read changes to universal security groups (event 4755) in `ADGroupChange`. Collector subscriptions built from it now request this event too. Update scheduled `evx` collectors before you apply the new subscription: an older one skips these events and doesn't go back for them.
- **Breaking:** remove `EventReportHtmlOptions`, `Show-EVXEvent -DrawerPlacement` and `evx report --drawer-placement`. Details now open in a drawer at the side on every screen.
- **Breaking:** `EventReportEmailRenderer.RenderAsync` takes `maximumProblems` (3) instead of `maximumRows`, and `evx report --email-rows` is now `--email-problems`.

## 4.2.1

- Read BitLocker suspensions from Management event 773 and key protector changes from the BitLocker API provider, rather than unrelated encryption, privilege-use or DPAPI events. Preserve volume and protector identity.
- Read Windows Update failures from the System log, retaining the update title and error code for Store apps as well as KB updates.
- Qualify Windows, directory, LDAP, SMB, DFSR and IIS sources by their providers. Correct Hyper-V lifecycle channels and the virtual-machine turn-off event, and accept Application-log Group Policy preference providers.
- Parse classic DFSR insertion fields, namespaced task registration metadata, Defender configuration paths and native IIS binding fields. Keep certificate request receipt separate from issuance, preserve request text and hexadecimal serial numbers, and keep automatic log backup separate from clearing.
- Remove rule-routing properties from field discovery and reports. Use numeric severity for report states, display known-zone event times in UTC, preserve complete messages in record details and show error/warning counts in overview cards.
- Keep the existing DHCP lease, SQL database creation, promiscuous-mode, Hyper-V checkpoint creation and AD Connect run-profile identifiers, while marking their invalid native sources unavailable. Discovery exposes the reason; queries and composites fail clearly, and readiness reports the source contract failure before querying machines.
- Preserve detection-pack inspection and stored-history replay when native sources are unavailable or their event IDs change. Require explicit retained-type coverage in historical impact previews, mark unassessed readiness checks as skipped, and honor host-registered source replacements. Reject unsupported native selections before checkpoint probes or predicate explanation.
- Use finding severity for detection overview cards and activity, normalize event timestamps consistently for metrics and ordering, and recover missing IIS bindings independently of a known site ID.
- Update the endpoint-protection pack to 1.0.1: withdraw the invalid promiscuous-mode detection and describe packet-monitor driver service activity accurately. Preserve native log names and useful fallback actions in log-clearing/full reports.
- Extend redacted capture and native-schema regression coverage and the strict .NET 8 and .NET 10 Native AOT smoke.

## 4.2.0

- Add provider-qualified workstation health rules for application crashes and hangs, service failures, disk and NTFS errors, NVMe resets, WHEA errors, display-driver recovery, and boot/shutdown performance.
- Preserve unnamed insertion-string positions after empty XML data entries, so classic application hang details remain correctly aligned.
- Exercise captured health events, typed query projections and observation JSON in the strict .NET 8 and .NET 10 Native AOT smoke.
- Patch the private URI dependency graph and validate module-only releases without requiring standalone CLI archives.

## 4.1.0

- Make the modern .NET 8 and .NET 10 library targets trim and Native AOT compatible, including Detection, Evtx, Reporting and Storage. Enable strict analyzers and native consumer checks.
- Preserve typed rule members and use static built-in factories, interpreted accessors and source-generated JSON contracts. Add generated-contract entry points for caller-owned observation, evidence and stored values, while retaining annotated general reflection APIs.
- Exercise crash/stability reading, predicates, reporting, SQLite storage, evidence bundles, Sigma and EVTX templates in the native smoke for both modern targets.
- Include #159's Windows crash parsing fixes. Shutdown timestamps accept invisible direction marks, and WER bugchecks split the packed code and four parameters while preserving the dump path and report identifier.
- Include #160's patched Native AOT compiler baseline and locked restore coverage.

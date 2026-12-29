---
Module Name: PSEventViewer
Module Guid: 5df72a79-cdf6-4add-b38d-bcacf26fb7bc
Download Help Link: https://testimox.com/eventviewerx/
Help Version: 5.0.0
Locale: en-US
---
# PSEventViewer Module
## Description
Windows event logs for PowerShell: ask who failed to sign in, who was locked out and by which computer, or who changed a group, and get readable results in the console, objects for scripts, or HTML, Excel and email reports. About 100 built-in event types, fast local and remote queries, saved EVTX files, forwarded events, live watching, Sigma and built-in detections, event writing and custom providers. A faster alternative to Get-WinEvent and Get-EventLog.

## PSEventViewer Cmdlets
### [Add-EVXCollectorSource](Add-EVXCollectorSource.md)
Adds computers to a subscription of this collector.

Allows the computers to send events and sets them up. The other computers of the subscription stay as they are.

### [Backup-EVXStore](Backup-EVXStore.md)
Creates a consistent validated EventViewerX store backup.

Uses SQLite snapshot semantics, validates the generated database, and returns its size and SHA-256 checksum.

### [Clear-EVXLog](Clear-EVXLog.md)
Clears Windows Event Log channels through the native engine.

Supports local or remote channels, explicit credentials, and an optional native EVTX backup. A target that fails is reported as an error, and the others are still cleared.

### [Compare-EVXDetectionPack](Compare-EVXDetectionPack.md)
Compares detection pack content or previews changes against bounded historical observations.

### [Disable-EVXCollectorSubscription](Disable-EVXCollectorSubscription.md)
Turns subscriptions of this collector off without deleting them.

### [Disable-EVXForwarding](Disable-EVXForwarding.md)
Stops computers from sending their events to a collector.

Removes the collector from the event forwarding settings. When no collector is left, the changes that Enable-EVXForwarding made to the service and to log permissions are undone too.

### [Enable-EVXCollectorSubscription](Enable-EVXCollectorSubscription.md)
Turns subscriptions of this collector on.

### [Enable-EVXForwarding](Enable-EVXForwarding.md)
Sets computers up to send their events to a collector.

Adds the collector to the event forwarding settings, starts Windows Remote Management, and lets the forwarding service read the given logs. Works on this computer and, through the Remote Registry service, on others. A group policy that sets the same list replaces it at the next refresh.

### [Export-EVXEvent](Export-EVXEvent.md)
Streams Windows events directly to CSV, JSON Lines, XML, or native EVTX.

Uses the EventViewerX native engine and writes directly to the destination without materializing PowerShell objects. Completed output is promoted atomically, so cancellation or failure does not replace an existing file.

### [Export-EVXInvestigation](Export-EVXInvestigation.md)
Captures a reproducible investigation with copied input evidence, canonical observations, effective rules, and verified outputs.

### [Get-EVXAnalysisContract](Get-EVXAnalysisContract.md)
Gets versioned EventViewerX analysis JSON contracts.

Returns Draft 2020-12 schemas for observations, findings, coverage, plans, packs, and rule traces.

### [Get-EVXCollectorSubscription](Get-EVXCollectorSubscription.md)
Returns normalized Windows Event Collector subscription configuration.

Reads local or remote WEC subscription inventory and returns detached snapshots with normalized XML details and query definitions. Remote access uses the caller's Windows identity.

### [Get-EVXDetectionCoverage](Get-EVXDetectionCoverage.md)
Gets evidence and readiness requirements for built-in EventViewerX detection packs.

Returns channels, providers, event IDs, typed projections, audit policies, target roles, and configuration prerequisites.

### [Get-EVXDetectionPack](Get-EVXDetectionPack.md)
Gets the built-in versioned EventViewerX detection packs.

Returns signed-content-ready pack manifests with rule provenance, versions, hashes, licenses, and ATT&CK tags.

### [Get-EVXDiagnostic](Get-EVXDiagnostic.md)
Reads one bounded captured-log batch or interprets a diagnostic code in its declared context.

### [Get-EVXEvent](Get-EVXEvent.md)
Enhanced event querying cmdlet that replaces and extends Get-WinEvent functionality.

Supports local and remote logs, built-in event types, custom JSON definitions, record ID resumes, parallel queries, and rich filtering.

### [Get-EVXForwarding](Get-EVXForwarding.md)
Shows where computers send their events, and whether that works.

Returns a row for each collector of a computer, with the subscriptions that the computer received, the problem and what to do about it. A computer that sends to no collector has the state NotSetUp. The computers themselves are asked, so this works without access to the collector. Windows notes only failures, so Working means that a subscription arrived and no failure followed. Use Test-EVXCollector on the collector to see what has arrived there. Nothing is changed.

### [Get-EVXKerberosImpact](Get-EVXKerberosImpact.md)
Summarizes observed KDCsvc RC4 enforcement impact by domain controller, account, and service.

Distinguishes audit warnings, requests already blocked, and explicit insecure defaults. Event evidence does not certify complete domain coverage.

### [Get-EVXLog](Get-EVXLog.md)
Retrieves event log details by name.

Lists log metadata (size, record count, status) on local or remote machines; supports wildcards.

### [Get-EVXPowerShellScript](Get-EVXPowerShellScript.md)
Retrieves reconstructed PowerShell scripts or execution-context records from event logs.

### [Get-EVXProvider](Get-EVXProvider.md)
Returns registered provider metadata or EventViewerX provider packages.

The default set supports local and remote provider discovery. Patterns list the providers at once, and what Windows knows about one is read when it is used for the first time. An exact name, -AsResult and -IncludeEvents read a provider before it is returned, except for its help link. Package sets inspect a portable .evxprovider file or list machine-wide EventViewerX-managed installations.

### [Get-EVXRequirement](Get-EVXRequirement.md)
Returns event channels, IDs, audit policies, and configuration requirements.

Uses the same compiled requirement catalog intended for readiness checks and generated onboarding guidance.

### [Get-EVXStoredEvent](Get-EVXStoredEvent.md)
Streams filtered rows from an EventViewerX history store.

Emits each normalized row as it is read, keeping memory bounded for large histories. MaxEvents and MaxCandidates report when a result is incomplete.

### [Get-EVXTarget](Get-EVXTarget.md)
Discovers local or explicitly selected Active Directory event targets.

Returns the local machine by default. Current-domain, current-forest, named-domain, named-forest, and trusted-forest discovery are opt-in and preserve per-domain successes and failures.

### [Get-EVXWatcher](Get-EVXWatcher.md)
Retrieves information about active EVX watchers.

Filters by watcher Id or Name and returns watcher metadata such as log, machine, filters, and runtime state.

### [Import-EVXSigmaRule](Import-EVXSigmaRule.md)
Imports supported Sigma YAML as native EventViewerX detection rules.

The YAML adapter is separate from the detection engine because it adds a YAML dependency. Imported rules execute in the same bounded native engine as built-in rules.

Rules that EventViewerX does not support, and malformed files, are skipped with a warning that names the file, the rule and the reason. The import fails when no rule can run. Use RequireAll to fail when any rule is skipped, and Test-EVXSigmaRule to get the skipped rules as objects.

### [Install-EVXCollector](Install-EVXCollector.md)
Collects events of other computers in the Forwarded Events log of this one.

Sets this computer up as a Windows Event Collector, creates a subscription, sets up the computers that send the events, and waits until they report. Run it as administrator on the collector. The other computers need nothing installed, only an account with administrator rights, a running Remote Registry service, and a firewall that lets the collector manage their services and event logs remotely.

What was changed is remembered, so Uninstall-EVXCollector undoes these changes and leaves everything else alone. Two things stay: Windows Remote Management keeps accepting connections on the collector, and a subscription that -Force replaced does not come back.

### [Install-EVXProviderPackage](Install-EVXProviderPackage.md)
Installs or upgrades a portable custom Windows event provider package.

Verifies package hashes and signatures before changing machine state, enforces schema and version compatibility, stages resources under ProgramData, registers the manifest, verifies Windows metadata and channels, and rolls back to the previous provider if activation fails.

The target machine does not require the Windows SDK, Visual Studio, a C# compiler, generated source, or package build tools.

### [Invoke-EVXDetection](Invoke-EVXDetection.md)
Evaluates EventViewerX events with native detection and correlation rules.

Compiles one immutable indexed plan, projects each raw event once, and emits explainable findings with evidence and pack provenance.

Storage is optional. Pipe events directly from Get-EVXEvent, supply detached EventObject instances, or use FromStore to rebuild stateful correlation across process restarts.

### [Invoke-EVXInvestigation](Invoke-EVXInvestigation.md)
Replays a verified investigation without rewriting its original evidence or generated outputs.

### [Invoke-EVXStoreRetention](Invoke-EVXStoreRetention.md)
Applies explicit EventViewerX event and finding retention.

Prunes source events and durable findings independently and can compact free SQLite pages after deletion.

### [Measure-EVXEvent](Measure-EVXEvent.md)
Computes bounded event counts, distinct values, first/last observations, rates, and time trends.

Uses the shared deterministic aggregation contract for pipeline events and safe SQLite pushdown for stored history.

A single EventReport preserves its source-coverage evidence. Individual pipeline rows have unknown completeness because a pipeline cannot prove that it contains the complete source query.

### [New-EVXCollectorSubscription](New-EVXCollectorSubscription.md)
Creates a typed collector- or source-initiated WEC subscription definition.

Builds safe Windows Event Collector XML from typed reports, custom definitions, a QueryList, or common event filters. The command does not change the collector; pipe the definition to Set-EVXCollectorSubscription to apply it.

### [New-EVXFilter](New-EVXFilter.md)
Creates a reusable typed Windows Event Log filter or compiles it to native query text.

The default output is EventViewerX.EventFilter for native event metadata. Supply Type or Definition to discover typed domain fields and build a reusable EventPredicate. Use AsXPath, LogName, or Path when native query text is required by Get-WinEvent, Event Viewer, or WEC.

### [New-EVXLog](New-EVXLog.md)
Creates a new Windows event log with optional size and retention settings.

Applies explicit desired state through ClassicEventLogManager and reports exactly what changed.

### [New-EVXProviderPackage](New-EVXProviderPackage.md)
Compiles a portable custom Windows event provider package.

Validates the schema, optionally compares a compatibility baseline, compiles the Windows event metadata and localized messages in-process, hashes every file, optionally signs package identity and hashes, and emits one portable .evxprovider file.

No Windows SDK, Visual Studio, native compiler, generated source, or external build tool is required.

### [New-EVXSource](New-EVXSource.md)
Registers a classic Windows Event Log source explicitly.

Creates only the requested source registration and supports provider message, parameter, and category resource files. The command reports whether it created anything.

### [Open-EVXInvestigation](Open-EVXInvestigation.md)
Opens an investigation after checking every file that its manifest lists. The manifest itself is not signed, so a change to it is not noticed.

### [Remove-EVXCollectorSource](Remove-EVXCollectorSource.md)
Removes computers from a subscription of this collector.

The computers may no longer send events for it, and their settings are undone unless another subscription of this collector needs them. A computer whose settings have to be undone, but that can not be reached, stays in the subscription, so that the command can be repeated.

### [Remove-EVXCollectorSubscription](Remove-EVXCollectorSubscription.md)
Deletes subscriptions of this collector.

Changes only the collector. Uninstall-EVXCollector also undoes the settings of the computers that send events.

### [Remove-EVXLog](Remove-EVXLog.md)
Removes an event log from the system.

Supports local or remote removal with ShouldProcess confirmation; useful for cleanup of custom logs. Application, System, Security, Setup, ForwardedEvents, HardwareEvents and Windows PowerShell belong to Windows and are refused.

### [Remove-EVXSource](Remove-EVXSource.md)
Removes an event source from Windows Event Log.

Deletes the provider registration locally or on a remote machine with optional log scoping.

### [Reset-EVXEventCheckpoint](Reset-EVXEventCheckpoint.md)
Resets persisted event-query checkpoint progress safely.

Starts a new checkpoint generation under the shared file lock so an in-flight query from the previous generation cannot restore stale progress. Use this cmdlet instead of deleting only the RecordIdFile compatibility file because generation state is stored in a visible companion .state.json file.

### [Restore-EVXStore](Restore-EVXStore.md)
Restores an EventViewerX store from a validated backup.

Validates the backup before replacement, uses an atomic recovery file, and restores the original database automatically when post-replacement validation fails. A damaged store is renamed and kept. Stop active readers and writers first.

### [Send-EVXEvent](Send-EVXEvent.md)
Sends events and detection findings to Splunk, Microsoft Sentinel or a syslog server.

Accepts events from Get-EVXEvent and findings from Invoke-EVXDetection, sends them in batches and repeats a batch after a failure that can pass, such as throttling or a lost connection. A batch whose answer was lost is sent again, so a target can receive a record twice.

Splunk is reached through its HTTP Event Collector, Microsoft Sentinel through the Azure Monitor Logs Ingestion API, and syslog servers with RFC 5424 messages that contain JSON. To forward a log continuously, use the evx forward command.

### [Set-EVXCollectorSubscription](Set-EVXCollectorSubscription.md)
Applies a typed local WEC subscription definition or changes its enabled state.

Definition input creates or updates a subscription through the Windows inbox collector utility. The state set uses the supported WEC API. Both paths verify persisted state. Definition apply is cancellable and time-bounded; failed apply is rolled back and reports explicitly when rollback cannot establish a known persisted state.

### [Set-EVXLog](Set-EVXLog.md)
Updates Windows Event Log channel policy.

Configures enabled state, maximum size, retention mode, file path, or security descriptor and returns a detailed per-log result.

### [Show-EVXEvent](Show-EVXEvent.md)
Queries or accepts EventViewerX events and creates polished HTML, Excel, or email output.

Show-EVXEvent uses one normalized report snapshot for every selected output. A Type owns its source channels and event IDs; LogName is reserved for generic event queries.

Typed and custom definitions render only their domain fields. Composite types keep each leaf schema in a separate table and Excel worksheet, while Event Provenance retains the technical Windows event context.

### [Start-EVXWatcher](Start-EVXWatcher.md)
Starts real-time monitoring of Windows Event Logs with customizable filters and actions.

Supports explicit event IDs or EventType, provider-side filtering, optional staging events, auto-stop conditions, and a callback for each match.

### [Stop-EVXWatcher](Stop-EVXWatcher.md)
Stops running EVX watchers by identifier, name, or en masse.

Requires exactly one selector and reports missing identifiers or names instead of silently doing nothing. Use PassThru to return each watcher that was stopped.

### [Test-EVXCollector](Test-EVXCollector.md)
Checks whether computers send their events to this collector, and says what is wrong when they do not.

Returns a row for each computer of the subscription, with its last event, its events per hour, the problem and what to do about it. On a busy collector, the newest 50,000 events are projected to an hour, and a computer that is not among them has no numbers. The collector has its own row when it has a problem, or when its log keeps events for less than a day. Get-EVXForwarding shows the same from the side of the computers. Nothing is changed.

### [Test-EVXDetectionPack](Test-EVXDetectionPack.md)
Runs the executable fixture contracts shipped with built-in EventViewerX detection packs.

Runs positive, negative, exact-boundary, and known-benign scenarios against each rule in isolation.

### [Test-EVXLog](Test-EVXLog.md)
Runs a bounded Windows Event Log connectivity and query probe.

Executes a metadata-only query through the same owned native reader used by Get-EVXEvent, within a fixed budget, and returns the newest matching timestamp plus optional channel metadata.

### [Test-EVXProviderDefinition](Test-EVXProviderDefinition.md)
Validates a custom Windows event provider definition.

Checks provider identity, channels, event versions, field references, maps, localization, Windows limits, and schema compatibility before any native build tools or machine registration are used.

### [Test-EVXReadiness](Test-EVXReadiness.md)
Assesses EventViewerX prerequisites without changing Windows configuration.

Composes explicit target discovery, native Event Log probes, effective local audit policy, observed-event evidence, and safe provider configuration checks. Permission-limited evidence remains Unknown instead of being guessed.

### [Test-EVXSigmaRule](Test-EVXSigmaRule.md)
Validates and compiles Sigma YAML against the EventViewerX supported subset.

Returns structured diagnostics and native rules without executing them. Unsupported behavior is reported explicitly and is never weakened silently.

### [Test-EVXStore](Test-EVXStore.md)
Validates an EventViewerX history store.

Runs SQLite integrity checks and verifies the supported base, identity, and finding schema contracts.

### [Uninstall-EVXCollector](Uninstall-EVXCollector.md)
Removes a subscription and everything that was set up for it.

The computers stop sending events to this collector, the subscription is deleted, and with the last subscription this computer stops being a collector. Only changes that Install-EVXCollector and Add-EVXCollectorSource made are undone. A subscription that existed before stays, unless Install-EVXCollector -Force replaced it, and a computer that was set up with Enable-EVXForwarding needs Disable-EVXForwarding. Events that were already collected stay in the log, and Windows Remote Management keeps accepting connections on the collector.

When the settings of a computer have to be undone and it can not be reached, the subscription stays, so that the command can be repeated.

### [Uninstall-EVXProviderPackage](Uninstall-EVXProviderPackage.md)
Unregisters an EventViewerX-managed custom event provider.

Removes the active manifest registration. Package and schema files are retained by default so archived EVTX records remain renderable and the provider can be restored; use RemoveFiles only when that history is no longer required.

### [Update-EVXLogArchive](Update-EVXLogArchive.md)
Archives provider resources beside exported EVTX files.

Creates localized message resources in the adjacent LocaleMetaData directory. Keep that directory alongside the EVTX when copying the archive to computers that do not have the source provider installed.

### [Watch-EVXEvent](Watch-EVXEvent.md)
Shows events while they happen, until you press Ctrl+C.

Takes the logs, event types, presets, definitions and filters of Get-EVXEvent, but no saved files and no end time. At the prompt it fills the screen with a live view: how many events arrive, the newest ones, and who and what appears most. Ctrl+C closes the view and leaves a summary.

In a pipeline, a variable or a script it returns the same objects as Get-EVXEvent, one by one as they arrive. Use MaxEvents or TimeOut to end it there.

Every log of every computer is watched on its own. One that can't be opened or stops answering is reported, and the others go on.

### [Write-EVXEvent](Write-EVXEvent.md)
Writes classic Event Log entries or registered manifest/ETW events.

The Classic parameter set writes through a registered classic source. Manifest parameter sets resolve the registered event schema, validate native values, and write positional, named, or typed payloads. Classic messages and -Data values can be piped, and all piped events reuse one connection.

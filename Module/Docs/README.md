---
Module Name: PSEventViewer
Module Guid: 5df72a79-cdf6-4add-b38d-bcacf26fb7bc
Download Help Link: https://testimox.com/eventviewerx/
Help Version: 5.1.0
Locale: en-US
---
# PSEventViewer Module
## Description
Windows event logs for PowerShell: ask who failed to sign in, who was locked out and by which computer, or who changed a group, and get readable results in the console, objects for scripts, or HTML, Excel and email reports. More than 160 built-in event types, fast local and remote queries, saved EVTX files, forwarded events, live watching, Sigma and built-in detections, event writing and custom providers. A faster alternative to Get-WinEvent and Get-EventLog.

## PSEventViewer Cmdlets
### [Add-EVXCollectorSource](Add-EVXCollectorSource.md)
Adds computers to a subscription of this collector.

### [Backup-EVXStore](Backup-EVXStore.md)
Backs up an event store while it is in use.

### [Clear-EVXLog](Clear-EVXLog.md)
Clears Windows event logs, after a backup if you want one.

### [Compare-EVXDetectionPack](Compare-EVXDetectionPack.md)
Compares two versions of a detection pack.

### [Compare-EVXProviderMessage](Compare-EVXProviderMessage.md)
Shows which event texts are new, gone or different between two message files.

### [Disable-EVXCollectorSubscription](Disable-EVXCollectorSubscription.md)
Turns subscriptions of this collector off without deleting them.

### [Disable-EVXForwarding](Disable-EVXForwarding.md)
Stops computers from sending their events to a collector.

### [Enable-EVXCollectorSubscription](Enable-EVXCollectorSubscription.md)
Turns subscriptions of this collector on.

### [Enable-EVXForwarding](Enable-EVXForwarding.md)
Sets computers up to send their events to a collector.

### [Export-EVXEvent](Export-EVXEvent.md)
Exports events to CSV, JSON Lines, XML or EVTX.

### [Export-EVXInvestigation](Export-EVXInvestigation.md)
Saves the events, rules and results of an investigation together, so it can be checked and repeated later.

### [Export-EVXProviderMessage](Export-EVXProviderMessage.md)
Saves the message texts of event providers to a file.

### [Get-EVXAnalysisContract](Get-EVXAnalysisContract.md)
Returns the JSON schemas of findings, coverage and other analysis results.

### [Get-EVXCollectorSubscription](Get-EVXCollectorSubscription.md)
Lists the event subscriptions of a Windows Event Collector.

### [Get-EVXDetectionCoverage](Get-EVXDetectionCoverage.md)
Shows what the built-in detections need in order to find something.

### [Get-EVXDetectionPack](Get-EVXDetectionPack.md)
Lists the built-in detection packs and their rules.

### [Get-EVXDiagnostic](Get-EVXDiagnostic.md)
Reads diagnostic log files, or explains an error code.

### [Get-EVXEvent](Get-EVXEvent.md)
Reads Windows events: live, remote, saved or forwarded, by built-in event type, preset or filter.

### [Get-EVXForwarding](Get-EVXForwarding.md)
Shows where computers send their events, and whether that works.

### [Get-EVXKerberosImpact](Get-EVXKerberosImpact.md)
Shows which accounts and services are affected by the Kerberos RC4 hardening of domain controllers.

### [Get-EVXLog](Get-EVXLog.md)
Lists event logs with their size, record count and settings.

### [Get-EVXPowerShellScript](Get-EVXPowerShellScript.md)
Recovers PowerShell scripts that ran on a computer from its event logs.

### [Get-EVXProvider](Get-EVXProvider.md)
Lists event providers and the events they can write.

### [Get-EVXReport](Get-EVXReport.md)
Lists the scheduled reports of this computer with their next and last run.

### [Get-EVXRequirement](Get-EVXRequirement.md)
Shows which logs, event IDs and audit policies an event type needs.

### [Get-EVXStoredEvent](Get-EVXStoredEvent.md)
Reads events from an event store.

### [Get-EVXTarget](Get-EVXTarget.md)
Finds the computers to read events from, such as the domain controllers of a domain or forest.

### [Get-EVXWatcher](Get-EVXWatcher.md)
Lists the running event watchers.

### [Import-EVXSigmaRule](Import-EVXSigmaRule.md)
Loads Sigma rules, so that Invoke-EVXDetection can run them.

### [Install-EVXCollector](Install-EVXCollector.md)
Collects events of other computers in the Forwarded Events log of this one.

### [Install-EVXProviderPackage](Install-EVXProviderPackage.md)
Installs or updates a custom event provider from a package file.

### [Invoke-EVXDetection](Invoke-EVXDetection.md)
Looks for suspicious activity in events, with built-in rules, your own rules or Sigma rules.

### [Invoke-EVXInvestigation](Invoke-EVXInvestigation.md)
Runs a saved investigation again.

### [Invoke-EVXReport](Invoke-EVXReport.md)
Creates a scheduled report now.

### [Invoke-EVXStoreRetention](Invoke-EVXStoreRetention.md)
Deletes old events and findings from an event store.

### [Measure-EVXEvent](Measure-EVXEvent.md)
Counts events: how many, how often, by whom and when.

### [New-EVXCollectorSubscription](New-EVXCollectorSubscription.md)
Creates the definition of an event subscription for a Windows Event Collector.

### [New-EVXFilter](New-EVXFilter.md)
Creates a filter that can be used again, or the query text for other tools.

### [New-EVXLog](New-EVXLog.md)
Creates an event log, with its size and retention if you want.

### [New-EVXProviderPackage](New-EVXProviderPackage.md)
Builds a package with your own event provider from a JSON definition.

### [New-EVXSource](New-EVXSource.md)
Registers an event source for a classic event log.

### [Open-EVXInvestigation](Open-EVXInvestigation.md)
Opens a saved investigation after checking every file in it.

### [Register-EVXReport](Register-EVXReport.md)
Creates an event report every day or every week, and sends it by email, saves it, or both.

### [Remove-EVXCollectorSource](Remove-EVXCollectorSource.md)
Removes computers from a subscription of this collector.

### [Remove-EVXCollectorSubscription](Remove-EVXCollectorSubscription.md)
Deletes subscriptions of this collector.

### [Remove-EVXLog](Remove-EVXLog.md)
Removes a custom event log.

### [Remove-EVXSource](Remove-EVXSource.md)
Removes an event source.

### [Reset-EVXEventCheckpoint](Reset-EVXEventCheckpoint.md)
Makes the next Get-EVXEvent run with a record ID file start from the beginning.

### [Restore-EVXStore](Restore-EVXStore.md)
Restores an event store from a backup.

### [Send-EVXEvent](Send-EVXEvent.md)
Sends events and detection findings to Splunk, Microsoft Sentinel or a syslog server.

### [Set-EVXCollectorSubscription](Set-EVXCollectorSubscription.md)
Creates or changes an event subscription on this collector, or turns it on or off.

### [Set-EVXLog](Set-EVXLog.md)
Changes the settings of event logs.

### [Show-EVXEvent](Show-EVXEvent.md)
Turns events into HTML, Excel or email reports.

### [Start-EVXWatcher](Start-EVXWatcher.md)
Runs a script block for every new event that matches, in the background.

### [Stop-EVXWatcher](Stop-EVXWatcher.md)
Stops event watchers.

### [Test-EVXCollector](Test-EVXCollector.md)
Checks whether computers send their events to this collector, and says what is wrong when they do not.

### [Test-EVXDetectionPack](Test-EVXDetectionPack.md)
Runs the tests of the built-in detections.

### [Test-EVXLog](Test-EVXLog.md)
Checks whether an event log can be read, and how current it is.

### [Test-EVXProviderDefinition](Test-EVXProviderDefinition.md)
Checks the definition of a custom event provider.

### [Test-EVXReadiness](Test-EVXReadiness.md)
Checks whether computers are set up to log and deliver the events you need.

### [Test-EVXSigmaRule](Test-EVXSigmaRule.md)
Checks whether Sigma rules can run in EventViewerX.

### [Test-EVXStore](Test-EVXStore.md)
Checks whether an event store is healthy.

### [Uninstall-EVXCollector](Uninstall-EVXCollector.md)
Removes a subscription and everything that was set up for it.

### [Uninstall-EVXProviderPackage](Uninstall-EVXProviderPackage.md)
Removes a custom event provider that EventViewerX installed.

### [Unregister-EVXReport](Unregister-EVXReport.md)
Removes a scheduled report.

### [Update-EVXLogArchive](Update-EVXLogArchive.md)
Saves the message texts beside an exported EVTX file, so it can be read on other computers.

### [Watch-EVXEvent](Watch-EVXEvent.md)
Shows events while they happen, until you press Ctrl+C.

### [Write-EVXEvent](Write-EVXEvent.md)
Writes events to a classic event log, or as events of a registered provider.

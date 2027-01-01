# Privacy

This page covers the EventViewerX library, the PSEventViewer PowerShell module and the `evx` command line tool.

EventViewerX runs on your computers. Evotec doesn't receive any data from it: there is no telemetry, account or update check.

It reads the Windows event logs and files you choose. These can contain personal data such as user names, computer names and IP addresses.

Reports, exports and history databases are saved where you choose. A PowerShell report opened without a path is saved in your temporary folder. Scheduled reports keep their settings, history and any mail password you give them on the computer that runs them. All of these files stay until you delete them or clean them up with the commands for it.

Data leaves your computer only when you ask for it, for example by reading a remote computer, sending an email, forwarding events or looking up the names of IP addresses. The service you send it to then handles it under its own terms.

You can [leave out or replace personal values](Docs/Evidence-Exports.md) when you export a report.

Questions: <https://github.com/EvotecIT/EventViewerX/issues>

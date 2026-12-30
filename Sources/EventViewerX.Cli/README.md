# evx

Windows event logs in the terminal: ask who failed to sign in, who was locked out or what changed, look for suspicious
activity, and watch it live.

```powershell
dotnet tool install -g EventViewerX.Cli
```

This needs the .NET 10 SDK. Without it, download the ZIP for Windows, Linux or macOS from the
[releases page](https://github.com/EvotecIT/EventViewerX/releases). The ones named `PortableCompat` need no .NET at all.

```powershell
# What can I ask?
evx types

# Look for suspicious activity in the last day.
evx detect --log Security --machine DC01 --since 24h

# Errors and warnings from two logs.
evx query --log System,Application --level Error,Warning --since 24h

# Watch lockouts, failed sign-ins and group changes as they happen.
evx watch --type ADUserLockouts,ADUserLogonFailed,ADGroupMembershipChange --machine DC01
```

![Live dashboard with failed sign-ins, lockouts and group changes on a domain controller](https://raw.githubusercontent.com/EvotecIT/EventViewerX/master/Docs/Images/live-dashboard.gif)

`evx --help` lists the commands, and `evx query --help` explains every option of one.

- More than 160 built-in event types, and any other log, event ID or filter.
- Live logs, remote computers, forwarded events and saved `.evtx` files. Saved files can also be read on Linux and macOS.
- 63 built-in detection rules and your own Sigma rules.
- HTML, Excel, CSV and email reports, and direct export of large logs.
- `--browse` opens the results in a full-screen list with search. `--json` gives JSON for scripts.

![Password spraying and other findings in the console](https://raw.githubusercontent.com/EvotecIT/EventViewerX/master/Docs/Images/detections.png)

The accounts, computers and addresses in the pictures are invented.

For PowerShell, install
[PSEventViewer](https://www.powershellgallery.com/packages/PSEventViewer), and for .NET use
[EventViewerX](https://www.nuget.org/packages/EventViewerX).

[Website](https://testimox.com/eventviewerx/) · [Documentation](https://github.com/EvotecIT/EventViewerX#documentation) · [Changelog](https://github.com/EvotecIT/EventViewerX/blob/master/CHANGELOG.md) · [Source and issues](https://github.com/EvotecIT/EventViewerX)

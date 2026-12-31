# EventViewerX

Read, filter, watch, export and write Windows event logs from .NET, with typed records instead of event IDs and XML.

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

- More than 160 built-in event types: sign-ins, lockouts, group and policy changes, Kerberos, certificates, crashes, updates,
  Entra Connect and more. You can define your own.
- Live logs, remote computers, Windows Event Forwarding collectors and saved `.evtx` files with the same query.
- Filters run inside Windows. You choose how much of each event to read, from system fields only to the full message.
- Watch new events, continue from a checkpoint, and export CSV, JSON lines, XML or `.evtx` directly to disk.
- Write to classic logs and to providers with typed fields, and create your own providers.
- 63 built-in detection rules with correlation, mapped to MITRE ATT&CK.
- .NET 10 with trimming and Native AOT, and .NET Framework 4.7.2.
- On .NET 10 the only other package is DnsClientX, from the same team.

Any log and any filter work too:

```csharp
var file = new EventLogFileQuery(@"C:\Logs\Security.evtx") {
    Oldest = true,
    ReadMode = EventReadMode.StructuredData
};

foreach (EventObject item in EventLogEngine.ReadFile(file)) {
    Console.WriteLine($"{item.RecordId}: {item.Id} {item.ProviderName}");
}
```

## The other packages

| Package | What it adds |
| --- | --- |
| [EventViewerX](https://www.nuget.org/packages/EventViewerX) | Reading, filtering, typed events, watching, exporting, writing, administration and detection rules |
| [EventViewerX.Reporting](https://www.nuget.org/packages/EventViewerX.Reporting) | HTML, Excel, CSV and email reports |
| [EventViewerX.Detection](https://www.nuget.org/packages/EventViewerX.Detection) | Sigma rules |
| [EventViewerX.Evtx](https://www.nuget.org/packages/EventViewerX.Evtx) | `.evtx` files on Linux, macOS and Windows |
| [EventViewerX.Storage](https://www.nuget.org/packages/EventViewerX.Storage) | Local event history in SQLite |

For PowerShell, install [PSEventViewer](https://www.powershellgallery.com/packages/PSEventViewer).

[Website](https://testimox.com/eventviewerx/) · [.NET guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/EventViewerX-Guide.md) · [Feature guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Feature-Guide.md) ·
[Changelog](https://github.com/EvotecIT/EventViewerX/blob/master/CHANGELOG.md) · [Source and issues](https://github.com/EvotecIT/EventViewerX)

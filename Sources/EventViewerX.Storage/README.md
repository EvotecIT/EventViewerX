# EventViewerX.Storage

Keeps a local history of Windows events in one SQLite file. Use it for trends, for periods longer than the event log
keeps, and for collecting on a schedule.

```csharp
using EventViewerX;
using EventViewerX.Reporting;
using EventViewerX.Storage;

var query = new EventTypeQuery(new[] { EventType.ADUserLockouts }) { TimePeriod = TimePeriod.Last24Hours };
var events = new List<object>();
await foreach (EventTypeRecord item in EventTypeEngine.ReadAsync(query)) {
    events.Add(item);
}

var store = new EventStore("events.db");
await store.WriteAsync(EventReportEngine.Create(events));

EventReport history = await store.ReadReportAsync(new EventStoreQuery());
Console.WriteLine($"{history.Rows.Count} events kept");
```

- Reading the same events twice doesn't store them twice.
- Checkpoints continue where the last collection stopped.
- Retention, backup, restore and an integrity check are included.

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

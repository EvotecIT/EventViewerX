# EventViewerX.Evtx

Reads Windows `.evtx` files on Linux, macOS and Windows. It parses the file itself, so it needs neither the Windows event
log service nor another program, and it adds no third-party packages.

```csharp
using EventViewerX;
using EventViewerX.Evtx;

var file = new EventLogFileQuery("Security.evtx") {
    Oldest = true,
    ReadMode = EventReadMode.StructuredData,
    SavedEventReader = new EvtxSavedEventReader(),
    SavedEventDiagnosticHandler = problem => Console.Error.WriteLine($"{problem.Code}: {problem.Message}")
};

foreach (EventObject item in EventLogEngine.ReadFile(file)) {
    Console.WriteLine($"{item.TimeCreated:u} {item.Id} {item.ProviderName}");
}
```

- Damaged files: it reads what is left and reports every header, chunk or record that it had to skip.
- The events work with EventViewerX filters, typed events, detections, reports and storage.
- Messages need the texts of the Windows event providers. Save them once on Windows with `Export-EVXProviderMessage` or `evx provider messages`, and set the file as `MessageFile` on the query. Without it, events have all their data and no message.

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

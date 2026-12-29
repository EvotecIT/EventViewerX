# EventViewerX.Reporting

Turns Windows events into reports that people read. The HTML report is one file that starts with what needs attention,
groups repeated events into problems, and says what to do next. The same result can become an Excel workbook, CSV files
or an email.

![HTML report that starts with the problems that need attention and what to do next](https://raw.githubusercontent.com/EvotecIT/EventViewerX/master/Docs/Images/html-report.png)

```csharp
using EventViewerX;
using EventViewerX.Reporting;

var query = new EventTypeQuery(new[] { EventType.ADUserLogonFailed, EventType.ADUserLockouts }) {
    MachineNames = new string?[] { "DC01" },
    TimePeriod = TimePeriod.Last24Hours
};

var events = new List<object>();
await foreach (EventTypeRecord item in EventTypeEngine.ReadAsync(query)) {
    events.Add(item);
}

EventReport report = EventReportEngine.Create(events, "Sign-in problems");
EventReportHtmlRenderer.Save(report, "SignIns.html");
EventReportExcelRenderer.Save(report, "SignIns.xlsx");
```

Each problem says why it matters and what to do, with the evidence below:

![A problem in the report with the likely cause, the next steps and the evidence](https://raw.githubusercontent.com/EvotecIT/EventViewerX/master/Docs/Images/html-problem.png)

The accounts, computers and addresses in the pictures are invented.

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

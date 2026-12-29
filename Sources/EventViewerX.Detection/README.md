# EventViewerX.Detection

Runs [Sigma](https://sigmahq.io) rules against Windows events. Rules are compiled into the same engine as the built-in
EventViewerX detections, so thresholds, sequences and evidence work the same way.

```csharp
using EventViewerX;
using EventViewerX.Sigma;

SigmaCompilationResult sigma = SigmaRuleCompiler.Load("SuspiciousLogon.yml");
foreach (SigmaDiagnostic problem in sigma.Diagnostics) {
    Console.WriteLine(problem.Message);
}

EventDetectionPlan plan = EventDetectionPlan.Compile(sigma.Rules);
var log = new EventLogFileQuery("Security.evtx") { Oldest = true, ReadMode = EventReadMode.Full };
foreach (EventDetectionFinding finding in EventDetectionEngine.Stream(EventLogEngine.ReadFile(log), plan)) {
    Console.WriteLine($"{finding.Severity} {finding.Title}");
}
```

Parts of a rule that aren't supported are reported and never ignored silently. See
[what is supported](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Sigma-Compatibility.md).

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

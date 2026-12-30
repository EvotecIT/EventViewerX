# Performance

These measurements answer four practical questions: how query cost scales,
what a remote query costs in one lab, how quickly a new process starts, and how
much each report format adds. They are not a universal ranking. Event log
contents, provider message rendering, filters, storage, network latency, and
machine state can change the result.

The [PowerForge event-query suite](../Benchmarks/EventLogParsing/README.md) runs at
least three rotated iterations and validates event count, identity, and order
before it updates a published table. Comparison cells show elapsed time and a
ratio to the row's `1.00x` reference; lower is faster. `Skipped` means that a
lane was deliberately not measured, not that it failed.

The current scale and report measurements use a 225,513,472-byte Security EVTX
containing 201,672 readable events on a 32-logical-processor Windows host with
.NET SDK 10.0.400 and PowerShell 7.6.4. The cold-start case uses the committed
184-event smoke fixture and reads one event so it measures process and module
startup rather than large-log throughput. Results describe those fixtures and
that host.

### Query throughput

The scale matrix reads fixed 1,000, 10,000, and 100,000-event windows. It
compares equivalent public jobs, although the returned object schemas are not
byte-identical. EventViewerX was fastest in every measured row. The largest
gain appears in `Metadata`; formatted messages and full materialization narrow
the gap because Windows provider work becomes a larger part of the total cost.

<!-- event-log-scale-benchmark:start -->
| Scenario | Host | Operation | PSEventViewer | DotNet | EventViewerX | GetWinEvent | Result |
| --- | --- | --- | ---: | ---: | ---: | ---: | --- |
| Large-Scale-1000-Full | Core-7.6.4 | Scan | 1.00x (669ms) | 0.88x (590ms) | 0.39x (261ms) | 1.70x (1.14s) | Fastest: EventViewerX |
| Large-Scale-1000-Metadata | Core-7.6.4 | Scan | 1.00x (498ms) | 0.23x (116ms) | 0.22x (109ms) | 1.59x (794ms) | Fastest: EventViewerX |
| Large-Scale-1000-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (680ms) | 0.90x (613ms) | 0.37x (252ms) | 1.68x (1.14s) | Fastest: EventViewerX |
| Large-Scale-10000-Full | Core-7.6.4 | Scan | 1.00x (2.49s) | 1.88x (4.69s) | 0.63x (1.56s) | 2.26x (5.63s) | Fastest: EventViewerX |
| Large-Scale-10000-Metadata | Core-7.6.4 | Scan | 1.00x (616ms) | 0.35x (218ms) | 0.30x (183ms) | 4.50x (2.77s) | Fastest: EventViewerX |
| Large-Scale-10000-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (2.46s) | 1.95x (4.79s) | 0.60x (1.49s) | 2.33x (5.72s) | Fastest: EventViewerX |
| Large-Scale-100000-Full | Core-7.6.4 | Scan | 1.00x (14.63s) | 2.97x (43.40s) | 0.75x (10.92s) | 3.32x (48.59s) | Fastest: EventViewerX |
| Large-Scale-100000-Metadata | Core-7.6.4 | Scan | 1.00x (1.80s) | 0.61x (1.09s) | 0.48x (859ms) | 10.85x (19.49s) | Fastest: EventViewerX |
| Large-Scale-100000-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (14.44s) | 3.00x (43.27s) | 0.73x (10.56s) | 3.37x (48.65s) | Fastest: EventViewerX |
<!-- event-log-scale-benchmark:end -->

### Query options

Each row reads the same 5,000 events of a local System log with `Get-EVXEvent`
and changes one option. The time is the median of seven rounds in rotated order
with PowerShell 7.6.4. A second run gave the same picture, so read differences
below about 10% as noise.

| Option | Events | Time | Events per second | Compared with the default |
| --- | ---: | ---: | ---: | ---: |
| Default (message, without fields) | 5,000 | 220 ms | 22,701 | 1.00x |
| ReadMode Metadata | 5,000 | 69 ms | 72,378 | 0.31x |
| ReadMode RawXml | 5,000 | 92 ms | 54,085 | 0.42x |
| ReadMode StructuredData | 5,000 | 106 ms | 47,340 | 0.48x |
| ReadMode Message | 5,000 | 220 ms | 22,766 | 1.00x |
| ReadMode Full | 5,000 | 250 ms | 20,010 | 1.13x |
| MessageCulture not installed, with fallback | 5,000 | 281 ms | 17,823 | 1.27x |
| DisableParallel | 5,000 | 424 ms | 11,792 | 1.93x |
| Oldest | 5,000 | 219 ms | 22,780 | 1.00x |
| IncludeBookmark | 5,000 | 230 ms | 21,735 | 1.04x |
| EventId, most frequent event | 1,018 | 66 ms | 15,494 | 1.47x |
| MessageRegex that matches every message | 5,000 | 216 ms | 23,121 | 0.98x |

- Leaving out the message saves the most time. Use `-ReadMode Metadata` for
  counts and times, and `StructuredData` when you need the fields. The default
  reads the message but not the fields; `Full` reads both.
- Asking for a language that isn't installed costs about 30% here, because each
  message is looked up twice. Only English was installed on this computer, so the
  cost of choosing between two installed languages isn't measured.
- `-DisableParallel` takes about twice as long. It needs the same processor time
  in total but uses fewer cores at once.
- The `EventId` row reads only the 1,018 matching events. The query takes less
  time in total but more for each event, so don't compare its last column with
  the other rows.

[Invoke-QueryOptionBenchmark.ps1](../Benchmarks/EventLogParsing/Invoke-QueryOptionBenchmark.ps1)
measures the same options on your own log, or on a remote computer with
`-MachineName`.

### Remote queries

Remote measurements include connection, session, and network cost. The suite
pins one record boundary and requires every engine to return the same ordered
records. These AD0 results describe one lab at one point in time; use the local
scale table for reproducible throughput comparisons.

<!-- event-log-remote-benchmark:start -->
| Scenario | Variables | Host | Operation | PSEventViewer | EventViewerX | GetWinEvent | Result |
| --- | --- | --- | --- | ---: | ---: | ---: | --- |
| Remote-AD0-Security-Latest-100-Metadata | EventCount=100, LogName=Security, MachineName=AD0 | Core-7.6.4 | Query | 1.00x (69ms) | 0.70x (48ms) | 7.89x (546ms) | Fastest: EventViewerX |
| Remote-AD0-Security-Latest-1000-Metadata | EventCount=1000, LogName=Security, MachineName=AD0 | Core-7.6.4 | Query | 1.00x (377ms) | 0.93x (350ms) | 19.42x (7.32s) | Fastest: EventViewerX |
<!-- event-log-remote-benchmark:end -->

### Process startup

Cold-start measurements launch a fresh process for every sample. They answer
the Task Scheduler and event-triggered automation question separately from
steady-state scan throughput. In this run, both CLI forms started in about
115ms; the PowerShell command paths took about 590ms. The table is from
version 5.0. Since 5.1 the module also loads its table and console views, so a
new PowerShell process that reads only a few events is faster with
`Get-WinEvent`. Use `evx` when each run starts a new process.

<!-- event-log-cold-start-benchmark:start -->
| Scenario | Host | Operation | EventViewerXCli | EventViewerXCliPortable | GetWinEvent | PSEventViewer | Result |
| --- | --- | --- | ---: | ---: | ---: | ---: | --- |
| Smoke-Command-Cold-StructuredDataAndMessage | Core-7.6.4 | Scan | 1.00x (115ms) | 1.01x (116ms) | 5.15x (590ms) | 5.14x (590ms) | Fastest: EventViewerXCli, EventViewerXCliPortable (tie) |
<!-- event-log-cold-start-benchmark:end -->

### Report generation

Reporting measurements include the typed query and the requested renderer.
`All` creates the interactive HTML report, Excel workbook, and compact email
body in one operation. On the measured 1,000-event window, HTML and email each
completed in under 0.7s. At this size the Excel workbook takes about as long to
write as the HTML report; with 10,000 events or more it takes longer. Request
only the formats you need.

<!-- event-log-reporting-benchmark:start -->
| Scenario | Host | Operation | EventViewerXReport |
| --- | --- | --- | ---: |
| Typed-Report-Email | Core-7.6.4 | Scan | 510ms |
| Typed-Report-Html | Core-7.6.4 | Scan | 689ms |
<!-- event-log-reporting-benchmark:end -->

The benchmark guide keeps the byte-identical export results, different-schema
native export comparisons, commands, and full provenance. Those details are
useful when changing the engine or exporter, but they are not presented here
as general EventViewerX performance claims. The
independent [local history suite](../Benchmarks/EventStore/README.md) covers
transactional ingestion, indexed queries, summaries, and typed CSV generation.

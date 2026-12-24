# EVTX portability fidelity gate

This executable compares `EventViewerX.Evtx` with the Windows Eventing API for
the same saved EVTX file. On Linux and macOS it exercises only the portable
path. It reports record count, throughput, processor time, allocations, parser diagnostics,
and identity parity for event ID, record ID, provider, channel, computer, and
timestamp.

```powershell
dotnet run --project .\Benchmarks\EvtxFidelity\EventViewerX.EvtxFidelity.csproj -- C:\Fixtures\Security.evtx 0 C:\Tools\evtx_dump.exe
```

For a repeatable regression gate, select the materialization contract, run
multiple iterations, and set explicit budgets. The command exits with code 5
when a configured throughput or allocation budget fails; identity loss keeps
its existing non-zero failure codes.

```powershell
dotnet run --project .\Benchmarks\EvtxFidelity\EventViewerX.EvtxFidelity.csproj `
    --configuration Release -- `
    C:\Fixtures\Security.evtx 10000 `
    --read-mode StructuredData `
    --warmup 1 `
    --iterations 3 `
    --minimum-identity-ratio 1 `
    --minimum-exact-timestamp-ratio 1 `
    --min-events-per-second 15000 `
    --max-bytes-per-event 100000 `
    --output .\Ignore\Benchmarks\EvtxFidelity\structured-data.json
```

The JSON records fixture SHA-256, runtime and architecture, the reader's assembly
version, the resolved external-parser path and SHA-256 checked around each invocation, every
measured iteration, medians, fidelity minima, diagnostics, and the evaluated
budget. Diagnostics are collected in a separate unmeasured pass after the timed
iterations, so every timed iteration performs equivalent work and `--warmup 0`
still measures cold parser startup. The gate rejects results when the fixture or
external parser changed or any requested Windows reference iteration is missing.
`Metadata`, `Message`, `StructuredData`, `RawXml`,
`StructuredDataAndMessage`, and `Full` can be measured independently; do not
compare unlike read modes as if they were equivalent work.
Use `--xpath '*[System[EventRecordID=4108]]'` to measure an exact saved-record
selection. The same XPath is applied to the Windows reference reader. Exact
event ID and record ID selectors can reject nonmatching records using identity
fields before rendering the record as XML. Comparisons of elements and attributes, such as
level, provider, time and event data, are evaluated on the rendered fields. Other XPath
expressions still need an XML document for each record.
Use `--parallelism` to set how many chunks the portable reader may read at once.
The `--output` path must name a new file. Existing files are never overwritten,
which protects forensic fixtures and their filesystem aliases.

The gate fails when the portable reader returns no records, a configured
command reader returns no records, or Windows comparison finds identity loss,
missing records, or extra records. Provider
message text is intentionally excluded because non-Windows systems normally
do not have the originating provider message DLLs. An explicitly configured
exact-timestamp gate exits with code 6 when no Windows reference result is
available; it never reports an unmeasured fidelity requirement as passing.

The command-backed adapter is compared with a one-microsecond timestamp
tolerance and reports exact timestamp parity separately. Set
`--minimum-exact-timestamp-ratio 1` when validating a parser build intended for
lossless use. Released `evtx_dump` 0.12.2 renders FILETIME values with six
fractional digits, so it does not expose the final 100-nanosecond digit until
that upstream renderer is corrected.

## Current evidence

### Compared with the `evtx` package

The reader replaced the `evtx` 1.5.2 package. Each cell shows the package first and
the first version of the reader second. The next section measures the current one.
Times are the median of five complete reads after one
warmup, on Windows x64 with .NET 10.0.16, .NET 8.0 and .NET Framework 4.8.1 (net472
build). `EvtxSavedEventReader` was called directly, oldest first, without a
diagnostic handler.

| File | Records | .NET 10 | .NET 8 | .NET Framework 4.7.2 | Allocated, .NET 10 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Security logons, 43 MB, synthetic | 40,000 | 6,727 → 251 ms | 5,948 → 285 ms | 6,740 → 529 ms | 39,829 → 305 MB |
| Rendered forwarded events, 31 MB, synthetic | 10,000 | 182 → 102 ms | 243 → 137 ms | 209 → 185 ms | 443 → 221 MB |
| Application log, 20 MB | 9,504 | 621 → 117 ms | 883 → 110 ms | 1,162 → 101 ms | 2,902 → 84 MB |
| 141 files of up to 1.2 MB | 145,748 | 10,500 → 825 ms | 8,959 → 745 ms | 13,289 → 1,365 ms | 42,845 → 594 MB |
| Security logons with damaged chunks and records | 34,070 | 3,822 → 334 ms | 4,868 → 247 ms | 6,696 → 541 ms | 33,936 → 265 MB |
| Application log, one record ID | 1 | 337 → 17 ms | 493 → 11 ms | 808 → 17 ms | 2,430 → 15 MB |
| Application log, filter by level | 6,474 | 710 → 286 ms | 566 → 156 ms | 1,029 → 211 ms | 3,066 → 424 MB |

The package skipped 2,427 records of the 141 files. On the damaged file it returned
one record more: a record cut off by the end of the file, completed with bytes left
over from another chunk. The reader skips and reports it. On .NET Framework
the package could not load ServiceStack.Text without an assembly resolver, which the
measurement added.

### Compared with Windows

Every record matched Windows on identity and exact timestamp. `--create-sign-ins`
writes a synthetic Security log when the file does not exist, so the comparison
needs no real event log:

```powershell
dotnet run --project .\Benchmarks\EvtxFidelity\EventViewerX.EvtxFidelity.csproj `
    --configuration Release -- `
    .\Ignore\Benchmarks\EvtxFidelity\sign-ins.evtx --create-sign-ins 40000 `
    --warmup 1 --iterations 5 --parallelism 1 `
    --minimum-identity-ratio 1 --minimum-exact-timestamp-ratio 1
```

`--parallelism 1` reads on one thread. Without the option the reader uses up to four.

The next table reads each event with `EventLogEngine.ReadFile` and drops it, as an
export does. Times are the median of five `StructuredData` passes after a warmup of
at least 1.5 seconds. "Before" is the reader that replaced the `evtx` package.

| File | Runtime | Windows | Before | One thread | Up to four threads |
| --- | --- | ---: | ---: | ---: | ---: |
| Sign-ins, 24.5 MB, 40,000 records, synthetic | .NET 10 | 1,470 ms | 1,123 ms | 227 ms | 125 ms |
| | .NET 8 | 1,327 ms | 1,536 ms | 228 ms | 107 ms |
| | .NET Framework 4.7.2 | 1,416 ms | 3,276 ms | 666 ms | 250 ms |
| System log, 20 MB, 32,444 records | .NET 10 | 695 ms | 511 ms | 171 ms | 90 ms |
| | .NET 8 | 734 ms | 549 ms | 165 ms | 111 ms |
| | .NET Framework 4.7.2 | 754 ms | 1,483 ms | 350 ms | 119 ms |

Processor time, allocations and peak memory of the same runs on .NET 10:

| File | Measure | Windows | Before | One thread | Up to four threads |
| --- | --- | ---: | ---: | ---: | ---: |
| Sign-ins | Processor time | 969 ms | 812 ms | 219 ms | 453 ms |
| | Allocated | 251 MB | 995 MB | 208 MB | 208 MB |
| | Peak working set | 84 MB | 102 MB | 93 MB | 103 MB |
| System log | Processor time | 453 ms | 484 ms | 172 ms | 328 ms |
| | Allocated | 114 MB | 615 MB | 115 MB | 116 MB |
| | Peak working set | 84 MB | 103 MB | 93 MB | 94 MB |

Other ways to read the sign-ins on .NET 10:

| Read | Windows | Before | One thread | Up to four threads |
| --- | ---: | ---: | ---: | ---: |
| `Metadata` mode | 733 ms | 557 ms | 217 ms | 88 ms |
| `Data` used on every event | 1,955 ms | 1,241 ms | 642 ms | 536 ms |
| Event ID and level, 32,000 match | 1,356 ms | 2,874 ms | 250 ms | 142 ms |
| Time range, none match | 66 ms | 2,652 ms | 167 ms | 45 ms |
| One record ID | 61 ms | 79 ms | 37 ms | 23 ms |

- The machine was busy during these runs. Compare the columns of a row, not the
  absolute times.
- Windows applies filters in the Event Log service. That processor time is not part
  of these numbers. When a filter rejects almost everything, Windows is faster than
  one thread of the portable reader.
- The first read in a new process also compiles the reader. Selecting one record ID
  took 183 ms then, and Windows took 103 ms. Reading all sign-ins took 447 ms and 1,521 ms.
- More threads help less when every event is used or kept, because the caller does
  that work on one thread. This benchmark program keeps all events in memory. It read the
  sign-ins in 1,196 ms on one thread, 1,063 ms on four and 3,213 ms with Windows.
- The small fixtures, `Active Directory Web Services.evtx` (2,831 records) and
  `NamedFilterExamples.evtx` (184 records), took 4.9 ms and 2.0 ms. Windows took
  48.6 ms and 6.8 ms.

The portability tests compare every element, attribute, and value of the retained
fixtures with the XML that Windows returns. They also cover damaged headers,
chunks, records, and templates, and the depth and size limits. Linux runs the
same suite without the Windows comparison.

The reader and Windows differ in these cases:

- Damaged and truncated files are read as far as possible. Windows rejects them.
  Files recognized as rendered forwarded events (`EVXEVTX005`) stop with an
  `InvalidDataException` at a damaged record or damaged chunk offsets. A chunk
  with an invalid signature is skipped and reported as `EVXEVTX003` in every file.
- Records come in the order they are stored. In a log that has wrapped, Windows
  returns them in record order.
- Carriage returns, and tabs and line feeds in attributes, are escaped in raw XML
  so that they survive parsing.
- Text that XML cannot represent, such as a control character, stops the read
  with `EVXEVTX201`. Windows replaces or cuts it.
- A record above 4 million characters of XML, or a 64 KB chunk above 32 million,
  stops the read with `EVXEVTX201`. This limits what a crafted file can cost.
- A timestamp outside the supported date range is written as its hexadecimal value.

A small fixture truncated by 100 bytes keeps all seven complete records and
emits `EVXEVTX002`. This shows that recovery works, not that every truncated
file is lossless.

The external `evtx_dump` adapter has its own measurements below.

On a fresh 21.0 MB Security snapshot, a five-iteration 1,000-record comparison
measured the final bounded compact-XML command adapter at approximately 8,308
events/second and 49.6 KB allocated/event. The Windows
Eventing API measured approximately 50,320 events/second and 4.2 KB/event.
Both paths preserved every compared event identity. Released
`evtx_dump` 0.12.2 retained one-microsecond timestamp parity but only 10.6
percent exact timestamp parity because its renderer emits six fractional
digits.

A local proof build changing that renderer from six FILETIME digits to seven
passed the exact-fidelity gate on all 5,000 comparisons across five measured
iterations. Its final bounded-reader median was approximately 8,308
events/second and 49.6 KB/event. The proof binary is not a product dependency
or release; production
adoption remains gated on an upstream correction or an owned native package
with the same fidelity evidence.

`python-evtx` 0.8.1 supplied the second independent recovery comparison. It
rendered 7 of 7 clean records, 270 of 270 sparse/bad-chunk records, and all
62,031 large records. Full XML rendering of the large file took 165.9 seconds
(about 374 events/second). It enumerated 653 archive records but rendered none
to XML on that fixture, and returned zero records for the truncated sample.
Record enumeration is therefore reported separately from usable event
projection.

The engines recover different amounts of a damaged file. `EvtxSavedEventReader`
keeps all seven records of the 100-byte-truncated sample; both independent
parsers returned zero. On the sparse/bad-chunk fixture, the command adapter
retained 269 valid records, rejected one timestamp-less placeholder and emitted
`EVXEVTX304`, while preserving the valid stream.

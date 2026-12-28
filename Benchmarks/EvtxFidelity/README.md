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
Use `--parallelism` to set how many chunks the portable reader may read at once, and
`--order newest` to read the newest events first. The default is `oldest`.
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

The next table reads each event with `EventLogEngine.ReadFile` in `StructuredData`
mode on .NET 10 and drops it, as an export does. It shows medians of seven passes
after a warmup. "Before" is the reader that replaced the `evtx` package.

| File | Measure | Before | One thread | Up to four threads |
| --- | --- | ---: | ---: | ---: |
| Sign-ins, 24.5 MB, 40,000 records, synthetic | Processor time | 891 ms | 266 ms | 312 ms |
| | Allocated | 994 MB | 208 MB | 208 MB |
| | Peak working set | 104 MB | 93 MB | 99 MB |
| System log, 20 MB, 32,746 records | Processor time | 469 ms | 156 ms | 266 ms |
| | Allocated | 620 MB | 116 MB | 117 MB |
| | Peak working set | 104 MB | 94 MB | 95 MB |

- The machine was busy during these runs, so the table has no elapsed times and no
  speed comparison with Windows. Measure those on an idle machine.
- Processor time covers the reading process only. The Event Log service does part of
  the work for Windows reads, so the two are not comparable.
- These numbers include creating an `EventObject` for each event. Calling
  `EvtxSavedEventReader.Read` directly leaves that out and takes less time, so don't
  compare the two kinds of measurement.
- Windows applies filters in the Event Log service. When a filter rejects almost
  everything, Windows can be faster.
- The first read in a new process also compiles the reader.
- More threads help less when every event is used or kept, because the caller and the
  garbage collector then do much of the work.

### Newest events first

Newest first is the default order of a query. The reader now starts with the last chunk.
Before, it read the whole file forward and kept the events until the end. Both versions
ran in turn in separate processes, on .NET 10 and a busy machine, so the table has no
elapsed times. Values are medians, except for 10 events: these reads are shorter than the
clock that measures processor time, so they show the mean of at least 12 reads. The
events, their fields and their order were compared and are identical.

| Read | Measure | Before | After |
| --- | --- | ---: | ---: |
| Sign-ins, all events, one thread | Processor time | 422 ms | 219 ms |
| | Peak working set | 274 MB | 93 MB |
| System log, 20 MB, 31,937 records, one thread | Processor time | 391 ms | 203 ms |
| | Peak working set | 212 MB | 90 MB |
| Sign-ins, all events, up to four threads | Processor cycles | 3,341 million | 1,751 million |
| | Peak working set | 266 MB | 100 MB |
| Sign-ins, newest 10 events | Processor time | 383 ms | 4 ms |
| | Allocated | 195 MB | 0.5 MB |
| System log, newest 10 events | Processor time | 652 ms | 1 ms |
| | Allocated | 109 MB | 0.2 MB |
| Sign-ins, exported as XML, one thread | Processor time | 781 ms | 234 ms |
| | Allocated | 215 MB | 20 MB |
| | Peak working set | 275 MB | 64 MB |

Reads of all events allocate as much as before, because each event is still created.
Reading oldest first is unchanged.

### Compared with other tools

These programs read the same synthetic sign-ins (24.5 MB, 40,000 events). The machine
was busy, so the tables show processor time and memory, not elapsed time. Each value is
the median of at least five runs after a warmup and includes starting the process.

Writing every event as XML to a file:

| Program | Threads | Processor time | Peak memory | Output |
| --- | --- | ---: | ---: | ---: |
| `evtx_dump` 0.17.0 | one | 94 ms | 8 MB | 72.4 MB |
| | automatic | 203 ms | 61 MB | 72.4 MB |
| EventViewerX, Native AOT | one | 297 ms | 26 MB | 71.1 MB |
| | automatic | 344 ms | 29 MB | 71.1 MB |
| EventViewerX, .NET 10 | one | 844 ms | 46 MB | 71.1 MB |
| | automatic | 1,109 ms | 49 MB | 71.1 MB |

`evtx_dump` still needs far less processor time and memory. The XML of all events is the
same, apart from the XML declaration that `evtx_dump` writes before each one.

`EventLogExporter.ExportFile` with an `EvtxSavedEventReader` writes the XML directly. Reading an `EventObject` for each event and writing its XML
took 469 ms and 59 MB with Native AOT and 1,156 ms and 81 MB with .NET 10, on one thread.

- **Fixed text:** since these runs, the text that every event of a template shares is copied
  in one piece. On the same file, with both versions measured in turn on a busy machine, the
  median of seven runs fell from 1,039 to 668 million processor cycles with Native AOT and from
  3,118 to 2,878 million with .NET 10, where compiling takes most of the time. The XML files are identical.
- **Start-up:** starting the process takes 16 ms with Native AOT and 31 ms with .NET 10.
- **Compiling:** .NET compiles the reader in every new process. Later exports in the same
  process take about 150 ms, not counting the output file. A program that runs one short
  export can set `<TieredPGO>false</TieredPGO>`, which reduced 859 ms to 531 ms. Setting
  `<TieredCompilation>false</TieredCompilation>` instead halved the processor cycles of a
  single export. It suits only programs that run one long job, because start-up gets slower.
- **Native build options:** `<IlcInstructionSet>x86-64-v3</IlcInstructionSet>` with
  `<OptimizationPreference>Speed</OptimizationPreference>` needed a quarter fewer cycles.
  The program then needs a processor with AVX2.

Every chunk of a file stores the templates it uses again. The reader now keeps them, and
`ExportFile` computes the SHA-256 of the output while it writes. Both versions ran in turn
on a busy machine, one export per process on one thread, with the median of nine runs. The
XML files are identical:

| Export as XML, one thread | Measure | Before | After |
| --- | --- | ---: | ---: |
| Sign-ins, Native AOT | Processor time | 203 ms | 188 ms |
| | Processor cycles | 822 million | 758 million |
| | Peak memory | 33 MB | 18 MB |
| Sign-ins, .NET 10 | Processor time | 734 ms | 578 ms |
| | Peak memory | 56 MB | 39 MB |
| System log, 20 MB, 31,937 records, Native AOT | Processor time | 141 ms | 125 ms |
| | Processor cycles | 658 million | 545 million |
| | Peak memory | 39 MB | 23 MB |
| System log, .NET 10 | Processor time | 609 ms | 453 ms |
| | Peak memory | 61 MB | 43 MB |

Without the SHA-256 (`computeSha256: false`), which `evtx_dump` does not compute, Native AOT
needs 141 ms for the sign-ins. `evtx_dump` was not measured again, so don't compare these
values with the first table. The text is still built as UTF-16 and converted at the end. The
conversion takes about 5% of the cycles of an export, so writing UTF-8 directly would gain little.

Finding events with three Sigma rules that all three programs accept (event ID, a list
of names, a prefix with an exclusion). All three found the same 8,440 matches:

| Program | Processor time | Peak memory |
| --- | ---: | ---: |
| Chainsaw 2.18.3 | 3,438 ms | 40 MB |
| Hayabusa 4.5.2, without its channel filter | 3,781 ms | 131 MB |
| `evx detect --portable-evtx` | 4,547 ms | 213 MB |
| The same command before it dropped unused events | 9,734 ms | 566 MB |

`evx detect` checks each event while it reads and keeps only those that a rule can use.
Since these runs, rules also check an event before its XML and `Data` are created. On the
same file, with both versions measured in turn on a busy machine, the median of nine runs
went from 3,484 ms and 210 MB to 1,734 ms and 144 MB, with byte-identical findings. The
other programs were not measured again, so don't compare these values with the table.

`evx detect` still needs more memory than Chainsaw. Rules that combine events need them in
time order, so those events are kept until every file is read. The same applies to events
of a rule that failed, of typed sources, and with more candidate rules than the limit.
`--maximum-observations` limits how many events are evaluated. Traces and reports list every evaluated event, so they keep all of those.

Kept events now hold their XML as UTF-8 and drop their parsed fields after evaluation,
which lowered the same run from 136 MB to 117 MB.

Later changes were measured with 9,680 matches in the same kind of file (median of seven
runs, both versions in turn, findings byte-identical):

| `evx detect --portable-evtx` | Before | After |
| --- | ---: | ---: |
| Peak memory | 126 MB | 74 MB |
| Peak memory without any match | 76 MB | 57 MB |
| Processor time | 1,438 ms | 1,344 ms |

- **Matches:** findings are written one at a time. An event that only single-event rules use
  is released when they have decided, and just its identity, time and rules are kept. Rules
  that combine events still need the complete event. With one such rule the run went from
  128 MB to 86 MB. `--write-findings-store`, traces and reports keep the events as before.
- **Garbage collection:** .NET derives how much it allocates before it collects from the
  processor cache, 192 MB on the measured computer. `System.GC.Gen0MaxBudget` in
  `evx.runtimeconfig.json` now limits this to 6 MB, so the gain is smaller on a processor with
  a small cache. A program that uses the library can set the same value.

About 47 MB is needed to start and load the rules.

The portability tests compare every element, attribute, and value of the retained
fixtures with the XML that Windows returns. They also cover damaged headers,
chunks, records, and templates, and the depth and size limits. Linux runs the
same suite without the Windows comparison.

The reader and Windows differ in these cases:

- Damaged and truncated files are read as far as possible. Windows rejects them.
  Files recognized as rendered forwarded events (`EVXEVTX005`) stop with an
  `InvalidDataException` at a damaged record or damaged chunk offsets. A chunk
  with an invalid signature is skipped and reported as `EVXEVTX003` in every file.
- Records come in the order they are stored, or its reverse for newest first. In a log
  that has wrapped, Windows returns them in record order.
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

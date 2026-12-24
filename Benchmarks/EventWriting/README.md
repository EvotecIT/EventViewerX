# Event writing benchmark

Compares the ways to write Windows events from C#, PowerShell 7 and Windows
PowerShell 5.1. The script creates a classic log and a manifest provider with
random names, writes only to those, and removes both afterwards. It needs an
elevated PowerShell 7 session, and it refuses a sample unless every event is
read back with the expected values.

```powershell
.\Benchmarks\EventWriting\Invoke-EventWritingBenchmark.ps1 -IterationCount 7
```

Windows can keep the empty `.evtx` file of a removed classic log open until the
next restart. The script names the file when that happens.

## Results

Median time per event over seven runs on a virtual machine with Windows Server
2025 and an Intel Xeon Platinum 8573C. Reused and piped paths, and
`Write-EventLog`, wrote 2,000 events per run, the others 200. Opening the
writer is included. The C# paths ran the .NET 8 build of the library on the
.NET 10 runtime of PowerShell 7.6.

| Write path | .NET 10 | PowerShell 7 | PowerShell 5.1 |
| --- | ---: | ---: | ---: |
| Manifest, `ResolvedManifestEventWriter`, typed class | 1.9 µs | | |
| Manifest, `ResolvedManifestEventWriter`, dictionary | 2.0 µs | | |
| Manifest, `ManifestEventWriter` with a resolved definition | 4.8 µs | | |
| Manifest, piped to `Write-EVXEvent -Data` | | 4.7 µs | 10.2 µs |
| Manifest, one request or `Write-EVXEvent` call per event | 413 µs | 491 µs | 771 µs |
| Manifest, `New-WinEvent` | | 7,391 µs | 7,875 µs |
| Classic, .NET `EventLog`, one instance | 26.5 µs | | |
| Classic, `ClassicEventWriter` | 32.2 µs | | |
| Classic, piped to `Write-EVXEvent` | | 39.4 µs | 53.4 µs |
| Classic, .NET `EventLog`, new instance per event | 187 µs | | |
| Classic, one `ClassicEventLogManager.Write` or `Write-EVXEvent` call per event | 239 µs | 279 µs | 430 µs |
| Classic, `Write-EventLog` | | | 418 µs |

`ClassicEventWriter` takes about 6 µs longer than a reused .NET `EventLog`. That
is the check that the source still exists: Windows itself keeps accepting
events for a removed source.

Typed classes and dictionaries cost the same, so choose by convenience.

Runs of 50,000 and 250,000 events without a pause, three each, recorded every
event through both `ResolvedManifestEventWriter` and `ClassicEventWriter`.

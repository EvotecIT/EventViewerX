# EventViewerX

C# Windows event log library: querying live, remote and offline (`.evtx`) logs,
typed event definitions, detection packs and Sigma import, event storage,
investigations and reports. Ships with the `PSEventViewer` PowerShell module
(`*-EVX*` cmdlets) and the `evx` CLI.

## Layout

- `Sources/EventViewerX.sln`: all projects live under `Sources/`.
  - `EventViewerX/`: the core library (`Definitions/`, `Detection/`, `Catalog/`, ...).
  - `EventViewerX.Detection/`, `EventViewerX.Evtx/`, `EventViewerX.Storage/`,
    `EventViewerX.Reporting/`: add-on packages.
  - `PSEventViewer/`: binary cmdlets (`Cmdlet<Verb>EVX<Noun>.cs`).
  - `EventViewerX.Presentation/`: console views shared by the module and the CLI. Not a package.
  - `EventViewerX.Cli/`: the CLI. `EventViewerX.SigmaAudit/`: Sigma rule audit tool.
  - Tests: `EventViewerX.Tests/` (Windows), `EventViewerX.Portability.Tests/`
    (cross-platform), `EventViewerX.AotSmoke/`.
- `Module/`: everything of the PowerShell module except the compiled cmdlets: manifest, `.psm1`, `en-US/` help,
  `Docs/` cmdlet reference, `Examples/`, and Pester tests in `Tests/`, started by `PSEventViewer.Tests.ps1`.
- `Tests/`: sample logs and fixtures that the C# and Pester tests share.
- `Build/`: PowerForge build and release scripts and their JSON configs
  (`module.json`, `project.build.json`, `release.json`, `release-validation*.json`).
- `Docs/`: guides. `Benchmarks/`: benchmark fixtures.

## Build and test

```powershell
dotnet build Sources/EventViewerX.sln -c Debug
dotnet test Sources/EventViewerX.sln -c Debug --no-build
dotnet test Sources/EventViewerX.Portability.Tests/EventViewerX.Portability.Tests.csproj
./Module/PSEventViewer.Tests.ps1                      # Pester; loads Sources/PSEventViewer/bin/Debug
./Build/Build-All.ps1 -RunMode Plan                   # preview module, packages and CLI release
./Build/Build-Module.ps1 -RunMode Build               # module and NuGet packages
./Build/Build-Cli.ps1 -RunMode Build -Runtimes win-x64
./Build/Test-ReleaseConfiguration.ps1; ./Build/Test-ReleasePlans.ps1   # after changing Build/*.json
```

- Targets: libraries `net472;net10.0`; cmdlets `net472;net10.0`; tests
  `net10.0-windows`; CLI and portability tests `net10.0`.
  SDK pinned in `global.json` (10.0.100).
- Missing XML docs (CS1591) are errors. CI also builds Release with
  `-warnaserror -p:NuGetAudit=true`.
- Release only: `./Build/Build-All.ps1 -RunMode Publish` signs and publishes the
  module, NuGet packages and CLI archives.

## Generated files

- `Module/Docs/` and `Module/en-US/PSEventViewer-help.xml` come from the cmdlet XML docs. Regenerate with
  `./Build/Build-Module.ps1 -RunMode Documentation`.
- Refresh `Module/PSEventViewer.psd1` with `./Build/Build-Module.ps1 -RunMode Manifest`
  rather than editing it.

## Conventions

- C#: braces on the same line. Most files use file-scoped namespaces; match the
  file you're editing.
- Cmdlets use the `EVX` noun prefix and XML docs for help.
- PowerShell: support Windows PowerShell 5.1 (64-bit only) and PowerShell 7,
  K&R/OTBS braces, full parameter names, no `+=` array building.
- Investigations keep collection evidence, detection state and derived results
  separate (see `Docs/Investigations.md`).
- Commit and PR titles use Conventional Commits with Gitmoji:
  `fix(rules): 🐛 Correct audited Windows rules and report output`.

## Gotchas

- Live tests (`[LiveFact]`) need `EVENTVIEWERX_RUN_LIVE_TESTS=true` and lab
  access to remote machines.
- `Category=Soak` tests are long-running durability tests.
- The module refuses to load in 32-bit Windows PowerShell.
- Most of the library needs Windows event log APIs; only
  `EventViewerX.Portability.Tests` runs on Linux (CI uses Ubuntu).

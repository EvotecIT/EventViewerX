# Development and release

The build wrappers delegate versioning, library packaging, module packaging,
signing, artifacts, NuGet, PowerShell Gallery, and GitHub release coordination
to PSPublishModule/PowerForge. EventViewerX and PSEventViewer use one version
source and are validated as packed artifacts. The package/module release is
independent from the standalone CLI archives.

Install or update PSPublishModule to the latest version before running the release wrappers.

```powershell
# Inspect the EventViewerX NuGet and PSEventViewer release without producing assets.
.\Build\Build-Module.ps1 -RunMode Plan

# Produce and validate those packages without publishing standalone CLI archives.
.\Build\Build-Module.ps1 -RunMode Build

# Resolve the configured version, publish the EventViewerX libraries to
# NuGet and PSEventViewer to PowerShell Gallery, then create a GitHub release
# with the signed packages, module archive, and generated release notes.
.\Build\Build-Module.ps1 -RunMode Publish

# Build the standalone CLI archives locally. This command does not upload them.
.\Build\Build-Cli.ps1 -RunMode Build

# Build only the two archive styles for a selected runtime.
.\Build\Build-Cli.ps1 -RunMode Build -Runtimes win-arm64

# Plan the complete package, module, CLI, and unified GitHub release.
.\Build\Build-All.ps1 -RunMode Plan
```

The native CLI archive workflow builds FrameworkDependent and PortableCompat
archives on Windows, Linux, and macOS, each on x64 and ARM64 hosts. It rejects
an OS or process architecture mismatch and checks the extracted executable's
version, help, event catalog, portable EVTX query, SQLite ingestion, stored
evidence, and integrity. Its retained JSON evidence includes the source revision
and archive SHA-256 hashes. These checks qualify built archives; public release
signing and publication use the release configuration separately.

Browse [the event query benchmark contract](../Benchmarks/EventLogParsing/README.md),
[the local history benchmark contract](../Benchmarks/EventStore/README.md),
[the event-type architecture](../Sources/EventViewerX/Rules/README-Rules-System.md),
the PowerShell [examples](../Module/Examples/), and the C#
[examples](../Sources/EventViewerX.Examples/) for deeper integrations.

# Project history

PSWinReporting began as an Active Directory event-reporting module. Its second
generation, PSWinReportingV2, broadened that work, while PSEventViewer grew
into the focused PowerShell module and reusable EventViewerX .NET engine used
for modern Windows Event Log automation.

Those projects increasingly solved the same problems from different starting
points. In August 2026, the PSWinReporting and PSWinReportingV2 lines were
frozen and folded into the PSEventViewer/EventViewerX home. Their Git histories
were preserved rather than copied as a source-only snapshot, and the former
`EvotecIT/PSWinReporting` repository was renamed to
[`EvotecIT/EventViewerX`](https://github.com/EvotecIT/EventViewerX). The old
PSWinReporting URL redirects here; the former PSEventViewer repository is now
an archive that points here.

The names users install have not changed:

- PowerShell users continue to install `PSEventViewer`.
- .NET users continue to reference the `EventViewerX` packages.
- `PSWinReporting` and `PSWinReportingV2` remain available as frozen packages
  for existing deployments, but new development belongs here.

The final frozen sources remain available on dedicated branches:

- [`PSWinReporting`](https://github.com/EvotecIT/EventViewerX/tree/PSWinReporting)
  contains the final 1.x release, version 1.8.1.7.
- [`PSWinReportingV2`](https://github.com/EvotecIT/EventViewerX/tree/PSWinReportingV2)
  contains the final 2.x release, version 2.0.24.

The `master` branch is the active home of PSEventViewer and EventViewerX.

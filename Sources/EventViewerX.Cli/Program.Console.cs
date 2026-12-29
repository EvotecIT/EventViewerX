using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using EventViewerX.Presentation;
using EventViewerX.Reporting;

namespace EventViewerX.Cli;

internal static partial class Program {
    private const string AllAsJson = "use --json to get all of them";
    private const string BrowseAll = "use --browse to search all of them or --json to get them as data";

    /// <summary>A person at a terminal gets a readable view. Programs and files always get JSON.</summary>
    private static bool ShowsViews(CliArguments options) => !options.Has("json") && !Console.IsOutputRedirected;

    private static int WriteView(IWidget view) {
        Terminal.Write(view);
        return 0;
    }

    private static void WriteFindingsView(IReadOnlyList<EventDetectionFinding> findings, EventDetectionCoverage coverage, CliArguments options, CancellationToken token) {
        if (options.Has("browse") && findings.Count > 0) { EventBrowser.For(findings).Show(token); }
        // The summary also says what the rules could not read, so it follows the list.
        WriteView(EventConsoleViews.Findings(findings, coverage, BrowseAll));
    }

    private static void WriteReportView(EventReport report, CliArguments options, CancellationToken cancellationToken) {
        if (options.Has("browse") && report.Rows.Count > 0) {
            EventBrowser.For(report).Show(cancellationToken);
            return;
        }
        WriteView(EventConsoleViews.Report(report, FrameHint.None, BrowseAll));
    }
}

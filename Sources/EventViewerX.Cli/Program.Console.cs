using ConsoleMonster;
using ConsoleMonster.Frames;
using ConsoleMonster.Layout;
using EventViewerX.Presentation;
using EventViewerX.Reporting;

namespace EventViewerX.Cli;

internal static partial class Program {
    private const string AllAsJson = "use --json to get all of them";

    /// <summary>A person at a terminal gets a readable view. Programs and files always get JSON.</summary>
    private static bool ShowsViews(CliArguments options) => !options.Has("json") && !Console.IsOutputRedirected;

    private static int WriteView(IWidget view) {
        Terminal.Write(view);
        return 0;
    }

    private static void WriteFindingsView(IReadOnlyList<EventDetectionFinding> findings, EventDetectionCoverage coverage) =>
        WriteView(EventConsoleViews.Findings(findings, coverage, AllAsJson));

    private static void WriteReportView(EventReport report) => WriteView(EventConsoleViews.Report(report, FrameHint.None, AllAsJson));
}

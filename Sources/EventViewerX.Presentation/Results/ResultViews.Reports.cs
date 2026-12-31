using EventViewerX.Reporting.Scheduling;

namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddReports() {
        Add(static () => new ResultView<ScheduledReportInfo>("Scheduled report").ListedWhenRedirected()
            .Text("Name", x => x.Name, wide: true)
            .Verdict("Last result", static x => x.LastResult.Contains("failed", StringComparison.OrdinalIgnoreCase) ? ResultState.Bad(x.LastResult)
                : x.NotRead.Count > 0 ? ResultState.Warning(x.LastResult)
                : x.LastResult.Contains("succeeded", StringComparison.OrdinalIgnoreCase) ? ResultState.Good(x.LastResult) : ResultState.Quiet(x.LastResult))
            .Text("Schedule", x => x.Schedule, wide: true)
            .Time("Next run", static x => x.NextRun)
            .Time("Last run", static x => x.LastRun)
            .Detail("Shows", static x => string.Join(", ", x.Shows))
            .Detail("Computers", static x => x.Computers)
            .Detail("Mail to", static x => string.Join(", ", x.MailTo))
            .Detail("Saved in", static x => x.SaveTo)
            .Detail("Runs as", static x => x.RunAs)
            .Because(static x => x.LastError == null ? Array.Empty<string>() : new[] { x.LastError }, "Last error")
            .Section("Not read", static x => x.NotRead));
        Add(static () => new ResultView<ScheduledReportRunResult>("Report run").AsList()
            .Text("Name", x => x.Name, wide: true)
            .Verdict("Result", static x => (x.Test ? "Test " : string.Empty) is var kind && x.Succeeded
                ? x.NotRead.Count > 0 ? ResultState.Warning(kind + "succeeded, some logs weren't read") : ResultState.Good(kind + "succeeded")
                : ResultState.Bad(kind + "failed"))
            .Number("Events", x => x.Events)
            .Number("Computers read", x => x.ComputersRead)
            .Detail("Mailed to", static x => string.Join(", ", x.MailedTo))
            .Detail("Saved", static x => string.Join(", ", x.SavedFiles))
            .Because(static x => x.Error == null ? x.Notes : x.Notes.Prepend(x.Error))
            .Section("Not read", static x => x.NotRead));
        Add(static () => new ResultView<ScheduledReportUnreadLog>("Unread log")
            .Text("Computer", x => x.Computer)
            .Text("Log", x => x.LogName)
            .Text("Reason", x => x.Reason, wide: true));
    }
}

namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddLogs() {
        Add(static () => new ResultView<EventLogDetails>("Event log")
            .Text("Log", x => x.LogName, wide: true)
            .Verdict("State", LogState)
            .Number("Records", x => x.RecordCount)
            .Size("Size", static x => x.FileSize)
            .Size("Max size", static x => x.MaximumSizeInBytes)
            .Share("Used", static x => x.FileSize is long size && x.MaximumSizeInBytes > 0 ? Math.Min(1, (double)size / x.MaximumSizeInBytes) : null)
            .Time("Last write", static x => x.LastWriteTime)
            .Text("When full", static x => WhenFull(x.LogMode))
            .Computer(x => x.MachineName)
            .Detail("Oldest event", static x => x.OldestEvent, ResultKind.Time)
            .Detail("Newest event", static x => x.NewestEvent, ResultKind.Time)
            .Detail("Type", static x => x.LogType)
            .Detail("Provider", static x => x.OwningProviderName)
            .Detail("Path", static x => x.LogFilePath)
            .Because(static x => x.Diagnostics.Select(static item => EventViewText.Words(item.PropertyName) + ": " + item.Message), "Not read"));
        Add(static () => new ResultView<EventLogDetailsResult>("Event log")
            .Text("Log", x => x.LogName, wide: true)
            .Verdict("Result", static x => x.Status == EventLogDetailsStatus.Success ? ResultState.Good("Read")
                : x.Success ? ResultState.Warning("Partly read") : ResultState.Bad(EventViewText.Words(x.Status.ToString())))
            .Number("Records", static x => x.Details?.RecordCount)
            .Size("Size", static x => x.Details?.FileSize)
            .Size("Max size", static x => x.Details?.MaximumSizeInBytes)
            .Time("Last write", static x => x.Details?.LastWriteTime)
            .Text("Error", x => x.ErrorMessage, wide: true)
            .Computer(x => x.MachineName));
        Add(static () => new ResultView<EventLogFileInformation>("Saved log")
            .Text("File", static x => System.IO.Path.GetFileName(x.Path), wide: true)
            .Number("Records", x => x.RecordCount)
            .Size("Size", static x => x.FileSize)
            .Time("Last write", static x => x.LastWriteTimeUtc)
            .Text("Path", x => x.Path, wide: true)
            .Detail("Created", static x => x.CreationTimeUtc, ResultKind.Time)
            .Detail("Oldest record", static x => EventViewText.Number(x.OldestRecordNumber)));
        Add(static () => new ResultView<EventLogProbeResult>("Log check")
            .Text("Log", x => x.LogName, wide: true)
            .Verdict("Result", static x => x.Status switch {
                EventLogProbeStatus.Ok => ResultState.Good("Readable"),
                EventLogProbeStatus.NoEvent => ResultState.Warning("No events"),
                EventLogProbeStatus.NoUsableTimestamp => ResultState.Warning("No usable time"),
                EventLogProbeStatus.LimitReached => ResultState.Warning("Limit reached"),
                _ => ResultState.Bad(EventViewText.Words(x.Status.ToString()))
            })
            .Time("Newest event", static x => x.EventTimeUtc)
            .Number("Records", x => x.RecordCount)
            .Text("Message", x => x.Message, wide: true)
            .Computer(x => x.Machine)
            .Detail("Events read", static x => x.EventsScanned)
            .Detail("Took", static x => x.Duration));
        Add(static () => new ResultView<EventLogClearResult>("Cleared log")
            .Text("Log", x => x.LogName, wide: true)
            .Verdict("Result", static _ => ResultState.Good("Cleared"))
            .Computer(x => x.MachineName)
            .Text("Backup", static x => x.BackupPath ?? "none", wide: true));
        Add(static () => new ResultView<ChannelPolicyApplyResult>("Log setting")
            .Text("Log", x => x.LogName, wide: true)
            .Verdict("Result", static x => x.PartialSuccess ? ResultState.Warning("Partly applied") : !x.Success ? ResultState.Bad("Failed")
                : x.Changed ? ResultState.Good("Changed") : ResultState.Quiet("No change needed"))
            .Text("Applied", static x => x.AppliedProperties.Select(EventViewText.Words))
            .Text("Unchanged", static x => x.UnchangedProperties.Select(EventViewText.Words))
            .Text("Not supported", static x => x.SkippedOrUnsupported)
            .Computer(x => x.MachineName)
            .Because(static x => x.Errors));
        Add(static () => new ResultView<ClassicEventLogEnsureResult>("Event log")
            .Text("Log", static x => x.After?.LogName, wide: true)
            .Verdict("Result", static x => !x.Success ? ResultState.Bad("Failed") : x.CreatedLog ? ResultState.Good("Created")
                : x.CreatedSource ? ResultState.Good("Source created") : x.UpdatedConfiguration ? ResultState.Good("Updated") : ResultState.Quiet("No change needed"))
            .Text("Source", static x => x.After?.SourceName)
            .Size("Max size", static x => x.After?.MaximumKilobytes * 1024L)
            .Text("When full", static x => x.After?.OverflowActionName)
            .Computer(static x => x.After?.MachineName));
        Add(static () => new ResultView<WatcherInfo>("Watcher")
            .Text("Name", static x => x.Name.Length > 0 ? x.Name : x.Id.ToString())
            .Verdict("State", static x => x.LastSubscriptionFailure is { Terminal: true } ? ResultState.Bad("Failed")
                : x.IsStopped ? ResultState.Quiet("Stopped") : x.LastSubscriptionFailure != null ? ResultState.Warning("Running with errors") : ResultState.Good("Running"))
            .Text("Log", x => x.LogName, wide: true)
            .Text("Event IDs", static x => x.EventIds.Count > 0 ? x.EventIds : x.Types.Count > 0 ? x.Types : "all")
            .Number("Events", x => x.EventsFound)
            .Time("Started", static x => x.StartTime)
            .Text("Last failure", static x => x.LastSubscriptionFailure?.Exception.Message, wide: true)
            .Computer(x => x.MachineName));
    }

    private static ResultState LogState(EventLogDetails log) => log.HasDiagnostics && log.RecordCount == null && log.LogMode.Length == 0 ? ResultState.Warning("Not read")
        : !log.IsEnabled ? ResultState.Quiet("Disabled")
        // A circular log is always full after a while and keeps the newest events.
        : log.IsLogFull == true && log.LogMode is not ("Circular" or "") ? ResultState.Bad("Full") : ResultState.Good("Enabled");

    private static string WhenFull(string mode) => mode switch {
        "Circular" => "Overwrite",
        "AutoBackup" => "Archive",
        "Retain" => "Stop logging",
        _ => mode
    };
}

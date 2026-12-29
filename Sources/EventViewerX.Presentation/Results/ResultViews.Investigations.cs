namespace EventViewerX.Presentation;

internal static partial class ResultViews {
    private static void AddInvestigations() {
        Add(static () => new ResultView<EventInvestigationSession>("Investigation").AsList()
            .Text("Path", x => x.DirectoryPath, wide: true)
            .Verdict("Result", static x => x.Manifest.Sources.Length == 0 ? ResultState.Warning("Coverage not stated")
                : ResultState.Of(x.Manifest.Sources.All(static source => source.IsComplete), "Complete", "Incomplete", ResultTone.Warning))
            .Text("Period", static x => x.Manifest is { } manifest && manifest.EndUtc > manifest.StartUtc ? EventViewText.Period(manifest.StartUtc, manifest.EndUtc) : null)
            .Number("Events", static x => x.Manifest.ObservationCount)
            .Text("Plan", static x => Short(x.Manifest.PlanHash))
            .Detail("Query", static x => x.Manifest.QueryIdentity)
            .Detail("Created", static x => x.Manifest.CreatedUtc, ResultKind.Time)
            .Section("Sources", static x => x.Manifest.Sources.OrderBy(static source => source.IsComplete))
            .Section("Files", static x => x.Manifest.Artifacts));
        Add(static () => new ResultView<EventCoverageWindow>("Source")
            .State("Result", static x => ResultState.Of(x.IsComplete, "Complete", "Incomplete", ResultTone.Warning))
            .Text("Source", x => x.ScopeIdentity, wide: true)
            .Text("Period", static x => EventViewText.Period(x.StartUtc, x.EndUtc))
            .Text("Reason", x => x.Diagnostic, wide: true));
        Add(static () => new ResultView<EventInvestigationArtifact>("File")
            .Text("File", static x => x.OriginalName ?? x.Path, wide: true)
            .Text("Role", x => x.Role)
            .Size("Size", static x => x.Length)
            .Text("SHA-256", static x => Short(x.Sha256)));
        Add(static () => new ResultView<EventDetectionExecutionResult>("Detections").AsList()
            .Verdict("Result", static x => x.IsComplete ? ResultState.Good("Complete") : ResultState.Warning("Incomplete"))
            .Number("Events", x => x.ObservationCount)
            .Number("Matched", static x => x.Findings.Count(static finding => finding.Status == EventDetectionFindingStatus.Matched))
            .Section("Findings", static x => x.Findings.OrderByDescending(static finding => finding.Severity), "No findings.")
            .Because(static x => EventConsoleViews.Gaps(x.Coverage), "Incomplete because"));
        Add(static () => new ResultView<EventEndpointAnalysis>("Endpoint analysis").AsList()
            .Verdict("Result", static x => x.InputComplete ? ResultState.Good("Complete") : ResultState.Warning("Incomplete"))
            .Number("Records", static x => x.Records.Length)
            .Section("Findings", static x => x.Findings, "No findings.")
            .Section("Applications", static x => x.Applications)
            .Because(static x => x.CoverageDiagnostics, "Incomplete because"));
        Add(static () => new ResultView<EventDiagnosticFinding>("Finding")
            .Text("Status", static x => EventViewText.Words(x.Status))
            .Text("Finding", x => x.Title, wide: true)
            .Text("Explanation", x => x.Explanation, wide: true)
            .Text("Next check", static x => x.NextChecks.FirstOrDefault()?.Action, wide: true));
        Add(static () => new ResultView<EventIntuneApplicationAttempt>("Application")
            .Text("Application", x => x.ApplicationId, wide: true)
            .Text("Outcome", static x => EventViewText.Words(x.Outcome))
            .Text("Last phase", static x => EventViewText.Words(x.LastPhase))
            .Text("Exit code", x => x.ExitCode)
            .Text("Meaning", static x => x.ExitDiagnostic?.Explanation, wide: true));
        Add(static () => new ResultView<EventDiagnosticReadResult>("Diagnostic log").AsList()
            .Verdict("Result", static x => x.HasMore ? ResultState.Warning("More to read") : x.IsComplete ? ResultState.Good("Complete") : ResultState.Warning("Incomplete"))
            .Number("Read", static x => x.Records.Length)
            .Text("Log file", static x => x.GenerationChanged ? "replaced since the last read" : null)
            .Section("Records", static x => x.Records, "No records found.")
            .Because(static x => x.Diagnostics, "Incomplete because"));
        Add(static () => new ResultView<EventDiagnosticRecord>("Record")
            .Time("Time", static x => x.Timestamp)
            .State("Level", static x => x.Severity switch { 3 => ResultState.Bad("Error"), 2 => ResultState.Warning("Warning"), 1 => ResultState.Quiet("Information"), _ => ResultState.Quiet(string.Empty) })
            .Text("Component", x => x.Component)
            .Text("Message", x => x.Message, wide: true));
        Add(static () => new ResultView<EventDiagnosticCode>("Error code").AsList()
            .Text("Code", x => x.Original)
            .Text("Name", x => x.SymbolicName)
            .Verdict("Outcome", static x => x.Outcome switch {
                "Success" => ResultState.Good("Success"),
                "Unknown" => ResultState.Quiet("Unknown"),
                "Failure" => ResultState.Bad("Failure"),
                _ => new ResultState(EventViewText.Words(x.Outcome), ResultTone.Plain)
            })
            .Text("Meaning", x => x.Explanation, wide: true)
            .Text("Next check", x => x.NextCheck, wide: true)
            .Detail("Hex", static x => x.Hex)
            .Detail("Kind", static x => x.Kind)
            .Detail("Reference", static x => x.Reference));
        Add(static () => new ResultView<RestoredPowerShellScript>("PowerShell script").ListedWhenRedirected()
            .Time("Time", static x => x.Event?.TimeCreated)
            .Verdict("Complete", static x => x.IsComplete ? ResultState.Good("Complete")
                : ResultState.Warning(x.ExpectedPartCount > 0 ? x.AvailablePartCount + " of " + x.ExpectedPartCount + " parts" : "Parts missing"))
            .Text("First line", static x => FirstLine(x.Script), wide: true)
            .Text("Script ID", x => x.ScriptBlockId)
            .Computer(static x => x.Event?.ComputerName)
            .Detail("Path", static x => x.Data.TryGetValue("Path", out string? path) ? path : null)
            .Detail("Lines", static x => x.Script.Count(static letter => letter == '\n') + 1)
            .Section("Script", static x => EventViewText.Lines(x.Script).Take(40)));
        Add(static () => new ResultView<PowerShellScriptExecutionInfo>("PowerShell run").ListedWhenRedirected()
            .Time("Time", static x => x.Event.TimeCreated)
            .Text("Id", static x => EventViewText.Number(x.Event.Id))
            .Text("Host", static x => Read(x.Data, "HostApplication", "HostName"), wide: true)
            .Text("User", static x => Read(x.Data, "UserId", "User"))
            .Text("Version", static x => Read(x.Data, "EngineVersion", "HostVersion"))
            .Computer(static x => x.Event.ComputerName)
            .Detail("Script", static x => Read(x.Data, "ScriptName", "CommandPath"))
            .Detail("Command", static x => Read(x.Data, "CommandLine")));
        Add(static () => new ResultView<PowerShellScriptQueryExecutionInfo>("PowerShell log search").AsList()
            .Verdict("Result", static x => !x.Succeeded ? ResultState.Bad(EventViewText.Words(x.FailureKind.ToString())) : x.MayBeIncomplete ? ResultState.Warning("Incomplete") : ResultState.Good("Complete"))
            .Number("Returned", x => x.ResultsReturned)
            .Number("Events read", x => x.EventsScanned)
            .Text("Stopped at", static x => x.ScanLimitReached ? "MaxEventsScanned" : x.OutputLimitReached ? "MaxScripts" : null)
            .Number("Incomplete scripts", static x => NotZero(x.IncompleteScriptsReturned))
            .Text("Log file", x => x.EventLogPath, wide: true)
            .Computer(x => x.MachineName)
            .Text("Error", x => x.FailureMessage, wide: true));
    }

    private static string FirstLine(string script) => EventViewText.Lines(script).Select(static line => line.Trim())
        .FirstOrDefault(static line => line.Length > 0 && line is not ("{" or "}")) ?? string.Empty;

    private static string? Read(IReadOnlyDictionary<string, string?> values, params string[] names) =>
        names.Select(name => values.TryGetValue(name, out string? value) ? value : null).FirstOrDefault(static value => !string.IsNullOrWhiteSpace(value));
}

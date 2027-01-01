namespace PSEventViewer;

/// <summary>Lists the scheduled reports of this computer with their next and last run.</summary>
/// <para>LastResult, LastError and NotRead say whether the last report was created and which computers were missing in it.</para>
/// <example>
///   <summary>List the scheduled reports</summary>
///   <code>Get-EVXReport</code>
///   <para>Run PowerShell as administrator, because only administrators can read the setups.</para>
/// </example>
/// <example>
///   <summary>See why a report is missing</summary>
///   <code>Get-EVXReport -Name 'AD changes' | Format-List LastRun, LastResult, LastError, NotRead</code>
///   <para>LastError says what went wrong and what to change.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXReport.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Register-EVXReport.md">Register-EVXReport</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md">Scheduled reports</seealso>
[Cmdlet(VerbsCommon.Get, "EVXReport")]
[OutputType(typeof(ScheduledReportInfo))]
public sealed class CmdletGetEVXReport : ScheduledReportCmdlet {
    /// <summary>Names of the reports. * and ? stand for any text. Without it, all are listed.</summary>
    [Parameter(Position = 0, ValueFromPipeline = true, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(ReportNameCompleter))]
    [ValidateNotNullOrEmpty]
    public string[] Name { get; set; } = { "*" };

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        foreach (string name in Name) {
            try {
                IReadOnlyList<string> found = !WildcardPattern.ContainsWildcardCharacters(name) ? new[] { name }
                    : Manager.GetNames().Where(new WildcardPattern(name, WildcardOptions.IgnoreCase).IsMatch).ToArray();
                foreach (string report in found) {
                    // One damaged setup must not hide the others.
                    try {
                        WriteObject(Manager.Get(report));
                    } catch (Exception exception) when (IsProblem(exception)) {
                        WriteProblem(report, exception);
                    }
                }
            } catch (Exception exception) when (IsProblem(exception)) {
                WriteProblem(name, exception);
            }
        }
        return Task.CompletedTask;
    }
}

/// <summary>Creates a scheduled report now.</summary>
/// <para>Does what the schedule does: the report has the events since the previous one, and the next one continues after it. With Test, it has the events of the last 24 hours, the subject starts with "Test", and the next scheduled report stays as it would have been.</para>
/// <para>The report is created with your account and not with the account of the schedule. To test that one too, run Register-EVXReport again.</para>
/// <example>
///   <summary>Test a report</summary>
///   <code>Invoke-EVXReport -Name 'AD changes' -Test</code>
///   <para>Sends and saves a test report and returns what was read.</para>
/// </example>
/// <example>
///   <summary>Send the next report now</summary>
///   <code>Invoke-EVXReport -Name 'AD changes'</code>
///   <para>Useful after a mail server was unavailable: the report has all events since the last one that arrived.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXReport.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXReport.md">Get-EVXReport</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md">Scheduled reports</seealso>
[Cmdlet(VerbsLifecycle.Invoke, "EVXReport")]
[OutputType(typeof(ScheduledReportRunResult))]
public sealed class CmdletInvokeEVXReport : ScheduledReportCmdlet {
    /// <summary>Name of the report.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(ReportNameCompleter))]
    [ValidateNotNullOrEmpty]
    public string Name { get; set; } = string.Empty;

    /// <summary>Reports the last 24 hours, marks the email as a test, and leaves the next scheduled report alone.</summary>
    [Parameter]
    public SwitchParameter Test { get; set; }

    /// <summary>Used by Register-EVXReport to test a setup before it replaces the current one.</summary>
    [Parameter(DontShow = true)]
    public SwitchParameter NewSetup { get; set; }

    /// <summary>Used by the scheduled task. Waits while the same report is being created or tested.</summary>
    [Parameter(DontShow = true)]
    public SwitchParameter Scheduled { get; set; }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        try {
            ScheduledReportRunResult result = NewSetup ? await Manager.RunNewSetupAsync(Name, CancelToken)
                : Scheduled ? await Manager.RunScheduledAsync(Name, CancelToken)
                : await Manager.RunAsync(Name, Test, CancelToken);
            WriteObject(result);
            if (!result.Succeeded) { WriteProblem(result.Name, new InvalidOperationException($"The report '{result.Name}' failed. {result.Error}")); }
        } catch (Exception exception) when (IsProblem(exception)) {
            WriteProblem(Name, exception);
        }
    }
}

/// <summary>Removes a scheduled report.</summary>
/// <para>Removes the schedule, the setup, the saved mail password and the memory of what was already reported. The reports that were saved stay where they are.</para>
/// <example>
///   <summary>Remove a report</summary>
///   <code>Unregister-EVXReport -Name 'AD changes'</code>
///   <para>Registering a report with the same name later starts again with the events of the last period.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Unregister-EVXReport.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Register-EVXReport.md">Register-EVXReport</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md">Scheduled reports</seealso>
[Cmdlet(VerbsLifecycle.Unregister, "EVXReport", SupportsShouldProcess = true)]
public sealed class CmdletUnregisterEVXReport : ScheduledReportCmdlet {
    /// <summary>Names of the reports.</summary>
    [Parameter(Mandatory = true, Position = 0, ValueFromPipelineByPropertyName = true)]
    [ArgumentCompleter(typeof(ReportNameCompleter))]
    [ValidateNotNullOrEmpty]
    public string[] Name { get; set; } = Array.Empty<string>();

    /// <inheritdoc />
    protected override Task ProcessRecordAsync() {
        foreach (string name in Name) {
            try {
                Manager.RequireExisting(name);
                if (!ShouldProcess($"Report '{name}'", "Remove the schedule, the setup, the saved password and the positions")) { continue; }
                string? folder = null;
                try {
                    folder = Manager.Get(name).SaveTo;
                } catch (Exception exception) when (exception is InvalidDataException or FileNotFoundException or ArgumentException or NotSupportedException) {
                    // A damaged setup can be removed too, and so can a task that lost its setup.
                }
                Manager.Unregister(name);
                if (folder != null) { WriteWarning($"The reports in '{folder}' were kept. Delete them yourself if you no longer need them."); }
            } catch (Exception exception) when (IsProblem(exception)) {
                WriteProblem(name, exception);
            }
        }
        return Task.CompletedTask;
    }
}

namespace EventViewerX.Reporting.Scheduling;

/// <summary>What one run of a scheduled report did.</summary>
public sealed class ScheduledReportRunResult {
    /// <summary>Name of the report.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Whether this was a test, which reads the last period and leaves the saved positions alone.</summary>
    public bool Test { get; set; }

    /// <summary>When the run started, in UTC.</summary>
    public DateTime StartedUtc { get; set; }

    /// <summary>When the run ended, in UTC. Empty while it runs, or when it was ended before it finished.</summary>
    public DateTime? FinishedUtc { get; set; }

    /// <summary>Whether the report was created and reached every place. Some computers can still be missing in it, see <see cref="NotRead"/>.</summary>
    public bool Succeeded { get; set; }

    /// <summary>What went wrong and what to do.</summary>
    public string? Error { get; set; }

    /// <summary>Number of events in the report.</summary>
    public int Events { get; set; }

    /// <summary>Number of computers whose logs were all read.</summary>
    public int ComputersRead { get; set; }

    /// <summary>Computers and logs that could not be read. Their events are in the next report that can read them.</summary>
    public IReadOnlyList<ScheduledReportUnreadLog> NotRead { get; set; } = Array.Empty<ScheduledReportUnreadLog>();

    /// <summary>Other things to know, such as events that were overwritten before they could be read.</summary>
    public IReadOnlyList<string> Notes { get; set; } = Array.Empty<string>();

    /// <summary>Files that were saved.</summary>
    public IReadOnlyList<string> SavedFiles { get; set; } = Array.Empty<string>();

    /// <summary>Addresses whose mail server accepted the email.</summary>
    public IReadOnlyList<string> MailedTo { get; set; } = Array.Empty<string>();

    /// <summary>Addresses that the mail server refused while it accepted others, with the reason and what happens next.</summary>
    public IReadOnlyList<string> Refused { get; set; } = Array.Empty<string>();
}

/// <summary>Log that a scheduled report could not read.</summary>
public sealed class ScheduledReportUnreadLog {
    /// <summary>Name of the computer.</summary>
    public string Computer { get; set; } = string.Empty;

    /// <summary>Name of the log.</summary>
    public string LogName { get; set; } = string.Empty;

    /// <summary>Why it could not be read.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary>The computer, the log and the reason.</summary>
    public override string ToString() => LogName.Length == 0 ? $"{Computer}: {Reason}" : $"{Computer} ({LogName}): {Reason}";
}

/// <summary>A scheduled report with its setup and its last run.</summary>
public sealed class ScheduledReportInfo {
    internal ScheduledReportInfo(ScheduledReportPlan plan) => Plan = plan;

    /// <summary>Name of the report.</summary>
    public string Name => Plan.Name;

    /// <summary>What the report shows.</summary>
    public IReadOnlyList<string> Shows => Plan.Sections
        .SelectMany(static section => section.Preset is { } preset ? new[] { preset.ToString() } : section.GetTypes().Select(static type => type.ToString()))
        .ToArray();

    /// <summary>Computers whose logs are read.</summary>
    public string Computers => Plan.Source.ToString();

    /// <summary>When the report is created, or that it isn't scheduled.</summary>
    public string Schedule => IsScheduled ? Plan.Trigger.ToString() : "Not scheduled";

    /// <summary>Whether Windows runs the report on its schedule.</summary>
    public bool IsScheduled { get; internal set; }

    /// <summary>Next run in local time.</summary>
    public DateTime? NextRun { get; internal set; }

    /// <summary>Start of the last run in local time.</summary>
    public DateTime? LastRun { get; internal set; }

    /// <summary>How the last run ended. Before the first run it says how the test ended.</summary>
    public string LastResult { get; internal set; } = "Not run yet";

    /// <summary>What went wrong in the last run and what to do.</summary>
    public string? LastError { get; internal set; }

    /// <summary>Computers and logs that the last run could not read.</summary>
    public IReadOnlyList<ScheduledReportUnreadLog> NotRead { get; internal set; } = Array.Empty<ScheduledReportUnreadLog>();

    /// <summary>Addresses that get the email.</summary>
    public IReadOnlyList<string> MailTo => Plan.Deliveries.Mail?.To ?? Array.Empty<string>();

    /// <summary>Folder in which the reports are saved.</summary>
    public string? SaveTo => Plan.Deliveries.Folder?.Path;

    /// <summary>Account that creates the report.</summary>
    public string RunAs => Plan.RunAs ?? "Local System";

    /// <summary>The complete setup, without the password of the mail server.</summary>
    public ScheduledReportPlan Plan { get; }

    /// <summary>The name of the report.</summary>
    public override string ToString() => Name;
}

namespace EventViewerX.Reporting.Scheduling;

/// <summary>Setup of a report that is created on a schedule: what it reads, when, and where it goes.</summary>
/// <remarks>It holds plain values, so it can be saved as JSON. The password of the mail server is never part of it.</remarks>
public sealed class ScheduledReportPlan {
    /// <summary>Version of the format that this library writes and reads.</summary>
    public const int CurrentVersion = 1;

    /// <summary>Version of the format.</summary>
    public int Version { get; set; } = CurrentVersion;

    /// <summary>Name of the report. It is also the name of the scheduled task and the start of every file name.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Title in the report and in the subject of the email. Without it, the name is used.</summary>
    public string? Title { get; set; }

    /// <summary>Computers whose event logs are read.</summary>
    public ScheduledReportSource Source { get; set; } = new();

    /// <summary>What the report shows.</summary>
    public IReadOnlyList<ScheduledReportSection> Sections { get; set; } = Array.Empty<ScheduledReportSection>();

    /// <summary>When the report is created.</summary>
    public ScheduledReportTrigger Trigger { get; set; } = new();

    /// <summary>Where the report goes.</summary>
    public ScheduledReportDeliveries Deliveries { get; set; } = new();

    /// <summary>Group managed service account that creates the report, such as <c>CONTOSO\evx$</c>. Without it, Local System does.</summary>
    public string? RunAs { get; set; }

    internal string DisplayTitle => string.IsNullOrWhiteSpace(Title) ? Name : Title!.Trim();
}

/// <summary>Which computers a scheduled report reads.</summary>
public enum ScheduledReportSourceKind {
    /// <summary>The computer that creates the report.</summary>
    LocalComputer,
    /// <summary>All domain controllers of the domain, looked up at each run, so that a new one is included by itself.</summary>
    DomainControllers,
    /// <summary>The named computers.</summary>
    Computers,
    /// <summary>The Forwarded Events log of the named Windows Event Collectors.</summary>
    Collectors
}

/// <summary>Computers whose event logs a scheduled report reads.</summary>
public sealed class ScheduledReportSource {
    /// <summary>How the computers are found.</summary>
    public ScheduledReportSourceKind Kind { get; set; }

    /// <summary>Names of the computers or collectors.</summary>
    public IReadOnlyList<string> Computers { get; set; } = Array.Empty<string>();

    /// <summary>Chooses all domain controllers when an event type is written only by them, and otherwise this computer.</summary>
    /// <param name="sections">What the report shows.</param>
    public static ScheduledReportSource ForSections(IEnumerable<ScheduledReportSection> sections) {
        if (sections == null) { throw new ArgumentNullException(nameof(sections)); }
        bool domainControllers = sections.SelectMany(static section => section.GetTypes()).Distinct().Any(static type =>
            EventRequirementCatalog.GetRequirement(type).Prerequisites.Any(static item => item.Key == "target-role:domain-controller"));
        return new ScheduledReportSource { Kind = domainControllers ? ScheduledReportSourceKind.DomainControllers : ScheduledReportSourceKind.LocalComputer };
    }

    /// <summary>The computers in words.</summary>
    public override string ToString() => Kind switch {
        ScheduledReportSourceKind.DomainControllers => "All domain controllers of the domain, looked up at each run",
        ScheduledReportSourceKind.Computers => string.Join(", ", Computers),
        ScheduledReportSourceKind.Collectors => "Events collected by " + string.Join(", ", Computers),
        _ => "This computer"
    };
}

/// <summary>Event types of a scheduled report, or a preset that combines event types with a filter.</summary>
public sealed class ScheduledReportSection {
    /// <summary>Built-in event types. Not used together with <see cref="Preset"/>.</summary>
    public IReadOnlyList<EventType>? Types { get; set; }

    /// <summary>Built-in selection of event types. Not used together with <see cref="Types"/>.</summary>
    public EventMonitoringPreset? Preset { get; set; }

    internal IReadOnlyList<EventType> GetTypes() => Preset is { } preset ? EventMonitoringPresetCatalog.Get(preset).Types : Types ?? Array.Empty<EventType>();
}

/// <summary>When a scheduled report is created, in the time of the computer that creates it.</summary>
public sealed class ScheduledReportTrigger {
    /// <summary>Time of the day.</summary>
    public TimeSpan At { get; set; } = TimeSpan.FromHours(6);

    /// <summary>Days of a weekly report. Without any, the report is created every day.</summary>
    public IReadOnlyList<DayOfWeek> Days { get; set; } = Array.Empty<DayOfWeek>();

    /// <summary>The longest time between two reports.</summary>
    internal TimeSpan LongestPause {
        get {
            if (Days.Count == 0) { return TimeSpan.FromDays(1); }
            int[] days = Days.Select(static day => (int)day).OrderBy(static day => day).ToArray();
            return TimeSpan.FromDays(days.Select((day, index) => index + 1 < days.Length ? days[index + 1] - day : days[0] + 7 - day).Max());
        }
    }

    /// <summary>How far back the first report looks.</summary>
    internal TimeSpan FirstPeriod => TimeSpan.FromDays(Days.Count > 0 ? 7 : 1);

    /// <summary>The schedule in words.</summary>
    public override string ToString() {
        string time = At.ToString(At.Seconds == 0 ? @"hh\:mm" : @"hh\:mm\:ss", System.Globalization.CultureInfo.InvariantCulture);
        return (Days.Count == 0 ? "Every day" : "Every " + string.Join(", ", Days)) + " at " + time;
    }
}

/// <summary>Where a scheduled report goes. At least one place is needed.</summary>
public sealed class ScheduledReportDeliveries {
    /// <summary>Saves the report in a folder.</summary>
    public ScheduledReportFolderDelivery? Folder { get; set; }

    /// <summary>Sends a summary by email.</summary>
    public ScheduledReportMailDelivery? Mail { get; set; }
}

/// <summary>File type of a scheduled report.</summary>
public enum ScheduledReportFormat {
    /// <summary>Interactive HTML page in a single file.</summary>
    Html,
    /// <summary>Excel workbook.</summary>
    Excel
}

/// <summary>Saves each report as new files in a folder.</summary>
public sealed class ScheduledReportFolderDelivery {
    /// <summary>Full path of the folder. Whoever can read it sees the account names and events in the reports.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>File types to save.</summary>
    public IReadOnlyList<ScheduledReportFormat> Formats { get; set; } = new[] { ScheduledReportFormat.Html };

    /// <summary>Days after which the saved files of this report are deleted. 0 keeps them all.</summary>
    public int KeepDays { get; set; }

    /// <summary>Web address of the folder. The email then has a button that opens the report of the same run.</summary>
    public string? Url { get; set; }
}

/// <summary>Sends a summary of each report through a mail server, or with the PowerShell module Mailozaurr.</summary>
public sealed class ScheduledReportMailDelivery {
    /// <summary>Addresses that get the email.</summary>
    public IReadOnlyList<string> To { get; set; } = Array.Empty<string>();

    /// <summary>Address of the sender.</summary>
    public string From { get; set; } = string.Empty;

    /// <summary>Name of the mail server. Empty when Mailozaurr sends the email.</summary>
    public string Server { get; set; } = string.Empty;

    /// <summary>Port of the mail server.</summary>
    public int Port { get; set; } = 25;

    /// <summary>Encrypts the connection with STARTTLS. A password is never sent without it.</summary>
    public bool Tls { get; set; } = true;

    /// <summary>User name for the mail server. The password is stored separately and encrypted.</summary>
    public string? UserName { get; set; }

    /// <summary>
    /// Names of the parameters with which Mailozaurr sends the email instead. Their values are stored separately and encrypted.
    /// </summary>
    public IReadOnlyList<string>? Mailozaurr { get; set; }

    /// <summary>File types to attach.</summary>
    public IReadOnlyList<ScheduledReportFormat> Attach { get; set; } = Array.Empty<ScheduledReportFormat>();

    /// <summary>Text above the summary.</summary>
    public string? Intro { get; set; }

    /// <summary>Whether the email shows the logo that was saved with the setup.</summary>
    public bool HasLogo { get; set; }
}

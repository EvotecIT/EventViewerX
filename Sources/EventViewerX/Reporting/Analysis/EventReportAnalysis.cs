namespace EventViewerX.Reporting;

/// <summary>What the events in a report add up to: problems, changes, remaining activity and when it all happened.</summary>
public sealed class EventReportAnalysis {
    internal EventReportAnalysis(IReadOnlyList<EventReportIssue> issues, IReadOnlyList<EventReportActivity> activity,
        IReadOnlyList<EventReportTimeBucket> timeline, TimeSpan timelineStep, DateTime? periodStartUtc, DateTime? periodEndUtc,
        IReadOnlyList<EventReportComputerCount> computers, EventAccountNames accounts, IReadOnlyList<EventReportRow> events,
        IReadOnlyList<EventReportAction> actions, IReadOnlyList<EventReportRestart> restarts, IReadOnlyList<EventReportOutage> outages) {

        Issues = issues;
        Problems = issues.Where(static issue => issue.Kind == EventReportIssueKind.Problem).ToArray();
        Changes = issues.Where(static issue => issue.Kind == EventReportIssueKind.Change).ToArray();
        Activity = activity;
        Timeline = timeline;
        TimelineStep = timelineStep;
        PeriodStartUtc = periodStartUtc;
        PeriodEndUtc = periodEndUtc;
        Computers = computers;
        Actions = actions;
        AccessPeriods = EventActivityBuilder.BuildAccess(Actions);
        Lockouts = EventActivityBuilder.BuildLockouts(events, accounts);
        SignIns = EventActivityBuilder.BuildSignIns(events, accounts);
        ServiceTickets = EventActivityBuilder.BuildServiceTickets(events, accounts);
        GroupLookups = EventActivityBuilder.BuildGroupLookups(events);
        Restarts = restarts;
        ReplicationOutages = outages;
    }

    /// <summary>Every problem and change, most serious first.</summary>
    public IReadOnlyList<EventReportIssue> Issues { get; }
    /// <summary>Problems, most serious first.</summary>
    public IReadOnlyList<EventReportIssue> Problems { get; }
    /// <summary>Changes, most sensitive first.</summary>
    public IReadOnlyList<EventReportIssue> Changes { get; }
    /// <summary>Events that are neither a problem nor a change, grouped, most frequent first.</summary>
    public IReadOnlyList<EventReportActivity> Activity { get; }
    /// <summary>Counts across the whole period, including quiet steps.</summary>
    public IReadOnlyList<EventReportTimeBucket> Timeline { get; }
    /// <summary>Length of one timeline step.</summary>
    public TimeSpan TimelineStep { get; }
    /// <summary>UTC start of the period: the query's start when it had one, otherwise the first event.</summary>
    public DateTime? PeriodStartUtc { get; }
    /// <summary>UTC end of the period: the query's end when it had one, otherwise the latest event.</summary>
    public DateTime? PeriodEndUtc { get; }
    /// <summary>Computers that recorded events, most events first.</summary>
    public IReadOnlyList<EventReportComputerCount> Computers { get; }
    /// <summary>What people did, newest first, with the events of one change counted once.</summary>
    public IReadOnlyList<EventReportAction> Actions { get; }
    /// <summary>Who was in which group and for how long, administrative groups first.</summary>
    public IReadOnlyList<EventReportAccessPeriod> AccessPeriods { get; }
    /// <summary>Accounts that were locked out, most often first.</summary>
    public IReadOnlyList<EventReportLockout> Lockouts { get; }
    /// <summary>Sign-ins grouped by account, origin, method and result; refused ones first.</summary>
    public IReadOnlyList<EventReportSignIn> SignIns { get; }
    /// <summary>Kerberos service ticket requests grouped by account, service, origin and result; outdated encryption first.</summary>
    public IReadOnlyList<EventReportServiceTicket> ServiceTickets { get; }
    /// <summary>Who listed group members or a user's groups, most often first.</summary>
    public IReadOnlyList<EventReportGroupLookup> GroupLookups { get; }
    /// <summary>Restarts, shutdowns and crashes, newest first.</summary>
    public IReadOnlyList<EventReportRestart> Restarts { get; }
    /// <summary>Times in which Active Directory, SYSVOL or DFS Replication didn't work: the ones that still last first, then newest first.</summary>
    public IReadOnlyList<EventReportOutage> ReplicationOutages { get; }
}
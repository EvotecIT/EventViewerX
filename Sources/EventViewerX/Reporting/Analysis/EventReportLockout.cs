namespace EventViewerX.Reporting;

/// <summary>An account that was locked out, with the failed sign-ins and the unlock around it.</summary>
public sealed class EventReportLockout {
    internal EventReportLockout(string account, IReadOnlyList<EventReportRow> lockouts, IReadOnlyList<EventReportRow> failures,
        IReadOnlyList<EventReportRow> unlocks, IReadOnlyList<string> sources) {

        Account = account;
        Lockouts = lockouts;
        Failures = failures;
        Unlocks = unlocks;
        Sources = sources;
    }

    /// <summary>The account.</summary>
    public string Account { get; }
    /// <summary>The lockout events, earliest first.</summary>
    public IReadOnlyList<EventReportRow> Lockouts { get; }
    /// <summary>The account's failed sign-ins in the report, earliest first.</summary>
    public IReadOnlyList<EventReportRow> Failures { get; }
    /// <summary>The unlock events, earliest first.</summary>
    public IReadOnlyList<EventReportRow> Unlocks { get; }
    /// <summary>The computers and addresses the wrong passwords came from, most frequent first.</summary>
    public IReadOnlyList<string> Sources { get; }
    /// <summary>UTC time of the latest lockout.</summary>
    public DateTime LastLockoutUtc => EventAggregationEngine.NormalizeDateTimeUtc(Lockouts[Lockouts.Count - 1].TimeCreated);
    /// <summary>Whether someone unlocked the account after its latest lockout. A lockout can also end by itself.</summary>
    public bool UnlockedAfter => Unlocks.Any(row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated) >= LastLockoutUtc);
}

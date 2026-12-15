namespace EventViewerX.Reporting;

/// <summary>An account that was locked out, with the failed sign-ins and the unlock around it.</summary>
public sealed class EventReportLockout {
    private readonly IReadOnlyDictionary<EventReportRow, IReadOnlyList<string>> recordedOn;

    internal EventReportLockout(string account, IReadOnlyList<IReadOnlyList<EventReportRow>> lockouts, IReadOnlyList<EventReportRow> failures,
        IReadOnlyList<EventReportRow> unlocks, IReadOnlyList<string> sources) {

        Account = account;
        Lockouts = lockouts.Select(static copies => copies[0]).ToArray();
        Records = lockouts.SelectMany(static copies => copies).ToArray();
        recordedOn = lockouts.ToDictionary(static copies => copies[0], static copies => (IReadOnlyList<string>)copies
            .Select(static row => row.SourceComputer).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        Failures = failures;
        Unlocks = unlocks;
        Sources = sources;
    }

    /// <summary>The account.</summary>
    public string Account { get; }
    /// <summary>One event for each lockout, earliest first.</summary>
    /// <remarks>The domain controller that handled a lockout and the PDC emulator both record it. <see cref="Records"/> keeps every copy.</remarks>
    public IReadOnlyList<EventReportRow> Lockouts { get; }
    /// <summary>Every lockout event, including the copies other domain controllers recorded.</summary>
    public IReadOnlyList<EventReportRow> Records { get; }
    /// <summary>The account's failed sign-ins in the report, earliest first.</summary>
    public IReadOnlyList<EventReportRow> Failures { get; }
    /// <summary>The unlock events, earliest first.</summary>
    public IReadOnlyList<EventReportRow> Unlocks { get; }
    /// <summary>The computers and addresses the wrong passwords came from, most frequent first.</summary>
    public IReadOnlyList<string> Sources { get; }
    /// <summary>The computers that recorded one of the <see cref="Lockouts"/>.</summary>
    public IReadOnlyList<string> RecordedOn(EventReportRow lockout) =>
        recordedOn.TryGetValue(lockout, out IReadOnlyList<string>? computers) ? computers : Array.Empty<string>();
    /// <summary>UTC time of the latest lockout.</summary>
    public DateTime LastLockoutUtc => EventAggregationEngine.NormalizeDateTimeUtc(Lockouts[Lockouts.Count - 1].TimeCreated);
    /// <summary>Whether someone unlocked the account after its latest lockout. A lockout can also end by itself.</summary>
    public bool UnlockedAfter => Unlocks.Any(row => EventAggregationEngine.NormalizeDateTimeUtc(row.TimeCreated) >= LastLockoutUtc);
}

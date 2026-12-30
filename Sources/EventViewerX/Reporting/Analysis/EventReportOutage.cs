namespace EventViewerX.Reporting;

/// <summary>What the events say about the end of a replication outage.</summary>
public enum EventReportOutageState {
    /// <summary>Windows recorded that it works again.</summary>
    Recovered,
    /// <summary>The problem was still reported at the end, and no event says that it works again.</summary>
    NotRecovered,
    /// <summary>The problem isn't reported any more, but no event says that it works again.</summary>
    NotReportedSince
}

/// <summary>One time in which Active Directory, SYSVOL or DFS Replication didn't work on a computer.</summary>
public sealed class EventReportOutage {
    internal EventReportOutage(string computer, string subject, string problem, string? partner, DateTime startedUtc, DateTime lastSeenUtc,
        DateTime? endedUtc, EventReportOutageState state, string? reason, EventReportRestart? restart, IReadOnlyList<EventReportRow> rows) {

        Computer = computer;
        Subject = subject;
        Problem = problem;
        Partner = partner;
        StartedUtc = startedUtc;
        LastSeenUtc = lastSeenUtc;
        EndedUtc = endedUtc;
        State = state;
        Reason = reason;
        Restart = restart;
        Rows = rows;
    }

    /// <summary>The computer that reported it.</summary>
    public string Computer { get; }
    /// <summary>What didn't replicate, such as Active Directory, SYSVOL or the name of a DFS Replication group.</summary>
    public string Subject { get; }
    /// <summary>What went wrong.</summary>
    public string Problem { get; }
    /// <summary>The other computer, when the events name it.</summary>
    public string? Partner { get; }
    /// <summary>UTC time it was first reported. It can have begun before the report's period.</summary>
    public DateTime StartedUtc { get; }
    /// <summary>UTC time it was last reported.</summary>
    public DateTime LastSeenUtc { get; }
    /// <summary>UTC time of the event that says it works again. Null when there is none, even when a later event proves it.</summary>
    public DateTime? EndedUtc { get; }
    /// <summary>What is known about the end.</summary>
    public EventReportOutageState State { get; }
    /// <summary>How long it lasted, when the end was recorded.</summary>
    public TimeSpan? Duration => EndedUtc - StartedUtc;
    /// <summary>Whether it ended within five minutes, like the pause for a nightly backup.</summary>
    public bool IsBrief => Duration <= TimeSpan.FromMinutes(5);
    /// <summary>The recorded error in plain words.</summary>
    public string? Reason { get; }
    /// <summary>A restart of this computer or its partner at the time it began, when the report has the restart events.</summary>
    public EventReportRestart? Restart { get; }
    /// <summary>The events that report it, oldest first.</summary>
    public IReadOnlyList<EventReportRow> Rows { get; }
}

namespace EventViewerX;

/// <summary>
/// Describes a failure isolated to one source in a multi-source event query.
/// </summary>
public sealed class EventLogQueryFailure {
    internal EventLogQueryFailure(
        string source,
        string? machineName,
        Exception exception,
        IReadOnlyList<string>? sources = null) {

        Source = source;
        MachineName = machineName;
        Exception = exception;
        Sources = sources ?? new[] { source };
    }

    /// <summary>Channel name or offline event-log path that failed.</summary>
    public string Source { get; }

    /// <summary>Every log that wasn't read. <see cref="Source"/> shortens the list when one query reads many logs.</summary>
    internal IReadOnlyList<string> Sources { get; }

    /// <summary>Remote machine associated with the source, when applicable.</summary>
    public string? MachineName { get; }

    /// <summary>Exception raised while opening or reading the source.</summary>
    public Exception Exception { get; }
}

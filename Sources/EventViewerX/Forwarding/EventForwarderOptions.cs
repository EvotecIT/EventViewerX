namespace EventViewerX.Forwarding;

/// <summary>Batching and retry settings shared by every forwarding target.</summary>
public sealed class EventForwarderOptions {
    /// <summary>Maximum records in one delivery.</summary>
    public int MaximumBatchRecords { get; set; } = 1000;

    /// <summary>Maximum uncompressed bytes in one delivery. A target with a lower limit uses its own.</summary>
    public int MaximumBatchBytes { get; set; } = 1_000_000;

    /// <summary>Attempts for one batch, including the first. Only failures that can pass on their own are repeated.</summary>
    public int MaximumAttempts { get; set; } = 5;

    /// <summary>Wait before the second attempt. It doubles after each further failure.</summary>
    public TimeSpan InitialRetryDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Longest wait between attempts, unless the target asks for more.</summary>
    public TimeSpan MaximumRetryDelay { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Time allowed for one attempt.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(30);

    /// <summary>Also sends the raw event XML. Events must be read with <see cref="EventReadMode.Full"/> to have it.</summary>
    public bool IncludeXml { get; set; }

    internal EventForwarderOptions Snapshot() {
        if (MaximumBatchRecords <= 0) throw new ArgumentOutOfRangeException(nameof(MaximumBatchRecords));
        if (MaximumBatchBytes <= 0) throw new ArgumentOutOfRangeException(nameof(MaximumBatchBytes));
        if (MaximumAttempts <= 0) throw new ArgumentOutOfRangeException(nameof(MaximumAttempts));
        if (InitialRetryDelay < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(InitialRetryDelay));
        if (MaximumRetryDelay < InitialRetryDelay) throw new ArgumentOutOfRangeException(nameof(MaximumRetryDelay));
        if (Timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(Timeout));
        return (EventForwarderOptions)MemberwiseClone();
    }
}

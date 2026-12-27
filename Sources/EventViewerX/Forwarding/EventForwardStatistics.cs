namespace EventViewerX.Forwarding;

/// <summary>Delivery counts of an <see cref="EventForwarder"/> at one moment.</summary>
public sealed class EventForwardStatistics {
    internal EventForwardStatistics(
        string target, long accepted, long delivered, long batches, long bytes, long retries, long reduced, long rejected) {

        Target = target;
        Accepted = accepted;
        Delivered = delivered;
        Batches = batches;
        Bytes = bytes;
        Retries = retries;
        Reduced = reduced;
        Rejected = rejected;
    }

    /// <summary>Description of the target.</summary>
    public string Target { get; }

    /// <summary>Records given to the forwarder.</summary>
    public long Accepted { get; }

    /// <summary>
    /// Records in batches that the target accepted. Splunk and Sentinel confirm a batch. Syslog has no confirmation, so
    /// this counts what was written to the connection.
    /// </summary>
    public long Delivered { get; }

    /// <summary>Accepted batches.</summary>
    public long Batches { get; }

    /// <summary>Uncompressed bytes in accepted batches.</summary>
    public long Bytes { get; }

    /// <summary>Repeated attempts.</summary>
    public long Retries { get; }

    /// <summary>Events sent without their XML or message because the complete event was too large for the target.</summary>
    public long Reduced { get; }

    /// <summary>Records that were not sent because even the reduced record was too large for the target.</summary>
    public long Rejected { get; }

    /// <summary>Whether every record was delivered.</summary>
    public bool IsComplete => Delivered == Accepted;
}

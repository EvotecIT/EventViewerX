namespace EventViewerX.Rules.Cluster;

/// <summary>A node left a failover cluster or couldn't join it, or the cluster lost its quorum.</summary>
public sealed class ClusterNodeLost : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1135, 1177, 1561, 1564, 1573, 1653, 1672, 1673 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-FailoverClustering" };
    /// <inheritdoc />
    public override EventType Type => EventType.ClusterNodeLost;

    /// <summary>NodeRemoved, QuorumLost, OldConfiguration, WitnessUnavailable, JoinFailed, Quarantined or Isolated.</summary>
    public string Problem;
    /// <summary>Cluster node.</summary>
    public string Node;
    /// <summary>File share witness.</summary>
    public string Witness;
    /// <summary>End of a quarantine, as Windows writes it.</summary>
    public string QuarantinedUntil;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ClusterNodeLost(EventObject source) : base(source, nameof(ClusterNodeLost)) {
        Problem = source.Id switch { 1135 => "NodeRemoved", 1177 => "QuorumLost", 1561 => "OldConfiguration", 1564 or 1573 => "WitnessUnavailable", 1653 => "JoinFailed", 1672 => "Quarantined", 1673 => "Isolated", _ => string.Empty };
        Node = Value("NodeName");
        Witness = Value("ShareName");
        QuarantinedUntil = Value("QuarantineExpiryTime");
    }
}

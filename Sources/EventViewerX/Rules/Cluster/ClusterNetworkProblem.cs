namespace EventViewerX.Rules.Cluster;

/// <summary>A network of a failover cluster is down or split, or a node lost its connection to it.</summary>
public sealed class ClusterNetworkProblem : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1126, 1127, 1129, 1130 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-FailoverClustering" };
    /// <inheritdoc />
    public override EventType Type => EventType.ClusterNetworkProblem;

    /// <summary>Unreachable, InterfaceFailed, Partitioned or Down.</summary>
    public string Problem;
    /// <summary>Cluster network.</summary>
    public string Network;
    /// <summary>Cluster node.</summary>
    public string Node;
    /// <summary>Network interface.</summary>
    public string Interface;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ClusterNetworkProblem(EventObject source) : base(source, nameof(ClusterNetworkProblem)) {
        Problem = source.Id switch { 1126 => "Unreachable", 1127 => "InterfaceFailed", 1129 => "Partitioned", 1130 => "Down", _ => string.Empty };
        Network = Value("NetworkName");
        Node = Value("NodeName");
        Interface = Value("InterfaceName");
    }
}

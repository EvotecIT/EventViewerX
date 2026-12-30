namespace EventViewerX.Rules.Cluster;

/// <summary>A clustered role moved to another node.</summary>
public sealed class ClusterRoleMoved : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1641 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-FailoverClustering/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-FailoverClustering" };
    /// <inheritdoc />
    public override EventType Type => EventType.ClusterRoleMoved;

    /// <summary>Clustered role.</summary>
    public string Role;
    /// <summary>Node it left. Older Windows versions don't record it.</summary>
    public string FromNode;
    /// <summary>Node it moved to.</summary>
    public string ToNode;
    /// <summary>Why it moved, as Windows writes it.</summary>
    public string Reason;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ClusterRoleMoved(EventObject source) : base(source, nameof(ClusterRoleMoved)) {
        Role = Value("GroupName");
        FromNode = Value("PreviousNodeName");
        ToNode = Value("DestinationNodeName");
        Reason = Value("MoveReason");
    }
}

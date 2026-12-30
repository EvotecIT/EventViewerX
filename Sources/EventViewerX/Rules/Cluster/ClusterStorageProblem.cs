namespace EventViewerX.Rules.Cluster;

/// <summary>A disk or shared volume of a failover cluster is unavailable, paused or reached through another node.</summary>
public sealed class ClusterStorageProblem : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1792, 5120, 5121, 5142 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-FailoverClustering" };
    /// <inheritdoc />
    public override EventType Type => EventType.ClusterStorageProblem;

    /// <summary>DiskFailed, VolumePaused, AccessRedirected or VolumeUnavailable.</summary>
    public string Problem;
    /// <summary>Cluster Shared Volume.</summary>
    public string Volume;
    /// <summary>Disk resource.</summary>
    public string Resource;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ClusterStorageProblem(EventObject source) : base(source, nameof(ClusterStorageProblem)) {
        Problem = source.Id switch { 1792 => "DiskFailed", 5120 => "VolumePaused", 5121 => "AccessRedirected", 5142 => "VolumeUnavailable", _ => string.Empty };
        Volume = Value("VolumeName");
        Resource = Value("ResourceName");
        ErrorCode = Value("ErrorCode");
        Error = Value("ReasonMessage");
    }
}

namespace EventViewerX.Rules.Cluster;

/// <summary>A resource or role of a failover cluster failed or didn't answer.</summary>
public sealed class ClusterResourceFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1069, 1146, 1205, 1230, 1254 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-FailoverClustering" };
    /// <inheritdoc />
    public override EventType Type => EventType.ClusterResourceFailed;

    /// <summary>ResourceFailed, HostProcessEnded, RoleNotOnline, TimedOut or FailoverLimitReached.</summary>
    public string Problem;
    /// <summary>Cluster resource.</summary>
    public string Resource;
    /// <summary>Clustered role.</summary>
    public string Role;
    /// <summary>Type of the resource.</summary>
    public string ResourceType;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ClusterResourceFailed(EventObject source) : base(source, nameof(ClusterResourceFailed)) {
        Problem = source.Id switch { 1069 => "ResourceFailed", 1146 => "HostProcessEnded", 1205 => "RoleNotOnline", 1230 => "TimedOut", 1254 => "FailoverLimitReached", _ => string.Empty };
        Resource = Value("ResourceName");
        Role = Value("ResourceGroup");
        ResourceType = source.Id == 1230 ? Value("ResourceType") : Value("ResTypeDll");
        ErrorCode = Value("ApplicationErrorCode");
        Error = Value("ErrorCause");
    }
}

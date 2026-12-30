namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>DFS Replication stopped, recovered, waits for a partner or finished. SYSVOL uses it on domain controllers.</summary>
public sealed class SysvolReplicationState : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 2104, 2212, 2213, 2214, 4004, 4012, 4602, 4604, 4612, 4614, 5008, 5014 };
    /// <inheritdoc />
    public override string LogName => "DFS Replication";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "DFSR" };
    /// <inheritdoc />
    public override EventType Type => EventType.SysvolReplicationState;

    /// <summary>Stopped, Recovering, Recovered, OfflineTooLong, WaitingForPartner, Ready or PartnerUnavailable.</summary>
    public string State;
    /// <summary>Whether the event reports a good state.</summary>
    public bool Healthy;
    /// <summary>Local path of the replicated folder.</summary>
    public string Folder;
    /// <summary>Volume.</summary>
    public string Volume;
    /// <summary>Replication group. SYSVOL belongs to Domain System Volume.</summary>
    public string ReplicationGroup;
    /// <summary>Replication partner.</summary>
    public string Partner;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text in the language of the computer.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SysvolReplicationState(EventObject source) : base(source, nameof(SysvolReplicationState)) {
        State = source.Id switch { 2104 or 2213 or 4004 => "Stopped", 2212 => "Recovering", 2214 => "Recovered", 4012 => "OfflineTooLong", 4612 or 4614 => "WaitingForPartner", 4602 or 4604 => "Ready", 5008 or 5014 => "PartnerUnavailable", _ => string.Empty };
        Healthy = source.Id is 2214 or 4602 or 4604;
        Folder = source.Id switch { 4004 or 4012 => Value("NoNameA2"), 4602 or 4604 or 4612 or 4614 => Value("NoNameA1"), _ => string.Empty };
        Volume = source.Id is 2104 or 2212 or 2213 or 2214 ? Value("NoNameA1") : string.Empty;
        ReplicationGroup = source.Id switch { 4602 or 4604 or 4612 or 4614 => Value("NoNameA3"), 4004 or 4012 => Value("NoNameA6"), 5008 or 5014 => Value("NoNameA2"), _ => string.Empty };
        Partner = source.Id switch { 4604 or 4612 or 4614 => PartnerName(Value("NoNameA6")), 5008 or 5014 => Value("NoNameA1"), _ => string.Empty };
        ErrorCode = source.Id switch { 2104 => Value("NoNameA2"), 4004 or 4012 or 5014 => Value("NoNameA3"), 5008 => Value("NoNameA6"), _ => string.Empty };
        Error = source.Id switch { 2104 => Value("NoNameA3"), 4004 or 4012 or 5014 => Value("NoNameA4"), 5008 => Value("NoNameA7"), _ => string.Empty };
    }

    // Some Windows versions leave the partner out and write the read-only flag in its place.
    private static string PartnerName(string value) => value is "0" or "1" ? string.Empty : value;
}

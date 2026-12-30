namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>DFS Replication stopped, recovered, waits for a partner or finished. SYSVOL uses it on domain controllers.</summary>
public sealed class SysvolReplicationState : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 2104, 2106, 2212, 2213, 2214, 4004, 4012, 4602, 4604, 4612, 4614, 5002, 5004, 5008, 5014 };
    /// <inheritdoc />
    public override string LogName => "DFS Replication";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "DFSR" };
    /// <inheritdoc />
    public override EventType Type => EventType.SysvolReplicationState;

    /// <summary>Stopped, Recovering, Recovered, OfflineTooLong, WaitingForPartner, Ready, PartnerUnavailable or PartnerReady.</summary>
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
        State = StateOf(source.Id);
        Healthy = State is "Recovered" or "Ready" or "PartnerReady";
        Folder = At(FolderField(source.Id));
        Volume = source.Id is 2104 or 2106 or 2212 or 2213 or 2214 ? Value("NoNameA1") : string.Empty;
        ReplicationGroup = At(GroupField(source.Id));
        Partner = PartnerName(At(PartnerField(source.Id)));
        ErrorCode = At(ErrorField(source.Id));
        // The text follows the code.
        Error = At(ErrorField(source.Id) + 1);
    }

    internal static string StateOf(int eventId) => eventId switch {
        2104 or 2213 or 4004 => "Stopped",
        2212 => "Recovering",
        2106 or 2214 => "Recovered",
        4012 => "OfflineTooLong",
        4612 or 4614 => "WaitingForPartner",
        4602 or 4604 => "Ready",
        5002 or 5008 or 5014 => "PartnerUnavailable",
        5004 => "PartnerReady",
        _ => string.Empty
    };

    // The events have numbered values, and each number means something else in each event.
    internal static int? FolderField(int eventId) => eventId switch { 4004 or 4012 => 2, 4602 or 4604 or 4612 or 4614 => 1, _ => null };
    internal static int? GroupField(int eventId) => eventId switch { 4602 or 4604 or 4612 or 4614 => 3, 4004 or 4012 => 6, 5002 or 5004 or 5008 or 5014 => 2, _ => null };
    internal static int? PartnerField(int eventId) => eventId switch { 4604 or 4612 or 4614 => 6, 5002 or 5004 or 5008 or 5014 => 1, _ => null };
    internal static int? ErrorField(int eventId) => eventId switch { 2104 => 2, 4004 or 4012 or 5014 => 3, 5002 or 5008 => 6, _ => null };

    private string At(int? position) => position is { } index ? Value("NoNameA" + index) : string.Empty;

    // Some Windows versions leave the partner out and write the read-only flag in its place.
    private static string PartnerName(string value) => value is "0" or "1" ? string.Empty : value;
}

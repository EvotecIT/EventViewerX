namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>Active Directory replication failed, was late or was stopped to protect the directory.</summary>
public sealed class ADReplicationProblem : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1311, 1388, 1864, 1925, 1988, 2042, 2087, 2088, 2095 };
    /// <inheritdoc />
    public override string LogName => "Directory Service";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-ActiveDirectory_DomainService", "NTDS Replication", "NTDS KCC" };
    /// <inheritdoc />
    public override EventType Type => EventType.ADReplicationProblem;

    /// <summary>NoRoute, LingeringObject, NotReplicated, LinkFailed, OfflineTooLong, NameNotResolved or RolledBack.</summary>
    public string Problem;
    /// <summary>Other domain controller, as the event names it.</summary>
    public string Partner;
    /// <summary>DNS name that failed.</summary>
    public string PartnerDnsName;
    /// <summary>Directory partition.</summary>
    public string Partition;
    /// <summary>Object that should have been deleted.</summary>
    public string ObjectName;
    /// <summary>Last successful replication, as Windows writes it.</summary>
    public string LastSuccess;
    /// <summary>Domain controllers that didn't replicate for longer than the reporting interval.</summary>
    public long? LatePartners;
    /// <summary>Days after which deleted objects are forgotten.</summary>
    public long? TombstoneLifetimeDays;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text in the language of the computer.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ADReplicationProblem(EventObject source) : base(source, nameof(ADReplicationProblem)) {
        Problem = source.Id switch { 1311 => "NoRoute", 1388 or 1988 => "LingeringObject", 1864 => "NotReplicated", 1925 => "LinkFailed", 2042 => "OfflineTooLong", 2087 or 2088 => "NameNotResolved", 2095 => "RolledBack", _ => string.Empty };
        Partner = PartnerField(source.Id) is { } partner ? Value(partner) : string.Empty;
        PartnerDnsName = source.Id switch { 1925 or 2087 or 2088 => Value("NoNameA1"), _ => string.Empty };
        Partition = source.Id switch { 1311 or 1864 or 1925 => Value("NoNameA0"), 1388 => Value("NoNameA2"), 2095 => Value("NoNameA1"), _ => string.Empty };
        ObjectName = source.Id switch { 1388 => Value("NoNameA0"), 1988 => Value("NoNameA1"), _ => string.Empty };
        LastSuccess = source.Id == 2042 ? Value("NoNameA0") : string.Empty;
        LatePartners = source.Id == 1864 ? Number("NoNameA1") : null;
        TombstoneLifetimeDays = source.Id switch { 1864 => Number("NoNameA6"), 2042 => Number("NoNameA3"), _ => null };
        ErrorCode = source.Id switch { 1925 => Value("NoNameA5"), 2087 or 2088 => Value("NoNameA2"), _ => string.Empty };
        Error = source.Id switch { 1925 => Value("NoNameA2"), 2087 or 2088 => Value("NoNameA3"), _ => string.Empty };
    }

    /// <summary>The field that names the other domain controller. Its place depends on the event.</summary>
    internal static string? PartnerField(int eventId) => eventId switch {
        1388 or 1925 => "NoNameA3",
        1988 or 2087 or 2088 or 2095 => "NoNameA0",
        2042 => "NoNameA2",
        _ => null
    };

    /// <summary>Says whether the event is about this domain controller. Events use its short name, its DNS name or an alias.</summary>
    public bool Concerns(string domainController) {
        if (string.IsNullOrWhiteSpace(domainController)) { return false; }
        string shortName = domainController.Split('.')[0];
        // The partner can be a name, a DNS name or a directory path such as CN=NTDS Settings,CN=DC02,CN=Servers.
        return new[] { ServerName(Partner), PartnerDnsName }
            .Any(part => part.Equals(domainController, StringComparison.OrdinalIgnoreCase) || part.Equals(shortName, StringComparison.OrdinalIgnoreCase)
                || domainController.IndexOf('.') < 0 && part.StartsWith(shortName + ".", StringComparison.OrdinalIgnoreCase));
    }

    // A path goes on with the site and the domain, which can have the name of another domain controller.
    internal static string ServerName(string partner) => partner.Split(',').Select(static part => part.Trim())
        .Select(static part => part.StartsWith("CN=", StringComparison.OrdinalIgnoreCase) ? part.Substring(3) : part)
        .FirstOrDefault(static part => !part.StartsWith("NTDS Settings", StringComparison.OrdinalIgnoreCase)) ?? string.Empty;
}

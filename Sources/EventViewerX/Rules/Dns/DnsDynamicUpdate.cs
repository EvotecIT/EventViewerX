namespace EventViewerX.Rules.Dns;

/// <summary>A computer created or deleted a DNS record itself. There can be thousands of these.</summary>
public sealed class DnsDynamicUpdate : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 519, 520 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-DNSServer/Audit";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-DNSServer" };
    /// <inheritdoc />
    public override EventType Type => EventType.DnsDynamicUpdate;

    /// <summary>RecordCreated or RecordDeleted.</summary>
    public string Action;
    /// <summary>Name of the record.</summary>
    public string Name;
    /// <summary>Type of the record.</summary>
    public string RecordType;
    /// <summary>Zone that holds it.</summary>
    public string Zone;
    /// <summary>Address of the computer.</summary>
    public string ClientAddress;
    /// <summary>Content of the record. Addresses and names are readable; other types stay as Windows writes them.</summary>
    public string Data;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DnsDynamicUpdate(EventObject source) : base(source, nameof(DnsDynamicUpdate)) {
        Action = source.Id switch { 519 => "RecordCreated", 520 => "RecordDeleted", _ => string.Empty };
        Name = Value("NAME");
        RecordType = DnsRecordTypes.Name(Value("Type"));
        Zone = Value("Zone");
        ClientAddress = Value("Source");
        Data = DnsRecordTypes.Data(Value("Type"), Value("RDATA"));
    }
}

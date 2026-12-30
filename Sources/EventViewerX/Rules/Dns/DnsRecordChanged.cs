namespace EventViewerX.Rules.Dns;

/// <summary>A person or the DNS server created or deleted a DNS record.</summary>
public sealed class DnsRecordChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 515, 516, 517, 518, 521 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-DNSServer/Audit";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-DNSServer" };
    /// <inheritdoc />
    public override EventType Type => EventType.DnsRecordChanged;

    /// <summary>Account that did it. Windows records only its security identifier here, so other accounts than the system ones show that.</summary>
    public string Who;
    /// <summary>RecordCreated, RecordDeleted, RecordsDeleted, NameDeleted or Scavenged.</summary>
    public string Action;
    /// <summary>Name of the record.</summary>
    public string Name;
    /// <summary>Type of the record as Windows writes it.</summary>
    public string RecordType;
    /// <summary>Zone that holds it.</summary>
    public string Zone;
    /// <summary>Content of the record. Addresses and names are readable; other types stay as Windows writes them.</summary>
    public string Data;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DnsRecordChanged(EventObject source) : base(source, nameof(DnsRecordChanged)) {
        Who = SourceAccount();
        Action = source.Id switch { 515 => "RecordCreated", 516 => "RecordDeleted", 517 => "RecordsDeleted", 518 => "NameDeleted", 521 => "Scavenged", _ => string.Empty };
        Name = Value("NAME");
        RecordType = DnsRecordTypes.Name(Value("Type"));
        Zone = Value("Zone");
        Data = DnsRecordTypes.Data(Value("Type"), Value("RDATA"));
    }
}

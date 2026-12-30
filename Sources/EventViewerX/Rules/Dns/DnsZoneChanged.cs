namespace EventViewerX.Rules.Dns;

/// <summary>A DNS zone or delegation was created, changed or deleted.</summary>
public sealed class DnsZoneChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 512, 513, 514, 573 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-DNSServer/Audit";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-DNSServer" };
    /// <inheritdoc />
    public override EventType Type => EventType.DnsZoneChanged;

    /// <summary>Account that did it. Windows records only its security identifier here, so other accounts than the system ones show that.</summary>
    public string Who;
    /// <summary>ZoneCreated, ZoneDeleted, ZoneChanged or DelegationAdded.</summary>
    public string Action;
    /// <summary>Name of the zone.</summary>
    public string Zone;
    /// <summary>Setting that changed.</summary>
    public string Setting;
    /// <summary>New value, or the name server of a delegation.</summary>
    public string NewValue;
    /// <summary>Delegated zone.</summary>
    public string ChildZone;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DnsZoneChanged(EventObject source) : base(source, nameof(DnsZoneChanged)) {
        Who = SourceAccount();
        Action = source.Id switch { 512 => "ZoneCreated", 513 => "ZoneDeleted", 514 => "ZoneChanged", 573 => "DelegationAdded", _ => string.Empty };
        Zone = Value("Zone", "Name");
        Setting = Value("PropertyKey");
        NewValue = Value("NewValue", "NameServer");
        ChildZone = Value("ChildZone");
    }
}

namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>A trust, or a name that a forest trust routes, was added, changed or removed.</summary>
public sealed class TrustChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4706, 4707, 4716, 4865, 4866, 4867 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.TrustChanged;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>TrustCreated, TrustRemoved, TrustChanged, NameAdded, NameRemoved or NameChanged.</summary>
    public string Action;
    /// <summary>Domain or forest on the other side.</summary>
    public string TrustedDomain;
    /// <summary>Its security identifier.</summary>
    public string TrustedDomainSid;
    /// <summary>Inbound, Outbound or Bidirectional.</summary>
    public string Direction;
    /// <summary>WindowsNT, ActiveDirectory or Kerberos realm.</summary>
    public string TrustType;
    /// <summary>Trust attributes as a number.</summary>
    public string Attributes;
    /// <summary>State of SID filtering, as Windows writes it.</summary>
    public string SidFiltering;
    /// <summary>Routed name of events 4865 to 4867.</summary>
    public string Name;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public TrustChanged(EventObject source) : base(source, nameof(TrustChanged)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        Action = source.Id switch { 4706 => "TrustCreated", 4707 => "TrustRemoved", 4716 => "TrustChanged", 4865 => "NameAdded", 4866 => "NameRemoved", 4867 => "NameChanged", _ => string.Empty };
        TrustedDomain = Value("ForestRoot", "DomainName");
        TrustedDomainSid = Value("ForestRootSid", "DomainSid");
        Direction = Value("TdoDirection") switch { "0" => "Disabled", "1" => "Inbound", "2" => "Outbound", "3" => "Bidirectional", string other => other };
        TrustType = Value("TdoType") switch { "1" => "WindowsNT", "2" => "ActiveDirectory", "3" => "KerberosRealm", "4" => "DCE", string other => other };
        Attributes = Text("TdoAttributes");
        SidFiltering = Text("SidFilteringEnabled");
        Name = Text("TopLevelName", "DnsName");
    }
}

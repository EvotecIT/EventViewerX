namespace EventViewerX.Rules.Dns;

/// <summary>Forwarders, root hints or another setting of the DNS server were changed.</summary>
public sealed class DnsServerSettingChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 537, 540, 541 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-DNSServer/Audit";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-DNSServer" };
    /// <inheritdoc />
    public override EventType Type => EventType.DnsServerSettingChanged;

    /// <summary>Account that did it. Windows records only its security identifier here, so other accounts than the system ones show that.</summary>
    public string Who;
    /// <summary>Forwarders, RootHints or the name of the setting.</summary>
    public string Setting;
    /// <summary>New value.</summary>
    public string NewValue;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DnsServerSettingChanged(EventObject source) : base(source, nameof(DnsServerSettingChanged)) {
        Who = SourceAccount();
        Setting = source.Id switch { 537 => "Forwarders", 540 => "RootHints", _ => Value("Setting") };
        NewValue = Value("Forwarders", "NewValue");
    }
}

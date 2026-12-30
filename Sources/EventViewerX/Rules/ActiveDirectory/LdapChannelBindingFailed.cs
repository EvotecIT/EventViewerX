namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>An LDAPS client failed channel binding, or would fail once it is required.</summary>
public sealed class LdapChannelBindingFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 3039, 3074, 3075 };
    /// <inheritdoc />
    public override string LogName => "Directory Service";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-ActiveDirectory_DomainService" };
    /// <inheritdoc />
    public override EventType Type => EventType.LdapChannelBindingFailed;

    /// <summary>False when the domain controller only audits.</summary>
    public bool Rejected;
    /// <summary>Account that the client used.</summary>
    public string AccountName;
    /// <summary>Address of the client.</summary>
    public string RemoteIp;
    /// <summary>Whether the client supports it, when the event says so.</summary>
    public string SupportsChannelBinding;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public LdapChannelBindingFailed(EventObject source) : base(source, nameof(LdapChannelBindingFailed)) {
        Rejected = source.Id == 3039;
        AccountName = Value("NoNameA1", "ClientIdentity", "Identity");
        RemoteIp = ADLdapBindingDetails.ParseEndpoint(Value("NoNameA0", "ClientIPAddress", "ClientAddress")).ip;
        SupportsChannelBinding = source.Id == 3075 ? Value("NoNameA2") : string.Empty;
    }
}

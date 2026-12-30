namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>A computer or trust used, or was refused, a weak Netlogon connection.</summary>
public sealed class NetlogonWeakConnection : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 5827, 5828, 5829, 5830, 5831, 5838, 5839, 5840, 5841 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "NETLOGON" };
    /// <inheritdoc />
    public override EventType Type => EventType.NetlogonWeakConnection;

    /// <summary>NoSecureRpc, SigningOnly or Rc4.</summary>
    public string Weakness;
    /// <summary>Whether the connection was refused.</summary>
    public bool Denied;
    /// <summary>Computer account or trust.</summary>
    public string AccountName;
    /// <summary>Domain of the computer, or target of the trust.</summary>
    public string Domain;
    /// <summary>Operating system of the computer.</summary>
    public string OperatingSystem;
    /// <summary>Address of the client.</summary>
    public string ClientAddress;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public NetlogonWeakConnection(EventObject source) : base(source, nameof(NetlogonWeakConnection)) {
        Weakness = source.Id switch { 5838 or 5839 => "SigningOnly", 5840 or 5841 => "Rc4", _ => "NoSecureRpc" };
        Denied = IsDenied(source.Id);
        AccountName = Value(AccountField(source.Id));
        Domain = source.Id is 5828 or 5831 or 5839 ? Value("NoNameA2") : Value("NoNameA1");
        OperatingSystem = source.Id is 5827 or 5829 or 5830 or 5838 ? Value("NoNameA3") : string.Empty;
        ClientAddress = source.Id switch { 5828 or 5831 or 5839 or 5840 or 5841 => Value("NoNameA3"), 5838 => Value("NoNameA6"), _ => string.Empty };
    }

    internal static bool IsDenied(int eventId) => eventId is 5827 or 5828 or 5841;

    /// <summary>The field with the account. Events about trusts write the client in front of it.</summary>
    internal static string AccountField(int eventId) => eventId is 5828 or 5831 or 5839 ? "NoNameA1" : "NoNameA0";
}

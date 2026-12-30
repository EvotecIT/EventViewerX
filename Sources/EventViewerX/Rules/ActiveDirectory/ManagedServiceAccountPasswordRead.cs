namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>Somebody read the password of a group managed service account, or was refused.</summary>
public sealed class ManagedServiceAccountPasswordRead : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 2946, 2947 };
    /// <inheritdoc />
    public override string LogName => "Directory Service";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-ActiveDirectory_DomainService" };
    /// <inheritdoc />
    public override EventType Type => EventType.ManagedServiceAccountPasswordRead;

    /// <summary>Whether the password was returned.</summary>
    public bool Succeeded;
    /// <summary>Directory path of the managed account.</summary>
    public string ServiceAccount;
    /// <summary>Security identifier of the account that asked.</summary>
    public string CallerSid;
    /// <summary>Address of the computer that asked.</summary>
    public string ClientAddress;
    /// <summary>Error code of a refused request.</summary>
    public string ErrorCode;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ManagedServiceAccountPasswordRead(EventObject source) : base(source, nameof(ManagedServiceAccountPasswordRead)) {
        Succeeded = source.Id == 2946;
        ServiceAccount = Value("NoNameA0");
        CallerSid = Value("NoNameA1");
        ClientAddress = ADLdapBindingDetails.ParseEndpoint(Value("NoNameA2")).ip;
        ErrorCode = Value("NoNameA3");
    }
}

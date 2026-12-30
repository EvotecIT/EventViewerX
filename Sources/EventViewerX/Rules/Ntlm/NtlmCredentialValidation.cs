namespace EventViewerX.Rules.Ntlm;

/// <summary>A computer checked a user name and password with NTLM.</summary>
public sealed class NtlmCredentialValidation : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4776 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.NtlmCredentialValidation;

    /// <summary>Account that was checked.</summary>
    public string AccountName;
    /// <summary>Computer that the account used.</summary>
    public string Client;
    /// <summary>Result code. 0x0 means that the password was right.</summary>
    public string Status;
    /// <summary>Whether the password was right.</summary>
    public bool? Succeeded;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public NtlmCredentialValidation(EventObject source) : base(source, nameof(NtlmCredentialValidation)) {
        AccountName = Value("TargetUserName");
        Client = Text("Workstation").TrimStart('\\');
        Status = Value("Status");
        Succeeded = RuleHelpers.ParseCode(Status) is uint code ? code == 0 : null;
    }
}

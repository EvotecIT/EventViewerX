namespace EventViewerX.Rules.Ntlm;

/// <summary>NTLM was blocked by policy, or would be.</summary>
public sealed class NtlmRestriction : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4001, 4002, 4003, 4004, 4005, 4006, 4024, 4025, 8001, 8002, 8003, 8004, 8005, 8006 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-NTLM/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-NTLM", "Microsoft-Windows-Security-Netlogon" };
    /// <inheritdoc />
    public override EventType Type => EventType.NtlmRestriction;

    /// <summary>False when the policy only audits.</summary>
    public bool Blocked;
    /// <summary>Outgoing, Incoming, Domain or NTLMv1Credential.</summary>
    public string Scope;
    /// <summary>Account that signed in. Events 4002 and 8002 don't name it.</summary>
    public string AccountName;
    /// <summary>Computer that started the sign-in.</summary>
    public string Client;
    /// <summary>Server that was signed in to.</summary>
    public string Server;
    /// <summary>Program that used NTLM.</summary>
    public string ProcessName;
    /// <summary>Account that the program runs as, when the event names it.</summary>
    public string ProcessAccount;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public NtlmRestriction(EventObject source) : base(source, nameof(NtlmRestriction)) {
        Blocked = source.Id is <= 4006 or 4025;
        Scope = source.Id switch { 4001 or 8001 => "Outgoing", 4002 or 4003 or 8002 or 8003 => "Incoming", 4024 or 4025 => "NTLMv1Credential", _ => "Domain" };
        ProcessAccount = Account(Text("ClientUserName"), Text("ClientDomainName"));
        // An outgoing sign-in without other credentials uses the account of the program. The receiving side names only its own service.
        AccountName = Text("UserName") is { Length: > 0 } name ? Account(name, Text("DomainName")) : source.Id is 4002 or 8002 ? string.Empty : ProcessAccount;
        Client = source.Id is 4001 or 4024 or 4025 or 8001 ? source.ComputerName : Text("WorkstationName", "Workstation");
        Server = source.Id is 4002 or 4003 or 8002 or 8003 ? source.ComputerName : Text("SChannelName", "TargetName");
        ProcessName = Text("ProcessName");
    }
}

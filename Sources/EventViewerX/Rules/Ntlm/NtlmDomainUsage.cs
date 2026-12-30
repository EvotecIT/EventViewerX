namespace EventViewerX.Rules.Ntlm;

/// <summary>A domain controller checked an NTLM sign-in for a server or another domain.</summary>
public sealed class NtlmDomainUsage : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4030, 4031, 4032, 4033 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-NTLM/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Netlogon" };
    /// <inheritdoc />
    public override EventType Type => EventType.NtlmDomainUsage;

    /// <summary>Account that signed in.</summary>
    public string AccountName;
    /// <summary>Computer that the account used.</summary>
    public string Client;
    /// <summary>Server that asked the domain controller.</summary>
    public string Server;
    /// <summary>Address of the server.</summary>
    public string ServerAddress;
    /// <summary>Operating system of the server.</summary>
    public string ServerOperatingSystem;
    /// <summary>Domain controller that passed the request on.</summary>
    public string Forwarder;
    /// <summary>Address of that domain controller.</summary>
    public string ForwarderAddress;
    /// <summary>NTLMv1 or NTLMv2.</summary>
    public string NtlmVersion;
    /// <summary>Service that the client named.</summary>
    public string ServiceBinding;
    /// <summary>Whether the messages were protected against changes.</summary>
    public string MicStatus;
    /// <summary>Flags of the sign-in.</summary>
    public string Flags;
    /// <summary>Result code.</summary>
    public string Status;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public NtlmDomainUsage(EventObject source) : base(source, nameof(NtlmDomainUsage)) {
        AccountName = Account(Text("AccountName"), Text("AccountDomain"));
        Client = Text("AccountMachine");
        Server = Text("ServerName");
        ServerAddress = Text("ServerIP");
        ServerOperatingSystem = Text("ServerOS");
        Forwarder = Text("ForwarderName");
        ForwarderAddress = Text("ForwarderIP");
        NtlmVersion = Value("NtlmVersion");
        ServiceBinding = Text("ServiceBinding");
        MicStatus = Text("Mic Status");
        Flags = Text("AvFlagsStr");
        Status = Text("Status");
    }
}

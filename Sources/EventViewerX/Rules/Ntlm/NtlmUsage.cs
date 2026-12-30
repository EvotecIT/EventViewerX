namespace EventViewerX.Rules.Ntlm;

/// <summary>A computer used NTLM to sign in to another one, or accepted such a sign-in. Says which program did it and whether the session was signed.</summary>
/// <remarks>Windows 11 24H2 and Windows Server 2025 write these events. Windows Server 2019 and 2022 need an update.</remarks>
public sealed class NtlmUsage : ProviderEventRule {
    private const uint UnsupportedFunction = 0x80090302;
    private const string NullSession = "11";

    /// <inheritdoc />
    public override List<int> EventIds => new() { 4020, 4021, 4022, 4023 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-NTLM/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-NTLM" };
    /// <inheritdoc />
    public override EventType Type => EventType.NtlmUsage;

    /// <summary>True on the computer that accepted the sign-in, false on the one that started it.</summary>
    public bool Inbound;
    /// <summary>Account that signed in.</summary>
    public string AccountName;
    /// <summary>Program that used NTLM.</summary>
    public string ProcessName;
    /// <summary>The other computer, as the event names it. Empty when Windows didn't get its name.</summary>
    public string Peer;
    /// <summary>Address of the other computer.</summary>
    public string PeerAddress;
    /// <summary>Computer that started the sign-in: the other one for incoming sign-ins, this one for outgoing sign-ins.</summary>
    public string Workstation;
    /// <summary>True when an outgoing sign-in got no name for the other computer or its domain. Some proxies and appliances don't send one.</summary>
    public bool TargetNameMissing;
    /// <summary>Domain of the other computer, for outgoing sign-ins.</summary>
    public string TargetDomain;
    /// <summary>Service that was asked for, for outgoing sign-ins.</summary>
    public string TargetService;
    /// <summary>Why Windows used NTLM instead of Kerberos, in the language of the computer.</summary>
    public string Reason;
    /// <summary>NTLMv1 or NTLMv2.</summary>
    public string NtlmVersion;
    /// <summary>Whether the session was protected by signing.</summary>
    public NtlmSigningEvidence Signing;
    /// <summary>What both sides agreed on, when the event has a readable value.</summary>
    public NtlmNegotiateFlags? NegotiatedFlags;
    /// <summary>State of the session key, as Windows writes it.</summary>
    public string SessionKeyStatus;
    /// <summary>State of channel binding, as Windows writes it.</summary>
    public string ChannelBindingStatus;
    /// <summary>Result code of an incoming sign-in.</summary>
    public string Status;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public NtlmUsage(EventObject source) : base(source, nameof(NtlmUsage)) {
        Inbound = source.Id is 4022 or 4023;
        AccountName = Account(Text("Username"), Text("DomainName"));
        ProcessName = Text("ProcessName");
        Peer = Inbound ? Text("RemoteClientMachine") : Target("TargetMachine");
        PeerAddress = Inbound ? Text("ClientIP") : Text("TargetIP");
        TargetDomain = Inbound ? string.Empty : Target("TargetDomain");
        Workstation = Inbound ? Peer : Text("Hostname") is { Length: > 0 } name ? name : Computer;
        TargetNameMissing = !Inbound && (NotFound(Text("TargetMachine")) || NotFound(Text("TargetDomain")));
        TargetService = Text("TargetService");
        Reason = Value("NtlmUsageReason");
        NtlmVersion = Value("NtlmVersion");
        NegotiatedFlags = (NtlmNegotiateFlags?)RuleHelpers.ParseCode(Value("NegotiatedFlags"));
        SessionKeyStatus = Value("SessionKeyStatus");
        ChannelBindingStatus = Text("ChannelBindingStatus");
        Status = Value("Status");
        Signing = ReadSigning();
    }

    /// <summary>Whether the session had no protection, or was refused in a way that fits required signing.</summary>
    public bool Unsigned => Signing is NtlmSigningEvidence.SignMissing or NtlmSigningEvidence.SignPlaceholder
        or NtlmSigningEvidence.Incomplete or NtlmSigningEvidence.UnsupportedFunction;

    // Windows writes this when the other computer didn't tell its name.
    private static bool NotFound(string value) => value.Equals("Not Found", StringComparison.OrdinalIgnoreCase);
    private string Target(string key) => Text(key) is var value && NotFound(value) ? string.Empty : value;

    private NtlmSigningEvidence ReadSigning() {
        uint? status = RuleHelpers.ParseCode(Status);
        if (!Inbound && Value("NtlmUsageId") == NullSession) { return NtlmSigningEvidence.Anonymous; }
        if (Inbound && status == UnsupportedFunction) { return NtlmSigningEvidence.UnsupportedFunction; }
        if (Inbound && status > 0) { return NtlmSigningEvidence.AuthenticationFailed; }
        if (NegotiatedFlags is not { } flags || Inbound && status == null) { return NtlmSigningEvidence.Unknown; }
        if ((flags & NtlmNegotiateFlags.Sign) == 0) {
            return (flags & NtlmNegotiateFlags.AlwaysSign) != 0 ? NtlmSigningEvidence.SignPlaceholder : NtlmSigningEvidence.SignMissing;
        }
        if ((flags & NtlmNegotiateFlags.KeyExchange) == 0 || SessionKeyStatus.Equals("Missing", StringComparison.OrdinalIgnoreCase)) {
            return NtlmSigningEvidence.Incomplete;
        }
        return SessionKeyStatus.Equals("Present", StringComparison.OrdinalIgnoreCase) ? NtlmSigningEvidence.Signed : NtlmSigningEvidence.Unknown;
    }
}

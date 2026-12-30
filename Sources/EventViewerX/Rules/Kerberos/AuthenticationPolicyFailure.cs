namespace EventViewerX.Rules.Kerberos;

/// <summary>A sign-in was refused by an authentication policy or because the account is a protected user.</summary>
public sealed class AuthenticationPolicyFailure : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4820, 4821, 4822, 4823, 4824 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.AuthenticationPolicyFailure;

    /// <summary>DeviceNotAllowed, ServiceNotAllowed, ProtectedUserNtlm, PolicyNtlm or ProtectedUserKerberos.</summary>
    public string Reason;
    /// <summary>Account that tried to sign in.</summary>
    public string AccountAffected;
    /// <summary>Computer that was used.</summary>
    public string Device;
    /// <summary>Address of the client.</summary>
    public string IpAddress;
    /// <summary>Service that was asked for.</summary>
    public string ServiceName;
    /// <summary>Authentication policy.</summary>
    public string PolicyName;
    /// <summary>Authentication policy silo.</summary>
    public string SiloName;
    /// <summary>Result code.</summary>
    public string Status;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public AuthenticationPolicyFailure(EventObject source) : base(source, nameof(AuthenticationPolicyFailure)) {
        Reason = source.Id switch { 4820 => "DeviceNotAllowed", 4821 => "ServiceNotAllowed", 4822 => "ProtectedUserNtlm", 4823 => "PolicyNtlm", 4824 => "ProtectedUserKerberos", _ => string.Empty };
        AccountAffected = Account(Text("TargetUserName", "AccountName"), Text("TargetDomainName"));
        Device = Text("DeviceName");
        IpAddress = Text("IpAddress");
        ServiceName = Text("ServiceName");
        PolicyName = Text("PolicyName");
        SiloName = Text("SiloName");
        Status = Value("Status");
    }
}

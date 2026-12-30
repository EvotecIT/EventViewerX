namespace EventViewerX.Rules.Kerberos;

/// <summary>A certificate was used to sign in but doesn't prove safely which account it belongs to.</summary>
public sealed class KerberosCertificateMappingProblem : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 39, 40, 41 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Kerberos-Key-Distribution-Center", "Kdcsvc" };
    /// <inheritdoc />
    public override EventType Type => EventType.KerberosCertificateMappingProblem;

    /// <summary>WeakMapping, OlderThanAccount or WrongSid.</summary>
    public string Problem;
    /// <summary>Account of the sign-in.</summary>
    public string AccountAffected;
    /// <summary>Subject of the certificate.</summary>
    public string Subject;
    /// <summary>Issuer of the certificate.</summary>
    public string Issuer;
    /// <summary>Serial number of the certificate.</summary>
    public string SerialNumber;
    /// <summary>Thumbprint of the certificate.</summary>
    public string Thumbprint;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public KerberosCertificateMappingProblem(EventObject source) : base(source, nameof(KerberosCertificateMappingProblem)) {
        Problem = source.Id switch { 39 => "WeakMapping", 40 => "OlderThanAccount", 41 => "WrongSid", _ => string.Empty };
        AccountAffected = Value("AccountName", "NoNameA0");
        Subject = Value("Subject", source.Id == 41 ? "NoNameA2" : "NoNameA1");
        Issuer = Value("Issuer", source.Id == 41 ? "NoNameA3" : "NoNameA2");
        SerialNumber = Value("SerialNumber", source.Id == 41 ? "NoNameA4" : "NoNameA3");
        Thumbprint = Value("Thumbprint", source.Id == 41 ? "NoNameA5" : "NoNameA4");
    }
}

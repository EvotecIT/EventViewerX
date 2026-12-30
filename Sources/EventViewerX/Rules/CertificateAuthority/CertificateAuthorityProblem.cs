namespace EventViewerX.Rules.CertificateAuthority;

/// <summary>A certification authority couldn't start or publish its revocation list.</summary>
public sealed class CertificateAuthorityProblem : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 58, 65, 66, 74, 75, 100, 130 };
    /// <inheritdoc />
    public override string LogName => "Application";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-CertificationAuthority" };
    /// <inheritdoc />
    public override EventType Type => EventType.CertificateAuthorityProblem;

    /// <summary>CertificateExpired, RevocationListNotPublished, RevocationListNotCreated or NotStarted.</summary>
    public string Problem;
    /// <summary>Name of the certification authority.</summary>
    public string AuthorityName;
    /// <summary>Address where the list should be.</summary>
    public string Location;
    /// <summary>Error text or code.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public CertificateAuthorityProblem(EventObject source) : base(source, nameof(CertificateAuthorityProblem)) {
        Problem = source.Id switch { 58 => "CertificateExpired", 100 => "NotStarted", 130 => "RevocationListNotCreated", _ => "RevocationListNotPublished" };
        AuthorityName = Value("CACommonName");
        Location = Value("URL");
        Error = Value("ErrorMessageText", "ErrorCode");
    }
}

namespace EventViewerX.Rules.CertificateAuthority;

/// <summary>A certificate was revoked.</summary>
public sealed class CertificateRevoked : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4870 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.CertificateRevoked;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>Serial number of the certificate.</summary>
    public string SerialNumber;
    /// <summary>Reason for the revocation.</summary>
    public string Reason;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public CertificateRevoked(EventObject source) : base(source, nameof(CertificateRevoked)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        SerialNumber = Value("CertificateSerialNumber");
        Reason = Value("RevocationReason") switch { "0" => "Unspecified", "1" => "KeyCompromise", "2" => "CACompromise", "3" => "AffiliationChanged", "4" => "Superseded", "5" => "CessationOfOperation", "6" => "CertificateHold", "8" => "RemovedFromHold", string other => other };
    }
}

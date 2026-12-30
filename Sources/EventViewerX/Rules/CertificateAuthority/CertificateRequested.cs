namespace EventViewerX.Rules.CertificateAuthority;

/// <summary>A certificate was requested, or the request was denied. CertificateIssued has the issued ones.</summary>
public sealed class CertificateRequested : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4886, 4888 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.CertificateRequested;

    /// <summary>Requested or Denied.</summary>
    public string Action;
    /// <summary>Account that asked.</summary>
    public string Requester;
    /// <summary>Number of the request.</summary>
    public string RequestId;
    /// <summary>Certificate template.</summary>
    public string CertificateTemplate;
    /// <summary>Subject that was asked for.</summary>
    public string Subject;
    /// <summary>Other names that were asked for.</summary>
    public string SubjectAlternativeName;
    /// <summary>Result code of a denied request.</summary>
    public string Disposition;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public CertificateRequested(EventObject source) : base(source, nameof(CertificateRequested)) {
        Action = source.Id switch { 4886 => "Requested", 4888 => "Denied", _ => string.Empty };
        Requester = Value("Requester");
        RequestId = Value("RequestId");
        CertificateTemplate = CertificateIssued.ReadTemplate(source);
        Subject = Value("Subject");
        SubjectAlternativeName = Value("SubjectAlternativeName");
        Disposition = Value("Disposition");
    }
}

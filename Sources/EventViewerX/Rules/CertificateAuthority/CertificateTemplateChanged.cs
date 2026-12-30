namespace EventViewerX.Rules.CertificateAuthority;

/// <summary>A certificate template or its permissions changed. The event doesn't name the account; the directory change does.</summary>
public sealed class CertificateTemplateChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4899, 4900 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.CertificateTemplateChanged;

    /// <summary>Settings or Permissions.</summary>
    public string Change;
    /// <summary>Name of the template.</summary>
    public string Template;
    /// <summary>Version of the template.</summary>
    public string TemplateVersion;
    /// <summary>Directory path of the template.</summary>
    public string TemplatePath;
    /// <summary>Domain controller that it was read from.</summary>
    public string DomainController;
    /// <summary>Settings before.</summary>
    public string OldSettings;
    /// <summary>Settings now.</summary>
    public string NewSettings;
    /// <summary>Permissions before.</summary>
    public string OldPermissions;
    /// <summary>Permissions now.</summary>
    public string NewPermissions;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public CertificateTemplateChanged(EventObject source) : base(source, nameof(CertificateTemplateChanged)) {
        Change = source.Id switch { 4899 => "Settings", 4900 => "Permissions", _ => string.Empty };
        Template = Value("TemplateInternalName");
        TemplateVersion = Value("TemplateVersion");
        TemplatePath = Value("TemplateDSObjectFQDN");
        DomainController = Value("DCDNSName");
        OldSettings = Value("OldTemplateContent");
        NewSettings = Value("NewTemplateContent");
        OldPermissions = Value("OldSecurityDescriptor");
        NewPermissions = Value("NewSecurityDescriptor");
    }
}

namespace EventViewerX.Rules.CertificateAuthority;

/// <summary>Permissions, auditing or settings of a certification authority were changed, or its records deleted.</summary>
public sealed class CertificateAuthorityChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4882, 4885, 4890, 4891, 4892, 4896 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.CertificateAuthorityChanged;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>Permissions, AuditFilter, ManagerRestrictions, Setting, Property or RecordsDeleted.</summary>
    public string Change;
    /// <summary>Setting, property or table.</summary>
    public string Setting;
    /// <summary>New value, as Windows writes it.</summary>
    public string NewValue;
    /// <summary>Records that were deleted.</summary>
    public long? RowsDeleted;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public CertificateAuthorityChanged(EventObject source) : base(source, nameof(CertificateAuthorityChanged)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        Change = source.Id switch { 4882 => "Permissions", 4885 => "AuditFilter", 4890 => "ManagerRestrictions", 4891 => "Setting", 4892 => "Property", 4896 => "RecordsDeleted", _ => string.Empty };
        Setting = source.Id == 4891 ? string.Join("\\", new[] { Text("Node"), Text("Entry") }.Where(static part => part.Length > 0)) : Text("PropertyName", "TableId");
        NewValue = Value("SecuritySettings", "AuditFilter", "RestrictedPermissions", "Value", "PropertyValue");
        RowsDeleted = Number("RowsDeleted");
    }
}

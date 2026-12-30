namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>How many LDAPS sign-ins had no channel binding in the last 24 hours.</summary>
public sealed class LdapChannelBindingSummary : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 3040 };
    /// <inheritdoc />
    public override string LogName => "Directory Service";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-ActiveDirectory_DomainService" };
    /// <inheritdoc />
    public override EventType Type => EventType.LdapChannelBindingSummary;

    /// <summary>Sign-ins without protection.</summary>
    public long? UnprotectedBinds;
    /// <summary>Sign-ins whose token was wrong.</summary>
    public long? FailedValidations;
    /// <summary>Sign-ins by clients that don't support it.</summary>
    public long? UnsupportedClients;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public LdapChannelBindingSummary(EventObject source) : base(source, nameof(LdapChannelBindingSummary)) {
        UnprotectedBinds = Number("NoNameA0");
        FailedValidations = Number("NoNameA1");
        UnsupportedClients = Number("NoNameA2");
    }
}

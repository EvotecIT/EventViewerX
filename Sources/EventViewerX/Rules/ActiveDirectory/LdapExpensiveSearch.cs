namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>A client ran an LDAP search that cost the domain controller a lot of work.</summary>
public sealed class LdapExpensiveSearch : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1644 };
    /// <inheritdoc />
    public override string LogName => "Directory Service";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-ActiveDirectory_DomainService" };
    /// <inheritdoc />
    public override EventType Type => EventType.LdapExpensiveSearch;

    /// <summary>Address of the client.</summary>
    public string ClientAddress;
    /// <summary>Account that ran it.</summary>
    public string Who;
    /// <summary>Where the search started.</summary>
    public string StartingNode;
    /// <summary>LDAP filter.</summary>
    public string Filter;
    /// <summary>Objects that were checked.</summary>
    public long? VisitedEntries;
    /// <summary>Objects that were returned.</summary>
    public long? ReturnedEntries;
    /// <summary>Time that it took.</summary>
    public long? DurationMilliseconds;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public LdapExpensiveSearch(EventObject source) : base(source, nameof(LdapExpensiveSearch)) {
        ClientAddress = ADLdapBindingDetails.ParseEndpoint(Value("NoNameA4")).ip;
        Who = Value("NoNameA16");
        StartingNode = Value("NoNameA0");
        Filter = Value("NoNameA1");
        VisitedEntries = Number("NoNameA2");
        ReturnedEntries = Number("NoNameA3");
        DurationMilliseconds = Number("NoNameA14");
    }
}

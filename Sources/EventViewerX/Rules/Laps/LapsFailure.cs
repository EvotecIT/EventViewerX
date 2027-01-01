namespace EventViewerX.Rules.Laps;

/// <summary>Windows LAPS couldn't change or save a password, or blocked somebody else from changing it.</summary>
public sealed class LapsFailure : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 10005, 10006, 10011, 10012, 10013, 10017, 10019, 10025, 10026, 10027, 10028, 10031, 10032, 10033, 10034, 10035, 10036, 10037, 10038, 10040, 10043, 10048, 10056, 10057, 10059, 10060, 10061, 10062, 10063, 10064, 10065, 10066, 10067, 10072 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-LAPS/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-LAPS" };
    /// <inheritdoc />
    public override EventType Type => EventType.LapsFailure;

    /// <summary>Why it failed, as one stable word.</summary>
    public string Reason;
    /// <summary>Managed account, when the event names it.</summary>
    public string AccountName;
    /// <summary>Domain controller, when the event names it.</summary>
    public string DomainController;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Container on which the computer lacks the right to save its password.</summary>
    public string Container;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public LapsFailure(EventObject source) : base(source, nameof(LapsFailure)) {
        Reason = source.Id switch { 10005 => "PolicyFailed", 10006 => "DomainLevelTooLow", 10011 => "DirectoryQueryFailed", 10012 => "SchemaNotUpdated", 10013 => "AccountNotFound", 10017 or 10028 or 10059 => "NotSaved", 10019 or 10038 or 10043 => "PasswordNotSet", 10025 => "EntraNotFound", 10026 or 10032 => "EntraSignInFailed", 10027 => "PasswordRulesConflict", 10031 or 10040 => "ChangeBlocked", 10033 => "LegacyLapsInstalled", 10034 or 10035 or 10036 => "EncryptionPrincipalInvalid", 10037 or 10064 => "EncryptionDisabled", 10048 => "RetriesExhausted", 10056 => "NoDomainController", 10057 => "DomainControllerUnavailable", 10060 or 10062 => "WrongBackupDirectory", 10061 or 10063 => "WorkplaceJoined", 10065 or 10066 => "NoPermission", 10067 => "AccountDisabled", 10072 => "EncryptionFailed", _ => string.Empty };
        AccountName = source.Id is 10013 or 10019 or 10031 or 10038 or 10043 or 10067 ? Value("Data1") : string.Empty;
        DomainController = source.Id == 10057 ? Value("Data1") : string.Empty;
        Container = source.Id is 10065 or 10066 ? Value("Data1") : string.Empty;
        ErrorCode = source.Id switch { 10013 or 10057 => Value("Data2"), 10019 or 10032 or 10038 => Value("Data3"), 10005 or 10011 or 10017 or 10025 or 10026 or 10027 or 10028 or 10056 or 10059 or 10072 => Value("Data1"), 10043 => Value("Data4"), _ => string.Empty };
    }
}

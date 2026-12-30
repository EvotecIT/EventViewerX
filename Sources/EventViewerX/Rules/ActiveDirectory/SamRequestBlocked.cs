namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>Windows blocked a risky request to its account database, or would have.</summary>
public sealed class SamRequestBlocked : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 16965, 16968, 16990, 16991, 16998 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Directory-Services-SAM" };
    /// <inheritdoc />
    public override EventType Type => EventType.SamRequestBlocked;

    /// <summary>RemoteCallDenied, RemoteCallWouldBeDenied, WrongAccountType, WrongComputerName or ComputerAccountReuse.</summary>
    public string Reason;
    /// <summary>Account that was asked for.</summary>
    public string AccountName;
    /// <summary>Security identifier of the caller.</summary>
    public string CallerSid;
    /// <summary>Address of the caller.</summary>
    public string ClientAddress;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SamRequestBlocked(EventObject source) : base(source, nameof(SamRequestBlocked)) {
        Reason = source.Id switch { 16965 => "RemoteCallDenied", 16968 => "RemoteCallWouldBeDenied", 16990 => "WrongAccountType", 16991 => "WrongComputerName", 16998 => "ComputerAccountReuse", _ => string.Empty };
        AccountName = Value("Account name", "SamAccountName", "Computer Account SID:");
        CallerSid = Value("Client SID:", "Caller SID", "Client User Account SID:");
        ClientAddress = Value("Client Network Address:", "Caller address");
    }
}

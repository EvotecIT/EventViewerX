namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>
/// Handles user account lockout events (4740).
/// </summary>
public class ADUserLockouts : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4740 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.ADUserLockouts;

    /// <summary>Accepts account lockout events (4740).</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing");
    }
    /// <summary>Machine where the lockout occurred.</summary>
    public string Computer;
    /// <summary>Description of the action.</summary>
    public string Action;
    /// <summary>
    /// Caller computer name reported by the event (machine where bad-password attempts were observed).
    /// </summary>
    public string CallerComputerName;

    /// <summary>
    /// Back-compat alias for <see cref="CallerComputerName"/>.
    /// </summary>
    public string ComputerLockoutOn;
    /// <summary>Locked out account.</summary>
    public string UserAffected;
    /// <summary>User who performed the action.</summary>
    public string Who;
    /// <summary>Time of the lockout.</summary>
    public DateTime When;

    /// <summary>Initialises an account lockout wrapper from an event record.</summary>
    public ADUserLockouts(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ADUserLockouts";

        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.MessageSubject;

        // Windows stores the calling computer in TargetDomainName, which holds the account's domain in other events.
        CallerComputerName = SourceEvent.GetDataValueOrEmpty(KnownEventField.TargetDomainName).Trim();
        ComputerLockoutOn = CallerComputerName;

        // The event doesn't name the account's domain. It is the one of the domain controller that recorded the lockout.
        string domain = SourceEvent.GetDataValueOrEmpty(KnownEventField.SubjectDomainName).Trim();
        string account = SourceEvent.GetDataValueOrEmpty(KnownEventField.TargetUserName);
        UserAffected = domain.Length == 0 || account.Length == 0 ? account : domain + "\\" + account;

        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
    }
}



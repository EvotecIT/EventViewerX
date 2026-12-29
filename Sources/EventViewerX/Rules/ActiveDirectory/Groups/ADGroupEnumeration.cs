namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>
/// Active Directory Group Enumeration
/// 4798: A user's local group membership was enumerated
/// 4799: A security-enabled local group membership was enumerated
/// </summary>
public class ADGroupEnumeration : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4798, 4799 };

    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };

    /// <inheritdoc />
    public override EventType Type => EventType.ADGroupEnumeration;

    /// <summary>Accepts matching enumeration events without additional filtering.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing");
    }

    /// <summary>Domain controller where enumeration occurred.</summary>
    public string Computer;

    /// <summary>Short description of the enumeration action.</summary>
    public string Action;

    /// <summary>Group whose members were listed (4799).</summary>
    public string GroupName;

    /// <summary>SID of that group, which is the same for built-in groups in every language.</summary>
    public string GroupSid;

    /// <summary>User whose groups were listed (4798).</summary>
    public string UserAffected;

    /// <summary>Program that asked for the membership.</summary>
    public string ProcessName;

    /// <summary>Account performing the enumeration.</summary>
    public string Who;

    /// <summary>Time when enumeration happened.</summary>
    public DateTime When;

    /// <summary>Initialises a group enumeration wrapper from an event record.</summary>
    public ADGroupEnumeration(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ADGroupEnumeration";

        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.MessageSubject;

        string target = SourceEvent.GetTargetAccountOrEmpty();
        GroupName = SourceEvent.Id == 4799 ? target : string.Empty;
        GroupSid = SourceEvent.Id == 4799 ? SourceEvent.GetDataValueOrEmpty(KnownEventField.TargetSid) : string.Empty;
        UserAffected = SourceEvent.Id == 4799 ? string.Empty : target;

        ProcessName = SourceEvent.GetDataValueOrEmpty("CallerProcessName");

        // common fields
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
    }
}



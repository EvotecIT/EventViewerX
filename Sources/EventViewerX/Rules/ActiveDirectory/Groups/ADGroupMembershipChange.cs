namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>
/// Active Directory Group Membership Changes
/// 4728: A member was added to a security-enabled global group
/// 4729: A member was removed from a security-enabled global group
/// 4732: A member was added to a security-enabled local group
/// 4733: A member was removed from a security-enabled local group
/// 4746: A member was added to a local distribution group
/// 4747: A member was removed from a local distribution group
/// 4751: A member was added to a global distribution group
/// 4752: A member was removed from a global distribution group
/// 4756: A member was added to a security-enabled universal group
/// 4757: A member was removed from a security-enabled universal group
/// 4761: A member was added to a universal distribution group
/// 4762: A member was removed from a universal distribution group
/// 4785: A member was added to a basic application group
/// 4786: A member was removed from a basic application group
/// 4787: An account was added to those that a basic application group excludes
/// 4788: An account was removed from those that a basic application group excludes
/// </summary>
public class ADGroupMembershipChange : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4728, 4729, 4732, 4733, 4746, 4747, 4751, 4752, 4756, 4757, 4761, 4762, 4785, 4786, 4787, 4788 };

    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };

    /// <inheritdoc />
    public override EventType Type => EventType.ADGroupMembershipChange;

    /// <summary>Handles all membership add/remove events in the Security log.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing");
    }

    /// <summary>Domain controller where the membership change was recorded.</summary>
    public string Computer;

    /// <summary>Action describing whether a member was added or removed.</summary>
    public string Action;

    /// <summary>MemberAdded, MemberRemoved, NonMemberAdded or NonMemberRemoved. A non-member is an account that an application group excludes.</summary>
    public string Change;

    /// <summary>Name of the group being modified.</summary>
    public string GroupName;

    /// <summary>SID of the group, which is the same for built-in groups in every language.</summary>
    public string GroupSid;

    /// <summary>Account that was added or removed, as Change says.</summary>
    public string MemberName;

    /// <summary>Account that executed the change.</summary>
    public string Who;

    /// <summary>Time at which the change occurred.</summary>
    public DateTime When;

    /// <summary>Initialises a group membership change wrapper from an event record.</summary>
    public ADGroupMembershipChange(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ADGroupMembershipChange";

        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.MessageSubject;
        Change = SourceEvent.Id switch {
            4787 => "NonMemberAdded",
            4788 => "NonMemberRemoved",
            4728 or 4732 or 4746 or 4751 or 4756 or 4761 or 4785 => "MemberAdded",
            4729 or 4733 or 4747 or 4752 or 4757 or 4762 or 4786 => "MemberRemoved",
            _ => string.Empty
        };

        GroupName = SourceEvent.GetTargetAccountOrEmpty();
        GroupSid = SourceEvent.GetDataValueOrEmpty(KnownEventField.TargetSid);
        // Windows records "-" for members without a name in the directory, such as local accounts.
        string member = SourceEvent.GetValueFromDataDictionary("MemberName").Trim();
        MemberName = member.Length > 0 && member != "-" ? member : SourceEvent.GetValueFromDataDictionary("MemberSid");

        // common fields
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
    }
}



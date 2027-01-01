namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>
/// Detailed audit information for group policy changes.
/// </summary>
public class ADGroupPolicyChangesDetailed : EventRuleBase {
    /// <inheritdoc />
    public override int MatchPriority => 100;

    /// <summary>Domain controller that emitted the event.</summary>
    public string Computer;

    /// <summary>Short description of the change.</summary>
    public string Action;

    /// <summary>LDAP object class (expected <c>groupPolicyContainer</c>).</summary>
    public string ObjectClass;

    /// <summary>Operation type translated to text.</summary>
    public string OperationType;

    /// <summary>Account performing the modification.</summary>
    public string Who;

    /// <summary>Timestamp of the change.</summary>
    public DateTime When;

    /// <summary>Distinguished name of the affected GPO.</summary>
    public string GpoName;

    /// <summary>LDAP display name of the changed attribute.</summary>
    public string AttributeLDAPDisplayName;

    /// <summary>Value that was added or deleted, as OperationType says, or the new distinguished name after a move. Windows records a replaced value as two events, one for the old and one for the new value.</summary>
    public string AttributeValue;

    /// <inheritdoc />
    public override List<int> EventIds => new() { 5136, 5137, 5139, 5141 };

    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };

    /// <inheritdoc />
    public override EventType Type => EventType.ADGroupPolicyChangesDetailed;

    /// <summary>Handles only events where the object class is a group policy container.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return eventObject.TryGetDataValue("ObjectClass", out var objectClass) &&
               objectClass.Equals("groupPolicyContainer", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Initialises a detailed GPO change wrapper from an event record.</summary>
    public ADGroupPolicyChangesDetailed(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ADGroupPolicyChangesDetailed";
        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.MessageSubject;
        ObjectClass = SourceEvent.GetValueFromDataDictionary("ObjectClass");
        OperationType = ConvertFromOperationType(SourceEvent.GetDataValueOrEmpty("OperationType"));
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
        GpoName = ValueWhenMoved(SourceEvent.GetValueFromDataDictionary("ObjectDN"), "OldObjectDN");
        AttributeLDAPDisplayName = SourceEvent.GetValueFromDataDictionary("AttributeLDAPDisplayName");
        AttributeValue = ValueWhenMoved(SourceEvent.GetValueFromDataDictionary("AttributeValue"), "NewObjectDN");
    }
}




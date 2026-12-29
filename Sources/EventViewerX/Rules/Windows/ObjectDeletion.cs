namespace EventViewerX.Rules.Windows;

/// <summary>
/// Object deleted
/// 4660: An object was deleted
/// </summary>
public class ObjectDeletion : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4660 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.ObjectDeletion;

    /// <summary>Accepts object deletion events (4660) in the Security log.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "Microsoft-Windows-Security-Auditing");
    }
    /// <summary>Machine where the object was deleted.</summary>
    public string Computer;
    /// <summary>
    /// Path of the deleted object. Windows doesn't record it in 4660, so it is usually empty. Event 4663 with the same
    /// <see cref="HandleId"/> and computer has it.
    /// </summary>
    public string Path;
    /// <summary>Handle through which the object was deleted.</summary>
    public string HandleId;
    /// <summary>Program that deleted the object.</summary>
    public string ProcessName;
    /// <summary>Account that performed the deletion.</summary>
    public string Who;
    /// <summary>Event timestamp.</summary>
    public DateTime When;

    /// <summary>Initialises an object deletion wrapper from an event record.</summary>
    public ObjectDeletion(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;
        TypeName = "ObjectDeletion";
        Computer = SourceEvent.ComputerName;
        Path = SourceEvent.GetValueFromDataDictionary("ObjectName");
        HandleId = SourceEvent.GetDataValueOrEmpty("HandleId");
        ProcessName = SourceEvent.GetDataValueOrEmpty(KnownEventField.ProcessName);
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        When = SourceEvent.TimeCreated;
    }
}




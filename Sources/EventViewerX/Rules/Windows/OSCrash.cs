namespace EventViewerX.Rules.Windows;

/// <summary>
/// Windows OS Crash
/// 6008: The previous system shutdown at time on date was unexpected.
/// </summary>
public class OSCrash : EventRuleBase {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 6008 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "EventLog", "Microsoft-Windows-Eventlog" };
    /// <inheritdoc />
    public override EventType Type => EventType.OSCrash;

    /// <summary>Accepts unexpected shutdown events from the EventLog provider.</summary>
    public override bool CanHandle(EventObject eventObject) {
        return RuleHelpers.IsProvider(eventObject, "EventLog", "Microsoft-Windows-Eventlog");
    }
    /// <summary>Machine that experienced the crash.</summary>
    public string Computer;
    /// <summary>Description of the crash action.</summary>
    public string Action;
    /// <summary>Target object (machine name).</summary>
    public string ObjectAffected;
    /// <summary>Additional details from the event message.</summary>
    public string ActionDetails;
    /// <summary>When Windows last noted that it was running before the crash, in UTC. Null when the event doesn't say it in a usable form.</summary>
    public DateTime? ActionTimestampUtc;
    /// <summary>Crash timestamp in ISO-8601 format.</summary>
    public string ActionTimestampIso => ActionTimestampUtc?.ToString("o") ?? string.Empty;
    /// <summary>User field if available (often empty for system crashes).</summary>
    public string Who { get; set; } = string.Empty;
    /// <summary>The crash timestamp, or the time of the event when it is unknown.</summary>
    public DateTime When;

    /// <summary>Initialises an OS crash wrapper from an event record.</summary>
    public OSCrash(EventObject eventObject) : base(eventObject) {
        SourceEvent = eventObject;

        TypeName = "OSCrash";
        Computer = SourceEvent.ComputerName;
        Action = SourceEvent.GetValueFromDataDictionary("EventAction");
        ObjectAffected = SourceEvent.MachineName;
        ActionDetails = SourceEvent.MessageSubject;
        ActionTimestampUtc = RuleHelpers.ReadLastRunning(SourceEvent);

        When = ActionTimestampUtc?.ToLocalTime() ?? SourceEvent.TimeCreated;

        if (string.IsNullOrWhiteSpace(Action)) {
            Action = "Unexpected system shutdown";
        }
    }
}

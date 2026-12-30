namespace EventViewerX.Rules.Windows;

/// <summary>A scheduled task didn't start, or one of its actions failed.</summary>
public sealed class ScheduledTaskFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 101, 103, 202, 203 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-TaskScheduler/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-TaskScheduler" };
    /// <inheritdoc />
    public override EventType Type => EventType.ScheduledTaskFailed;

    /// <summary>Path of the task.</summary>
    public string TaskName;
    /// <summary>StartFailed, ActionFailed or ActionLaunchFailed.</summary>
    public string FailureKind;
    /// <summary>Program that the task runs.</summary>
    public string ActionName;
    /// <summary>Account of the task, when the event names it.</summary>
    public string RunAs;
    /// <summary>Error code.</summary>
    public string ResultCode;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ScheduledTaskFailed(EventObject source) : base(source, nameof(ScheduledTaskFailed)) {
        TaskName = Value("TaskName");
        FailureKind = source.Id switch { 101 or 103 => "StartFailed", 202 => "ActionFailed", 203 => "ActionLaunchFailed", _ => string.Empty };
        ActionName = Value("ActionName");
        RunAs = Value("UserContext");
        ResultCode = Value("ResultCode");
    }
}

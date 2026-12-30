namespace EventViewerX.Rules.Windows;

/// <summary>A scheduled task didn't start, or one of its actions failed or ended with an error code.</summary>
public sealed class ScheduledTaskFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 101, 103, 201, 202, 203 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-TaskScheduler/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-TaskScheduler" };
    /// <inheritdoc />
    public override EventType Type => EventType.ScheduledTaskFailed;

    /// <summary>Path of the task.</summary>
    public string TaskName;
    /// <summary>StartFailed, ActionFailed, ActionLaunchFailed or ErrorCode, when the program ran and returned a code other than 0.</summary>
    public string FailureKind;
    /// <summary>Program that the task runs.</summary>
    public string ActionName;
    /// <summary>Account of the task, when the event names it.</summary>
    public string RunAs;
    /// <summary>Error code, or the code that the program returned.</summary>
    public string ResultCode;

    /// <summary>Windows writes event 201 for every action that ends. Only the ones with a code other than 0 belong here.</summary>
    public override bool CanHandle(EventObject source) => base.CanHandle(source) &&
        (source.Id != 201 || RuleHelpers.ParseCode(source.GetDataValueOrEmpty("ResultCode")) > 0);

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ScheduledTaskFailed(EventObject source) : base(source, nameof(ScheduledTaskFailed)) {
        TaskName = Value("TaskName");
        FailureKind = source.Id switch { 101 or 103 => "StartFailed", 201 => "ErrorCode", 202 => "ActionFailed", 203 => "ActionLaunchFailed", _ => string.Empty };
        ActionName = Value("ActionName");
        RunAs = Value("UserContext");
        ResultCode = Value("ResultCode");
    }
}

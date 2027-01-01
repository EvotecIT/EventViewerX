namespace EventViewerX.Rules.Windows;

/// <summary>Task Scheduler failed to start a task or to run one of its actions, or a program ended with a code other than 0. Tasks that it skipped because of their own conditions don't belong here.</summary>
public sealed class ScheduledTaskFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 101, 103, 126, 127, 130, 131, 133, 151, 201, 202, 203 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-TaskScheduler/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-TaskScheduler" };
    /// <inheritdoc />
    public override EventType Type => EventType.ScheduledTaskFailed;

    /// <summary>Path of the task.</summary>
    public string TaskName;
    /// <summary>StartFailed, ExecutionFailed, ShuttingDown, ServiceBusy, QueueFull, TooManyRunning, ActionFailed or ActionLaunchFailed.
    /// When the program ended by itself: ErrorCode for a code that Windows uses for errors, which start with 0x8 or 0xC, and NonzeroExitCode for
    /// any other, which doesn't have to be a failure. For example, robocopy returns 1 when it copied files.</summary>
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
        FailureKind = source.Id switch { 101 or 103 or 151 => "StartFailed", 126 => "ExecutionFailed", 127 => "ShuttingDown", 130 => "ServiceBusy", 131 => "QueueFull", 133 => "TooManyRunning",
            201 => RuleHelpers.ParseCode(Value("ResultCode")) >> 28 is 0x8 or 0xC ? "ErrorCode" : "NonzeroExitCode", 202 => "ActionFailed", 203 => "ActionLaunchFailed", _ => string.Empty };
        ActionName = Value("ActionName");
        RunAs = Value("UserContext", "UserName");
        ResultCode = Value("ResultCode");
    }
}

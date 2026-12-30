namespace EventViewerX.Rules.Windows;

/// <summary>A person or program asked Windows to restart or shut down.</summary>
public sealed class RestartRequested : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1074 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "User32" };
    /// <inheritdoc />
    public override EventType Type => EventType.RestartRequested;

    /// <summary>Account that asked for it.</summary>
    public string Who;
    /// <summary>Program that asked, with the computer it ran on.</summary>
    public string Process;
    /// <summary>Restart, power off or shutdown, in the language of the computer.</summary>
    public string Action;
    /// <summary>Reason in the language of the computer.</summary>
    public string Reason;
    /// <summary>Reason code, which is the same in every language.</summary>
    public string ReasonCode;
    /// <summary>Comment left by the person or program.</summary>
    public string Comment;
    /// <summary>Whether the reason was marked as planned.</summary>
    public bool? Planned;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public RestartRequested(EventObject source) : base(source, nameof(RestartRequested)) {
        Who = Value("param7", "NoNameA6");
        Process = Value("param1", "NoNameA0");
        Action = Value("param5", "NoNameA4");
        Reason = Value("param3", "NoNameA2");
        ReasonCode = Value("param4", "NoNameA3");
        Comment = Value("param6", "NoNameA5");
        Planned = RuleHelpers.ParseCode(ReasonCode) is uint code ? (code & 0x80000000) != 0 : null;
    }
}

namespace EventViewerX.Rules.Windows;

/// <summary>An attack surface reduction rule, controlled folder access or network protection blocked something, or would have.</summary>
public sealed class DefenderRuleTriggered : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1121, 1122, 1123, 1124, 1125, 1126, 1127, 1128 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Windows Defender/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Windows Defender" };
    /// <inheritdoc />
    public override EventType Type => EventType.DefenderRuleTriggered;

    /// <summary>AttackSurfaceReduction, ControlledFolderAccess or NetworkProtection.</summary>
    public string Protection;
    /// <summary>False when the rule only audits.</summary>
    public bool Blocked;
    /// <summary>Account that ran the program.</summary>
    public string Who;
    /// <summary>Program that was stopped.</summary>
    public string ProcessName;
    /// <summary>File, folder or address that it wanted.</summary>
    public string Target;
    /// <summary>Identifier of the rule.</summary>
    public string RuleId;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DefenderRuleTriggered(EventObject source) : base(source, nameof(DefenderRuleTriggered)) {
        Protection = source.Id switch { 1121 or 1122 => "AttackSurfaceReduction", 1125 or 1126 => "NetworkProtection", _ => "ControlledFolderAccess" };
        Blocked = source.Id is 1121 or 1123 or 1126 or 1127;
        Who = Value("User");
        ProcessName = Value("Process Name");
        Target = Value("Path", "Destination");
        RuleId = Value("ID");
    }
}

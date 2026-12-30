namespace EventViewerX.Rules.Laps;

/// <summary>Windows LAPS changed a managed password.</summary>
public sealed class LapsPasswordUpdated : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 10018, 10020, 10029, 10039, 10044 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-LAPS/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-LAPS" };
    /// <inheritdoc />
    public override EventType Type => EventType.LapsPasswordUpdated;

    /// <summary>ActiveDirectory, Entra, LocalAccount, RecoveryAccount or AfterUse.</summary>
    public string Target;
    /// <summary>Managed account.</summary>
    public string AccountName;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public LapsPasswordUpdated(EventObject source) : base(source, nameof(LapsPasswordUpdated)) {
        Target = source.Id switch { 10018 => "ActiveDirectory", 10020 => "LocalAccount", 10029 => "Entra", 10039 => "RecoveryAccount", 10044 => "AfterUse", _ => string.Empty };
        AccountName = Value("Data1");
    }
}

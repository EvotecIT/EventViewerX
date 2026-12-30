namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>Somebody tried to set the recovery (DSRM) password of a domain controller.</summary>
public sealed class DsrmPasswordChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4794 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.DsrmPasswordChanged;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>Computer that asked for it.</summary>
    public string Workstation;
    /// <summary>Result code. 0x0 means that it worked.</summary>
    public string Status;
    /// <summary>Whether it worked.</summary>
    public bool? Succeeded;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public DsrmPasswordChanged(EventObject source) : base(source, nameof(DsrmPasswordChanged)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        Workstation = Text("Workstation");
        Status = Value("Status");
        Succeeded = RuleHelpers.ParseCode(Status) is uint code ? code == 0 : null;
    }
}

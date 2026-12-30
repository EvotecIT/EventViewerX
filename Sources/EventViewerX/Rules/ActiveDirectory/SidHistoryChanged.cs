namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>SID history was added to an account, or the attempt failed. It gives the account the rights of another one.</summary>
public sealed class SidHistoryChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4765, 4766 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.SidHistoryChanged;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>Whether it was added.</summary>
    public bool Succeeded;
    /// <summary>Account that received it.</summary>
    public string AccountAffected;
    /// <summary>Account whose identity was added.</summary>
    public string SourceAccountName;
    /// <summary>Security identifier that was added.</summary>
    public string SourceSid;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SidHistoryChanged(EventObject source) : base(source, nameof(SidHistoryChanged)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        Succeeded = source.Id == 4765;
        AccountAffected = SourceEvent.GetTargetAccountOrEmpty();
        SourceAccountName = Value("SourceUserName");
        SourceSid = Text("SourceSid");
    }
}

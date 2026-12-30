namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>A directory partition wasn't backed up for too long.</summary>
public sealed class ADDatabaseNotBackedUp : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 2089 };
    /// <inheritdoc />
    public override string LogName => "Directory Service";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-ActiveDirectory_DomainService", "NTDS Replication" };
    /// <inheritdoc />
    public override EventType Type => EventType.ADDatabaseNotBackedUp;

    /// <summary>Directory partition.</summary>
    public string Partition;
    /// <summary>Days without a backup before Windows reports it.</summary>
    public long? LimitDays;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ADDatabaseNotBackedUp(EventObject source) : base(source, nameof(ADDatabaseNotBackedUp)) {
        Partition = Value("NoNameA0");
        LimitDays = Number("NoNameA1");
    }
}

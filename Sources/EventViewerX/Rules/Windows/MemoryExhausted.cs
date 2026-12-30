namespace EventViewerX.Rules.Windows;

/// <summary>Windows ran low on virtual memory and named the programs that used most of it.</summary>
public sealed class MemoryExhausted : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 2004 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Resource-Exhaustion-Detector" };
    /// <inheritdoc />
    public override EventType Type => EventType.MemoryExhausted;

    /// <summary>Memory that Windows can promise to programs.</summary>
    public long? CommitLimitBytes;
    /// <summary>Memory that was promised.</summary>
    public long? CommitChargeBytes;
    /// <summary>Program that used most.</summary>
    public string LargestProcess;
    /// <summary>Its process ID.</summary>
    public long? LargestProcessId;
    /// <summary>Memory that it used.</summary>
    public long? LargestProcessBytes;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public MemoryExhausted(EventObject source) : base(source, nameof(MemoryExhausted)) {
        CommitLimitBytes = Number("SystemCommitLimit");
        CommitChargeBytes = Number("SystemCommitCharge");
        LargestProcess = Value("ProcessName_1", "ProcessName1");
        LargestProcessId = Number("ProcessId_1", "ProcessId1");
        LargestProcessBytes = Number("CommitCharge_1", "CommitCharge1");
    }
}

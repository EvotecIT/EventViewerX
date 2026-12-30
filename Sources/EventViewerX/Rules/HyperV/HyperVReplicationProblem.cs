namespace EventViewerX.Rules.HyperV;

/// <summary>Hyper-V Replica couldn't copy the changes of a virtual machine, or stopped trying.</summary>
public sealed class HyperVReplicationProblem : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 32022, 32026, 32086, 32088, 32315, 32544, 32552, 33676, 33680 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Hyper-V-VMMS-Admin";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Hyper-V-VMMS" };
    /// <inheritdoc />
    public override EventType Type => EventType.HyperVReplicationProblem;

    /// <summary>Name of the virtual machine.</summary>
    public string VmName;
    /// <summary>Unique identifier of the virtual machine.</summary>
    public string VirtualMachineId;
    /// <summary>Failed, Suspended, SuspendedOnReplica, WillRetry, DiskChanged or Refused.</summary>
    public string Problem;
    /// <summary>Server that runs the virtual machine, when the event names it.</summary>
    public string PrimaryServer;
    /// <summary>Server that keeps the copy, when the event names it.</summary>
    public string ReplicaServer;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text in the language of the computer.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public HyperVReplicationProblem(EventObject source) : base(source, nameof(HyperVReplicationProblem)) {
        VmName = Value("VmName");
        VirtualMachineId = Value("VmId");
        Problem = source.Id switch { 32022 or 32026 or 33676 or 33680 => "Failed", 32086 => "Suspended", 32088 => "SuspendedOnReplica", 32315 => "WillRetry", 32544 => "DiskChanged", 32552 => "Refused", _ => string.Empty };
        PrimaryServer = source.Id is 33676 or 33680 ? Value("Parameter0") : string.Empty;
        ReplicaServer = source.Id is 33676 or 33680 ? Value("Parameter1") : string.Empty;
        ErrorCode = Value("ErrorCode");
        Error = Value("ErrorMessage");
    }
}

namespace EventViewerX.Rules.HyperV;

/// <summary>Hyper-V couldn't start a virtual machine, create a checkpoint or merge a disk, or a virtual machine ran out of disk space.</summary>
public sealed class HyperVOperationFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 15130, 16050, 16060, 18012, 19100 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Hyper-V-VMMS-Admin";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Hyper-V-VMMS" };
    /// <inheritdoc />
    public override EventType Type => EventType.HyperVOperationFailed;

    /// <summary>Name of the virtual machine.</summary>
    public string VmName;
    /// <summary>Unique identifier of the virtual machine.</summary>
    public string VirtualMachineId;
    /// <summary>StartFailed, DiskSpaceLow, PausedDiskFull, CheckpointFailed or DiskMergeFailed.</summary>
    public string Problem;
    /// <summary>Volume that is full.</summary>
    public string Volume;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text in the language of the computer.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public HyperVOperationFailed(EventObject source) : base(source, nameof(HyperVOperationFailed)) {
        VmName = Value("VmName");
        VirtualMachineId = Value("VmId");
        Problem = source.Id switch { 15130 => "StartFailed", 16050 => "DiskSpaceLow", 16060 => "PausedDiskFull", 18012 => "CheckpointFailed", 19100 => "DiskMergeFailed", _ => string.Empty };
        Volume = source.Id is 16050 or 16060 ? Value("Parameter0") : string.Empty;
        ErrorCode = Value("ErrorCode");
        Error = Value("ErrorMessage");
    }
}

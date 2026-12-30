namespace EventViewerX.Rules.HyperV;

/// <summary>A virtual machine crashed, couldn't start or was paused because of an error.</summary>
public sealed class HyperVVirtualMachineFailure : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 3122, 3450, 12030, 18524, 18539, 18560, 18590, 18602, 18604, 18606, 18610, 18617 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Hyper-V-Worker-Admin";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Hyper-V-Worker" };
    /// <inheritdoc />
    public override EventType Type => EventType.HyperVVirtualMachineFailure;

    /// <summary>Name of the virtual machine.</summary>
    public string VmName;
    /// <summary>Unique identifier of the virtual machine.</summary>
    public string VirtualMachineId;
    /// <summary>StartFailed, NotEnoughMemory, PausedByError, TripleFault, GuestCrashed, FirmwareFailed or WatchdogTimeout.</summary>
    public string Failure;
    /// <summary>Stop code of the guest, or the error of the host.</summary>
    public string ErrorCode;
    /// <summary>Error text, or what the guest reported.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public HyperVVirtualMachineFailure(EventObject source) : base(source, nameof(HyperVVirtualMachineFailure)) {
        VmName = Value("VmName");
        VirtualMachineId = Value("VmId");
        Failure = source.Id switch { 3122 => "NotEnoughMemory", 3450 or 12030 => "StartFailed", 18524 => "PausedByError", 18539 or 18560 => "TripleFault", 18590 or 18602 or 18604 or 18606 => "GuestCrashed", 18610 => "FirmwareFailed", 18617 => "WatchdogTimeout", _ => string.Empty };
        ErrorCode = Text("VmErrorCode0", "VmErrorCode", "ErrorCode");
        Error = Text("VmErrorMessage", "ErrorCodeString");
    }
}

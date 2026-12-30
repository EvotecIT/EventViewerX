namespace EventViewerX.Rules.HyperV;

/// <summary>A virtual machine was saved, restored, reset, paused, resumed or hibernated.</summary>
public sealed class HyperVVirtualMachineStateChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 18510, 18512, 18514, 18515, 18516, 18518, 18526, 18592, 18594, 18596, 18608 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Hyper-V-Worker-Admin";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Hyper-V-Worker" };
    /// <inheritdoc />
    public override EventType Type => EventType.HyperVVirtualMachineStateChanged;

    /// <summary>Name of the virtual machine.</summary>
    public string VmName;
    /// <summary>Unique identifier of the virtual machine.</summary>
    public string VirtualMachineId;
    /// <summary>Saved, Restored, Reset, ResetByGuest, Paused, Resumed or Hibernated.</summary>
    public string State;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public HyperVVirtualMachineStateChanged(EventObject source) : base(source, nameof(HyperVVirtualMachineStateChanged)) {
        VmName = Value("VmName");
        VirtualMachineId = Value("VmId");
        State = source.Id switch { 18510 or 18594 => "Saved", 18592 or 18596 => "Restored", 18512 => "Reset", 18514 or 18515 => "ResetByGuest", 18516 => "Paused", 18518 or 18526 => "Resumed", 18608 => "Hibernated", _ => string.Empty };
    }
}

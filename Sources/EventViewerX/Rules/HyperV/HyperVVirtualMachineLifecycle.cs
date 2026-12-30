namespace EventViewerX.Rules.HyperV;

/// <summary>A virtual machine was created or deleted.</summary>
public sealed class HyperVVirtualMachineLifecycle : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 13002, 13003 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Hyper-V-VMMS-Admin";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Hyper-V-VMMS" };
    /// <inheritdoc />
    public override EventType Type => EventType.HyperVVirtualMachineLifecycle;

    /// <summary>Name of the virtual machine.</summary>
    public string VmName;
    /// <summary>Unique identifier of the virtual machine.</summary>
    public string VirtualMachineId;
    /// <summary>Created or Deleted.</summary>
    public string Action;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public HyperVVirtualMachineLifecycle(EventObject source) : base(source, nameof(HyperVVirtualMachineLifecycle)) {
        VmName = Value("VmName");
        VirtualMachineId = Value("VmId");
        Action = source.Id switch { 13002 => "Created", 13003 => "Deleted", _ => string.Empty };
    }
}

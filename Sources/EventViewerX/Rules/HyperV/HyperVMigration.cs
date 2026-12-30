namespace EventViewerX.Rules.HyperV;

/// <summary>A virtual machine was moved to another host, or the move failed.</summary>
public sealed class HyperVMigration : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 20415, 20416, 20417, 20418, 21008, 21014, 21024, 21026 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-Hyper-V-VMMS-Admin";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Hyper-V-VMMS" };
    /// <inheritdoc />
    public override EventType Type => EventType.HyperVMigration;

    /// <summary>Name of the virtual machine.</summary>
    public string VmName;
    /// <summary>Unique identifier of the virtual machine.</summary>
    public string VirtualMachineId;
    /// <summary>Sent, SentOffline, Received, Failed or Canceled.</summary>
    public string Result;
    /// <summary>Address of the sending host, or the host where the move failed.</summary>
    public string PartnerHost;
    /// <summary>How long the virtual machine stood still, as Windows writes it.</summary>
    public string BlackoutSeconds;
    /// <summary>Error code.</summary>
    public string ErrorCode;
    /// <summary>Error text in the language of the computer.</summary>
    public string Error;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public HyperVMigration(EventObject source) : base(source, nameof(HyperVMigration)) {
        VmName = source.Id < 21000 ? Value("Parameter0") : Value("VmName");
        VirtualMachineId = source.Id < 21000 ? Value("Parameter1") : Value("VmId");
        Result = source.Id switch { 20415 or 20417 => "Sent", 20416 => "SentOffline", 20418 => "Received", 21014 => "Canceled", 21008 or 21024 or 21026 => "Failed", _ => string.Empty };
        PartnerHost = source.Id == 20418 ? Value("Parameter2") : source.Id is 21024 or 21026 ? Value("Parameter0") : string.Empty;
        BlackoutSeconds = source.Id is 20415 or 20417 ? Value("Parameter2") : string.Empty;
        ErrorCode = Value("ErrorCode");
        Error = Value("ErrorMessage");
    }
}

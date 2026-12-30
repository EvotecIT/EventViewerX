namespace EventViewerX.Rules.Windows;

/// <summary>A service or driver was installed.</summary>
public sealed class ServiceInstalled : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 7045 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Service Control Manager" };
    /// <inheritdoc />
    public override EventType Type => EventType.ServiceInstalled;

    /// <summary>Name of the service.</summary>
    public string ServiceName;
    /// <summary>Program or driver that it runs.</summary>
    public string ImagePath;
    /// <summary>User mode service or a kind of driver, in the language of the computer.</summary>
    public string ServiceType;
    /// <summary>How it starts, in the language of the computer.</summary>
    public string StartType;
    /// <summary>Account that it runs as. Drivers have none.</summary>
    public string ServiceAccount;
    /// <summary>Account that did it. Windows records only its security identifier here, so other accounts than the system ones show that.</summary>
    public string Who;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ServiceInstalled(EventObject source) : base(source, nameof(ServiceInstalled)) {
        ServiceName = Value("ServiceName", "param1");
        ImagePath = Value("ImagePath", "param2");
        ServiceType = Value("ServiceType", "param3");
        StartType = Value("StartType", "param4");
        ServiceAccount = Value("AccountName", "param5");
        Who = SourceAccount();
    }
}

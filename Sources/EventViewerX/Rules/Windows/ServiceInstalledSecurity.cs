namespace EventViewerX.Rules.Windows;

/// <summary>A service was installed, as recorded by Windows auditing.</summary>
public sealed class ServiceInstalledSecurity : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 4697 };
    /// <inheritdoc />
    public override string LogName => "Security";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-Security-Auditing" };
    /// <inheritdoc />
    public override EventType Type => EventType.ServiceInstalledSecurity;

    /// <summary>Account that did it.</summary>
    public string Who;
    /// <summary>Name of the service.</summary>
    public string ServiceName;
    /// <summary>Program that it runs.</summary>
    public string ImagePath;
    /// <summary>Kind of service, as Windows writes it.</summary>
    public string ServiceType;
    /// <summary>How it starts.</summary>
    public string StartType;
    /// <summary>Account that it runs as.</summary>
    public string ServiceAccount;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ServiceInstalledSecurity(EventObject source) : base(source, nameof(ServiceInstalledSecurity)) {
        Who = SourceEvent.GetSubjectAccountOrEmpty();
        ServiceName = Value("ServiceName");
        ImagePath = Value("ServiceFileName");
        ServiceType = Value("ServiceType");
        StartType = Value("ServiceStartType") switch { "0" => "Boot", "1" => "System", "2" => "Automatic", "3" => "Manual", "4" => "Disabled", string other => other };
        ServiceAccount = Value("ServiceAccount");
    }
}

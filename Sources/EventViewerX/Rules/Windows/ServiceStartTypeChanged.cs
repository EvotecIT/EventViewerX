namespace EventViewerX.Rules.Windows;

/// <summary>The way a service starts was changed.</summary>
public sealed class ServiceStartTypeChanged : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 7040 };
    /// <inheritdoc />
    public override string LogName => "System";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Service Control Manager" };
    /// <inheritdoc />
    public override EventType Type => EventType.ServiceStartTypeChanged;

    /// <summary>Display name of the service.</summary>
    public string ServiceName;
    /// <summary>Internal name of the service.</summary>
    public string InternalName;
    /// <summary>How it started before, in the language of the computer.</summary>
    public string OldStartType;
    /// <summary>How it starts now, in the language of the computer.</summary>
    public string NewStartType;
    /// <summary>Account that did it. Windows records only its security identifier here, so other accounts than the system ones show that.</summary>
    public string Who;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public ServiceStartTypeChanged(EventObject source) : base(source, nameof(ServiceStartTypeChanged)) {
        ServiceName = Value("param1");
        InternalName = Value("param4");
        OldStartType = Value("param2");
        NewStartType = Value("param3");
        Who = SourceAccount();
    }
}

namespace EventViewerX.Rules.Windows;

/// <summary>A remote desktop client gave a wrong user name or password.</summary>
public sealed class RemoteDesktopSignInFailed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 140 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-RemoteDesktopServices-RdpCoreTS/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-RemoteDesktopServices-RdpCoreTS" };
    /// <inheritdoc />
    public override EventType Type => EventType.RemoteDesktopSignInFailed;

    /// <summary>Address of the client.</summary>
    public string ClientAddress;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public RemoteDesktopSignInFailed(EventObject source) : base(source, nameof(RemoteDesktopSignInFailed)) {
        ClientAddress = Value("IPString");
    }
}

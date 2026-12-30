namespace EventViewerX.Rules.Windows;

/// <summary>A remote desktop client reached the sign-in step. This doesn't prove that the sign-in worked; RemoteDesktopSession does.</summary>
public sealed class RemoteDesktopConnection : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1149 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-TerminalServices-RemoteConnectionManager/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-TerminalServices-RemoteConnectionManager" };
    /// <inheritdoc />
    public override EventType Type => EventType.RemoteDesktopConnection;

    /// <summary>Account that the client gave.</summary>
    public string Who;
    /// <summary>Address of the client.</summary>
    public string ClientAddress;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public RemoteDesktopConnection(EventObject source) : base(source, nameof(RemoteDesktopConnection)) {
        Who = Account(Text("Param1"), Text("Param2"));
        ClientAddress = Value("Param3");
    }
}

namespace EventViewerX.Rules.Windows;

/// <summary>A person signed in to, left or came back to a session on this computer.</summary>
public sealed class RemoteDesktopSession : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 21, 23, 24, 25, 39, 40 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-TerminalServices-LocalSessionManager/Operational";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-TerminalServices-LocalSessionManager" };
    /// <inheritdoc />
    public override EventType Type => EventType.RemoteDesktopSession;

    /// <summary>SignedIn, SignedOut, Disconnected, Reconnected, DisconnectedBySession or DisconnectReason.</summary>
    public string Action;
    /// <summary>Account of the session. Events 39 and 40 don't name it.</summary>
    public string Who;
    /// <summary>Session number, which connects the events of one session.</summary>
    public long? SessionId;
    /// <summary>Address of the client. LOCAL means the console.</summary>
    public string ClientAddress;
    /// <summary>Reason code of event 40, or the session behind event 39.</summary>
    public string Reason;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public RemoteDesktopSession(EventObject source) : base(source, nameof(RemoteDesktopSession)) {
        Action = source.Id switch { 21 => "SignedIn", 23 => "SignedOut", 24 => "Disconnected", 25 => "Reconnected", 39 => "DisconnectedBySession", 40 => "DisconnectReason", _ => string.Empty };
        Who = Value("User");
        SessionId = Number("SessionID", "TargetSession", "Session");
        ClientAddress = Value("Address");
        Reason = Value("Reason", "Source");
    }
}

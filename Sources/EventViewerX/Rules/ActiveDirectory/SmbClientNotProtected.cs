namespace EventViewerX.Rules.ActiveDirectory;

/// <summary>A client connected to a share without support for SMB signing or encryption.</summary>
public sealed class SmbClientNotProtected : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 3021, 3022, 3027 };
    /// <inheritdoc />
    public override string LogName => "Microsoft-Windows-SMBServer/Audit";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-SMBServer" };
    /// <inheritdoc />
    public override EventType Type => EventType.SmbClientNotProtected;

    /// <summary>Signing, Encryption or Smb1Signing.</summary>
    public string Missing;
    /// <summary>Address or name of the client.</summary>
    public string ClientAddress;
    /// <summary>Account, when the event names it.</summary>
    public string Who;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public SmbClientNotProtected(EventObject source) : base(source, nameof(SmbClientNotProtected)) {
        Missing = source.Id switch { 3021 => "Signing", 3022 => "Encryption", 3027 => "Smb1Signing", _ => string.Empty };
        ClientAddress = Value("ClientName").TrimStart('\\');
        Who = Text("UserName");
    }
}

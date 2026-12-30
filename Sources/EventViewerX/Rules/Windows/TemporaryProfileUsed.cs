namespace EventViewerX.Rules.Windows;

/// <summary>A person was signed in with a temporary profile, so changes are lost at sign-out, or Windows set a profile aside that it couldn't load (ProfileBackedUp).</summary>
public sealed class TemporaryProfileUsed : ProviderEventRule {
    /// <inheritdoc />
    public override List<int> EventIds => new() { 1511, 1515, 1518 };
    /// <inheritdoc />
    public override string LogName => "Application";
    /// <inheritdoc />
    public override IReadOnlyList<string> ProviderNames => new[] { "Microsoft-Windows-User Profiles Service" };
    /// <inheritdoc />
    public override EventType Type => EventType.TemporaryProfileUsed;

    /// <summary>Account that did it. Windows records only its security identifier here, so other accounts than the system ones show that.</summary>
    public string Who;
    /// <summary>ProfileNotFound, ProfileBackedUp or ProfileNotCreated.</summary>
    public string Reason;

    /// <summary>Reads the fields from the event data, never from the localized message.</summary>
    public TemporaryProfileUsed(EventObject source) : base(source, nameof(TemporaryProfileUsed)) {
        Who = SourceAccount();
        Reason = source.Id switch { 1511 => "ProfileNotFound", 1515 => "ProfileBackedUp", 1518 => "ProfileNotCreated", _ => string.Empty };
    }
}

namespace EventViewerX;

/// <summary>Fully detached provider metadata suitable for C#, PowerShell, serialization, and caching.</summary>
public sealed class EventProviderMetadataSnapshot {
    private readonly Lazy<EventProviderDetails> _details;
    private readonly Lazy<(Uri? Link, string? Failure)> _helpLink;

    internal EventProviderMetadataSnapshot(string name, Func<EventProviderDetails> readDetails, Func<(Uri? Link, string? Failure)> readHelpLink) {
        Name = name;
        _details = new Lazy<EventProviderDetails>(readDetails);
        _helpLink = new Lazy<(Uri? Link, string? Failure)>(readHelpLink);
    }

    /// <summary>Provider name.</summary>
    public string Name { get; }
    /// <summary>Provider GUID.</summary>
    public Guid Id => _details.Value.Id;
    /// <summary>Localized display name.</summary>
    public string DisplayName => _details.Value.DisplayName;
    /// <summary>Message resource file path.</summary>
    public string MessageFilePath => _details.Value.MessageFilePath;
    /// <summary>General resource file path.</summary>
    public string ResourceFilePath => _details.Value.ResourceFilePath;
    /// <summary>Parameter resource file path.</summary>
    public string ParameterFilePath => _details.Value.ParameterFilePath;
    /// <summary>Provider help link, read when it is asked for the first time.</summary>
    public Uri? HelpLink => _helpLink.Value.Link;
    /// <summary>Channels linked by the provider manifest.</summary>
    public IReadOnlyList<EventProviderLogLink> LogLinks => _details.Value.LogLinks;
    /// <summary>Provider levels.</summary>
    public IReadOnlyList<EventProviderValue> Levels => _details.Value.Levels;
    /// <summary>Provider tasks.</summary>
    public IReadOnlyList<EventProviderValue> Tasks => _details.Value.Tasks;
    /// <summary>Provider opcodes.</summary>
    public IReadOnlyList<EventProviderValue> Opcodes => _details.Value.Opcodes;
    /// <summary>Provider keywords.</summary>
    public IReadOnlyList<EventProviderValue> Keywords => _details.Value.Keywords;
    /// <summary>Event definitions when IncludeEvents was requested.</summary>
    public IReadOnlyList<EventProviderEventMetadataSnapshot> Events => _details.Value.Events;
    /// <summary>Non-fatal metadata properties that could not be materialized. The help link is among them after somebody has asked for it.</summary>
    public IReadOnlyList<string> Diagnostics => _helpLink.IsValueCreated && _helpLink.Value.Failure is { } failure
        ? _details.Value.Diagnostics.Append(failure).ToArray() : _details.Value.Diagnostics;
}

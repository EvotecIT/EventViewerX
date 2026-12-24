using EventViewerX.Native;
using EventViewerX.Providers;
using ProviderEventDefinition =
    EventViewerX.Providers.EventProviderEventDefinition;

namespace EventViewerX;

/// <summary>
/// Caches one registered provider/event schema and accepts named dictionaries
/// or typed payload objects for efficient repeated writes.
/// </summary>
public sealed class ResolvedManifestEventWriter : IDisposable {
    private readonly RegisteredManifestEventProvider _provider;
    private bool _disposed;

    private ResolvedManifestEventWriter(
        ManifestEventDefinition definition) {

        Definition = definition;
        _provider = new RegisteredManifestEventProvider(
            definition.ProviderId);
    }

    /// <summary>Resolved native event schema.</summary>
    public ManifestEventDefinition Definition { get; }

    /// <summary>
    /// Resolves an event by provider, identifier, and optional schema version.
    /// This works for any registered manifest provider.
    /// </summary>
    public static ResolvedManifestEventWriter Open(
        string providerName,
        int id,
        byte? version = null) {

        ManifestEventDefinition definition =
            ManifestEventWriter.ResolveDefinition(
                new ManifestEventWriteRequest {
                    ProviderName = providerName,
                    Id = id,
                    Version = version
                });
        return new ResolvedManifestEventWriter(definition);
    }

    /// <summary>
    /// Resolves a friendly event name from an EventViewerX-managed provider
    /// package.
    /// </summary>
    public static ResolvedManifestEventWriter Open(
        string providerName,
        string eventName,
        byte? version = null,
        string packageRootPath = "") {

        if (string.IsNullOrWhiteSpace(eventName)) {
            throw new ArgumentException(
                "Event name cannot be empty.",
                nameof(eventName));
        }
        EventProviderDefinition providerDefinition =
            EventProviderPackageManager.GetDefinition(
                providerName,
                packageRootPath);
        ProviderEventDefinition[] matches =
            providerDefinition.Events
                .Where(item => string.Equals(
                    item.Name,
                    eventName,
                    StringComparison.OrdinalIgnoreCase) &&
                    (!version.HasValue ||
                     item.Version == version.Value))
                .ToArray();
        if (matches.Length == 0) {
            throw new ArgumentException(
                $"Managed provider '{providerName}' does not declare event '{eventName}'" +
                (version.HasValue
                    ? $" version {version.Value}."
                    : "."),
                nameof(eventName));
        }
        if (matches.Length > 1) {
            throw new ArgumentException(
                $"Managed provider '{providerName}' declares event '{eventName}' in multiple versions; specify Version.",
                nameof(version));
        }
        return Open(
            providerName,
            matches[0].Id,
            matches[0].Version);
    }

    /// <summary>Writes values by manifest field name, independent of dictionary order.</summary>
    public ManifestEventWriteResult Write(
        IReadOnlyDictionary<string, object?> values) {

        return Write(
            values,
            activityId: null);
    }

    /// <summary>
    /// Writes values by manifest field name with explicit correlation
    /// identifiers. A null activity identifier uses the calling thread's
    /// current activity.
    /// </summary>
    public ManifestEventWriteResult Write(
        IReadOnlyDictionary<string, object?> values,
        Guid? activityId,
        Guid? relatedActivityId = null) {

        if (_disposed) {
            throw new ObjectDisposedException(
                nameof(ResolvedManifestEventWriter));
        }
        if (values == null) {
            throw new ArgumentNullException(nameof(values));
        }
        return ManifestEventWriter.Write(
            Definition,
            ManifestEventWriter.OrderNamedPayload(
                Definition,
                values),
            _provider,
            activityId,
            relatedActivityId);
    }

    /// <summary>
    /// Writes a typed payload whose public properties map to manifest field
    /// names. Use <see cref="EventProviderPayloadFieldAttribute"/> to override
    /// names and stable ordering.
    /// </summary>
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Runtime model reflection requires preserved public members. Use explicit field dictionaries in trimmed consumers.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Implicit payload field order requires runtime metadata tokens. Use explicit manifest field definitions and named dictionaries for Native AOT.")]
#endif
    public ManifestEventWriteResult Write<TPayload>(
        TPayload payload) {

        return Write(
            payload,
            activityId: null);
    }

    /// <summary>
    /// Writes a typed payload with explicit correlation identifiers. A null
    /// activity identifier uses the calling thread's current activity.
    /// </summary>
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Runtime model reflection requires preserved public members. Use explicit field dictionaries in trimmed consumers.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Implicit payload field order requires runtime metadata tokens. Use explicit manifest field definitions and named dictionaries for Native AOT.")]
#endif
    public ManifestEventWriteResult Write<TPayload>(
        TPayload payload,
        Guid? activityId,
        Guid? relatedActivityId = null) {

        return Write(
            ReadValues(payload),
            activityId,
            relatedActivityId);
    }

    // Overload resolution prefers the generic method for a variable declared
    // as Dictionary<string, object?>, so named values also arrive here.
#if NET8_0_OR_GREATER
    [System.Diagnostics.CodeAnalysis.RequiresUnreferencedCode("Runtime model reflection requires preserved public members. Use explicit field dictionaries in trimmed consumers.")]
    [System.Diagnostics.CodeAnalysis.RequiresDynamicCode("Implicit payload field order requires runtime metadata tokens. Use explicit manifest field definitions and named dictionaries for Native AOT.")]
#endif
    internal static IReadOnlyDictionary<string, object?> ReadValues<TPayload>(
        TPayload payload) {

        return payload as IReadOnlyDictionary<string, object?> ??
               EventProviderTypedPayload.Read(payload);
    }

    /// <summary>Releases the cached native provider registration.</summary>
    public void Dispose() {
        if (_disposed) {
            return;
        }
        _disposed = true;
        _provider.Dispose();
    }
}

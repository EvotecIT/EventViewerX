using System.Collections.ObjectModel;

namespace EventViewerX.Sigma;

/// <summary>Maps one Sigma category to one explicitly chosen Windows telemetry contract.</summary>
public sealed class SigmaLogSourceMapping {
    /// <summary>Creates a validated category mapping.</summary>
    public SigmaLogSourceMapping(
        string category,
        IEnumerable<string> channels,
        IEnumerable<string> providers,
        IEnumerable<int> eventIds)
        : this(category, channels, providers, eventIds,
            Array.Empty<SigmaFieldMapping>(), new Dictionary<string, string>()) {
    }

    /// <summary>
    /// Creates a validated category mapping that also lists the fields the events hold. A rule that reads any other
    /// field is rejected, and a field that an event lacks can never produce a match.
    /// </summary>
    /// <param name="category">Sigma logsource category.</param>
    /// <param name="channels">Windows event channels.</param>
    /// <param name="providers">Windows event providers.</param>
    /// <param name="eventIds">Windows event IDs.</param>
    /// <param name="fields">Fields the events hold. An empty list leaves rule fields unchecked.</param>
    /// <param name="unavailableFields">Reasons reported for Sigma fields the events do not hold.</param>
    public SigmaLogSourceMapping(
        string category,
        IEnumerable<string> channels,
        IEnumerable<string> providers,
        IEnumerable<int> eventIds,
        IEnumerable<SigmaFieldMapping> fields,
        IReadOnlyDictionary<string, string> unavailableFields) {

        if (string.IsNullOrWhiteSpace(category)) {
            throw new ArgumentException("Sigma category cannot be empty.", nameof(category));
        }
        Category = category.Trim();
        Channels = Array.AsReadOnly(Normalize(channels, nameof(channels)));
        Providers = Array.AsReadOnly(Normalize(providers, nameof(providers)));
        EventIds = Array.AsReadOnly((eventIds ?? throw new ArgumentNullException(nameof(eventIds)))
            .Distinct()
            .OrderBy(static value => value)
            .ToArray());
        if (Channels.Count == 0 || EventIds.Count == 0 || EventIds.Any(static value => value < 0)) {
            throw new ArgumentException(
                "A Sigma log-source mapping requires at least one channel and one non-negative event ID.");
        }
        SigmaFieldMapping[] materialized = (fields ?? throw new ArgumentNullException(nameof(fields))).ToArray();
        if (materialized.GroupBy(static field => field.SigmaField, StringComparer.OrdinalIgnoreCase)
            .Any(static group => group.Count() != 1)) {
            throw new ArgumentException("Sigma field mappings must be unique.", nameof(fields));
        }
        Fields = Array.AsReadOnly(materialized);
        var reasons = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> item in
            unavailableFields ?? throw new ArgumentNullException(nameof(unavailableFields))) {
            reasons.Add(item.Key, item.Value);
        }
        UnavailableFields = new ReadOnlyDictionary<string, string>(reasons);
    }

    /// <summary>Gets the Sigma logsource category.</summary>
    public string Category { get; }

    /// <summary>Gets the exact Windows event channels selected by the profile.</summary>
    public IReadOnlyList<string> Channels { get; }

    /// <summary>Gets the exact Windows event providers selected by the profile.</summary>
    public IReadOnlyList<string> Providers { get; }

    /// <summary>Gets the event IDs selected by the profile.</summary>
    public IReadOnlyList<int> EventIds { get; }

    /// <summary>Gets the fields the events hold, or an empty list when rule fields are not checked.</summary>
    public IReadOnlyList<SigmaFieldMapping> Fields { get; }

    /// <summary>Gets why well-known Sigma fields cannot be read from the events.</summary>
    public IReadOnlyDictionary<string, string> UnavailableFields { get; }

    private static string[] Normalize(
        IEnumerable<string> values,
        string parameterName) => (values ?? throw new ArgumentNullException(parameterName))
        .Where(static value => !string.IsNullOrWhiteSpace(value))
        .Select(static value => value.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(static value => value, StringComparer.OrdinalIgnoreCase)
        .ToArray();
}

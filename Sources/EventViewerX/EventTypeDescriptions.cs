using System;
using System.Collections.Generic;
using System.IO;

namespace EventViewerX;

/// <summary>
/// What the event types and their fields mean. TestEventTypeDescriptions writes the texts from the XML documentation of
/// the library, because a deployed program does not have that file.
/// </summary>
internal static class EventTypeDescriptions {
    internal const string ResourceName = "EventViewerX.EventTypeDescriptions.tsv";

    private static readonly Lazy<Dictionary<string, string>> Texts = new(Load);

    internal static string Get(EventType type) => Get("EventType." + type);

    /// <summary>The text of a field, or an empty string for one that has none, such as a field of a type that a program registered.</summary>
    internal static string Get(Type? declaringType, string field) => declaringType?.Assembly == typeof(EventTypeDescriptions).Assembly
        ? Get(KeyOf(declaringType!) + "." + field)
        : string.Empty;

    internal static string KeyOf(Type type) => type.FullName!.Replace('+', '.').Substring("EventViewerX.".Length);

    private static string Get(string key) => Texts.Value.TryGetValue(key, out string? text) ? text : string.Empty;

    private static Dictionary<string, string> Load() {
        using Stream stream = typeof(EventTypeDescriptions).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException($"The resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        var texts = new Dictionary<string, string>(StringComparer.Ordinal);
        while (reader.ReadLine() is { } line) {
            int separator = line.IndexOf('\t');
            if (separator > 0) { texts[line.Substring(0, separator)] = line.Substring(separator + 1); }
        }
        return texts;
    }
}

using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EventViewerX.Native;

namespace EventViewerX;

/// <summary>Creates a stable identity for the event currently stored at a checkpoint boundary.</summary>
public static class EventCheckpointBoundaryIdentity {
    /// <summary>Creates a SHA-256 identity from metadata that remains available in <see cref="EventReadMode.Metadata"/>.</summary>
    /// <param name="eventObject">Detached event whose stable metadata identifies the checkpoint boundary.</param>
    /// <returns>Uppercase hexadecimal SHA-256 identity.</returns>
    public static string Create(EventObject eventObject) {
        if (eventObject == null) {
            throw new ArgumentNullException(nameof(eventObject));
        }
        return Create(eventObject, eventObject.ContainerLog);
    }

    /// <summary>Uses the log that the caller read. A subscription with several conditions does not know it.</summary>
    internal static string Create(EventObject eventObject, string containerLog) {

        string?[] identity = {
            eventObject.RecordId?.ToString(CultureInfo.InvariantCulture),
            eventObject.TimeCreated.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture),
            eventObject.Id.ToString(CultureInfo.InvariantCulture),
            eventObject.ProviderName,
            eventObject.ProviderId?.ToString("D"),
            NormalizeSource(containerLog),
            NormalizeSource(eventObject.MachineName),
            eventObject.ActivityId?.ToString("D"),
            eventObject.RelatedActivityId?.ToString("D"),
            eventObject.UserIdText,
            eventObject.ProcessId?.ToString(CultureInfo.InvariantCulture),
            eventObject.ThreadId?.ToString(CultureInfo.InvariantCulture),
            eventObject.Version?.ToString(CultureInfo.InvariantCulture),
            eventObject.Level?.ToString(CultureInfo.InvariantCulture),
            eventObject.Task?.ToString(CultureInfo.InvariantCulture),
            eventObject.Opcode?.ToString(CultureInfo.InvariantCulture),
            eventObject.Keywords?.ToString(CultureInfo.InvariantCulture),
            eventObject.Qualifiers
        };

        using SHA256 sha256 = SHA256.Create();
        byte[] hash = sha256.ComputeHash(Encoding.UTF8.GetBytes(EventJson.Serialize(identity)));
        return BitConverter.ToString(hash).Replace("-", string.Empty);
    }

    /// <summary>Marks a saved position in ForwardedEvents. Before 5.1.1 the record ID of the source computer was saved instead.</summary>
    private const string ArrivalPrefix = "arrival:";

    /// <summary>Position of an event in the log it was read from, which has to be read with its bookmark for ForwardedEvents.</summary>
    internal static long? GetPosition(EventObject eventObject) =>
        !ForwardedEventsQuerySafety.IsForwardedLog(eventObject.ContainerLog) ? eventObject.RecordId
            : eventObject.BookmarkXml is string bookmark ? EventBookmarkXml.GetRecordId(bookmark) : null;

    /// <summary>Creates the identity that is saved with <see cref="GetPosition"/>.</summary>
    internal static string CreateForPosition(EventObject eventObject) =>
        (ForwardedEventsQuerySafety.IsForwardedLog(eventObject.ContainerLog) ? ArrivalPrefix : string.Empty) + Create(eventObject);

    internal static bool IsArrival(string? identity) => identity?.StartsWith(ArrivalPrefix, StringComparison.Ordinal) == true;

    private static string NormalizeSource(string? source) {
        return (source ?? string.Empty)
            .Trim()
            .ToUpperInvariant();
    }
}

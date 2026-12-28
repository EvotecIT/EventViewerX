using System;
using System.Collections.Generic;

namespace EventViewerX.Native;

/// <summary>
/// Decides for which kinds of remote events this computer's provider writes the same message as the remote computer.
/// A kind (provider, event ID with its qualifiers, and version) starts out unknown. Its first events are written on both
/// computers, and only a kind whose messages match is written locally from then on. One event in 256 is still compared.
/// The decisions depend on the order of the events, so only the reading thread makes them. Other threads may ask
/// <see cref="MayUse"/>.
/// </summary>
internal sealed class WindowsEventLocalMessageText {
    private const int RequiredMatches = 3;
    private const int RecheckInterval = 256;
    private const int Different = -1;
    private const int MaximumKinds = 16384;
    private readonly Dictionary<(string Provider, int Id, int Qualifiers, int Version), long> _events = new();

    internal bool MayUse(NativeEventMetadata metadata) {
        lock (_events) {
            return _events.TryGetValue(Kind(metadata), out long events) ? events != Different : _events.Count < MaximumKinds;
        }
    }

    /// <summary>Whether the next event of a kind has to be written on both computers.</summary>
    internal bool NeedsComparison(NativeEventMetadata metadata) {
        var kind = Kind(metadata);
        lock (_events) {
            if (!_events.TryGetValue(kind, out long events) || events < RequiredMatches || events % RecheckInterval == 0) {
                return true;
            }
            _events[kind] = events + 1;
            return false;
        }
    }

    /// <summary>Records one event written on both computers. Returns whether the local message can be used for it.</summary>
    internal bool Compare(NativeEventMetadata metadata, string local, string remote) {
        var kind = Kind(metadata);
        bool same = IsComplete(local) && Matches(local, remote);
        lock (_events) {
            _events.TryGetValue(kind, out long events);
            _events[kind] = same ? events + 1 : Different;
        }
        return same;
    }

    /// <summary>Whether a message has text and no insert, such as %23 or %%1936, left without its value.</summary>
    internal static bool IsComplete(string message) {
        for (int index = message.IndexOf('%'); index >= 0 && index < message.Length - 1; index = message.IndexOf('%', index + 1)) {
            if (IsDigit(message[index + 1])) {
                return false;
            }
        }
        return message.Length > 0;
    }

    /// <summary>
    /// Whether both messages are the same, apart from codes such as %%1936 that the remote computer could not name and
    /// this one can.
    /// </summary>
    internal static bool Matches(string local, string remote) {
        int localIndex = 0;
        int remoteIndex = 0;
        while (true) {
            int code = remote.IndexOf("%%", remoteIndex, StringComparison.Ordinal);
            while (code >= 0 && (code + 2 >= remote.Length || !IsDigit(remote[code + 2]))) {
                code = remote.IndexOf("%%", code + 1, StringComparison.Ordinal);
            }
            int length = (code < 0 ? remote.Length : code) - remoteIndex;
            if (string.CompareOrdinal(local, localIndex, remote, remoteIndex, length) != 0 || localIndex + length > local.Length) {
                return false;
            }
            localIndex += length;
            if (code < 0) {
                return localIndex == local.Length;
            }

            remoteIndex = code + 2;
            while (remoteIndex < remote.Length && IsDigit(remote[remoteIndex])) {
                remoteIndex++;
            }
            // The name stands for the rest of its line up to the text that follows the code.
            int lineEnd = remote.IndexOfAny(LineEnds, remoteIndex);
            int next = remote.IndexOf("%%", remoteIndex, StringComparison.Ordinal);
            int end = lineEnd < 0 ? remote.Length : lineEnd;
            if (next >= 0 && next < end) {
                end = next;
            }
            string following = remote.Substring(remoteIndex, end - remoteIndex);
            int localLineEnd = local.IndexOfAny(LineEnds, localIndex);
            int limit = localLineEnd < 0 ? local.Length : localLineEnd;
            int named = following.Length == 0 && end != next
                ? limit
                : following.Length == 0 ? -1 : local.IndexOf(following, localIndex, limit - localIndex, StringComparison.Ordinal);
            if (named <= localIndex) {
                return false;
            }
            localIndex = named;
        }
    }

    private static readonly char[] LineEnds = { '\r', '\n' };

    private static bool IsDigit(char value) => value is >= '0' and <= '9';

    private static (string Provider, int Id, int Qualifiers, int Version) Kind(NativeEventMetadata metadata) =>
        (metadata.ProviderName, metadata.Id, metadata.Qualifiers ?? -1, metadata.Version ?? -1);
}

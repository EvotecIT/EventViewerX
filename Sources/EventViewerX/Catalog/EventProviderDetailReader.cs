namespace EventViewerX;

/// <summary>What Windows only tells after it has opened a provider.</summary>
internal sealed class EventProviderDetails {
    internal Guid Id { get; set; }
    internal string DisplayName { get; set; } = string.Empty;
    internal string MessageFilePath { get; set; } = string.Empty;
    internal string ResourceFilePath { get; set; } = string.Empty;
    internal string ParameterFilePath { get; set; } = string.Empty;
    internal IReadOnlyList<EventProviderLogLink> LogLinks { get; set; } = Array.Empty<EventProviderLogLink>();
    internal IReadOnlyList<EventProviderValue> Levels { get; set; } = Array.Empty<EventProviderValue>();
    internal IReadOnlyList<EventProviderValue> Tasks { get; set; } = Array.Empty<EventProviderValue>();
    internal IReadOnlyList<EventProviderValue> Opcodes { get; set; } = Array.Empty<EventProviderValue>();
    internal IReadOnlyList<EventProviderValue> Keywords { get; set; } = Array.Empty<EventProviderValue>();
    internal IReadOnlyList<EventProviderEventMetadataSnapshot> Events { get; set; } = Array.Empty<EventProviderEventMetadataSnapshot>();
    internal IReadOnlyList<string> Diagnostics { get; set; } = Array.Empty<string>();
}

/// <summary>
/// Reads the details of listed providers when somebody looks at them. Opening a provider takes milliseconds, and more
/// than a thousand are registered. Somebody who looks at one after the other wants them all, so the next ones are
/// read ahead then.
/// </summary>
internal sealed class EventProviderDetailReader {
    private readonly Func<int, EventProviderDetails> _read;
    private readonly Task<EventProviderDetails>?[] _details;
    private readonly int _ahead;

    internal EventProviderDetailReader(int count, int ahead, Func<int, EventProviderDetails> read) {
        _details = new Task<EventProviderDetails>?[count];
        _ahead = ahead;
        _read = read;
    }

    internal EventProviderDetails Get(int index) {
        Task<EventProviderDetails> wanted;
        lock (_details) {
            wanted = Start(index);
            if (index > 0 && _details[index - 1] != null) {
                for (int next = index + 1; next < Math.Min(_details.Length, index + _ahead); next++) { Start(next); }
            }
        }
        return wanted.GetAwaiter().GetResult();
    }

    private Task<EventProviderDetails> Start(int index) => _details[index] ??= Task.Run(() => _read(index));
}

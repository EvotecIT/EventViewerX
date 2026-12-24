namespace EventViewerX;

/// <summary>
/// Confirmed result of a manifest/ETW event write.
/// </summary>
public sealed class ManifestEventWriteResult {
    /// <summary>Resolved event definition used for the write.</summary>
    public ManifestEventDefinition Definition { get; internal set; } =
        null!;

    /// <summary>Number of positional payload values written.</summary>
    public int PayloadCount { get; internal set; }

    /// <summary>Native Windows status code. Zero indicates success.</summary>
    public uint NativeStatus { get; internal set; }

    /// <summary>
    /// Whether an event log channel or trace session was collecting this event
    /// when it was written. When false, the event was not recorded anywhere,
    /// even though Windows reports success. This is what happens when the
    /// destination channel is disabled. When true, the listener can also be a
    /// trace session rather than the destination channel.
    /// </summary>
    public bool HasListener { get; internal set; }

    /// <summary>
    /// Whether Windows accepted the write call. Windows also accepts events
    /// that nobody collects; check <see cref="HasListener"/> as well.
    /// </summary>
    public bool Success => NativeStatus == 0;
}

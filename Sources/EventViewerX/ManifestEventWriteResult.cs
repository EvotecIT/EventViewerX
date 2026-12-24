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
    /// Whether an event log channel or trace session was listening for this
    /// event immediately before it was written. False usually means that the
    /// destination channel is disabled and the event was not recorded, even
    /// though Windows reports success. This is not a delivery receipt: a
    /// listener can start or stop in between or filter the event out, and it
    /// can be a trace session rather than the destination channel.
    /// </summary>
    public bool HasListener { get; internal set; }

    /// <summary>
    /// Whether Windows accepted the write call. Windows also accepts events
    /// that nobody collects; check <see cref="HasListener"/> as well.
    /// </summary>
    public bool Success => NativeStatus == 0;
}

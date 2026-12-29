namespace EventViewerX;

/// <summary>How a computer is set up to send its events to a collector.</summary>
internal sealed class EventForwardingSourceStatus {
    /// <summary>The computer that sends events.</summary>
    public string MachineName { get; internal set; } = string.Empty;
    /// <summary>Collectors that the computer sends to.</summary>
    public IReadOnlyList<string> Collectors { get; internal set; } = Array.Empty<string>();
    /// <summary>Addresses of these collectors.</summary>
    public IReadOnlyList<Uri> Addresses { get; internal set; } = Array.Empty<Uri>();
    /// <summary>Whether Windows Remote Management, which sends the events, is running.</summary>
    public bool WinRmRunning { get; internal set; }
    /// <summary>How Windows Remote Management starts: Automatic, Manual or Disabled.</summary>
    public string WinRmStartMode { get; internal set; } = string.Empty;
    /// <summary>Logs that the forwarding service has no permission to read.</summary>
    public IReadOnlyList<string> UnreadableLogs { get; internal set; } = Array.Empty<string>();
    /// <summary>Logs that the computer does not have.</summary>
    public IReadOnlyList<string> MissingLogs { get; internal set; } = Array.Empty<string>();
}

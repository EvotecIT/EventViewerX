using System.Globalization;
using System.Net;

namespace EventViewerX;

/// <summary>Connection and projection options for channel and provider discovery.</summary>
public sealed class EventLogCatalogQuery {
    /// <summary>Remote computer name. Null targets the local computer.</summary>
    public string? MachineName { get; set; }

    /// <summary>Optional remote credentials.</summary>
    public NetworkCredential? Credential { get; set; }

    /// <summary>Authentication package for the remote session.</summary>
    public EventLogAuthentication Authentication { get; set; }

    /// <summary>Maximum time for RPC preflight and session establishment.</summary>
    public int ConnectionTimeoutMilliseconds { get; set; } = 5000;

    /// <summary>
    /// Maximum time for one provider when <see cref="IncludeEvents"/> is set. A large one, such as
    /// Microsoft-Windows-Security-Auditing, takes many requests to another computer. A longer
    /// <see cref="ConnectionTimeoutMilliseconds"/> applies here too.
    /// </summary>
    public int EventReadTimeoutMilliseconds { get; set; } = 120000;

    /// <summary>Maximum time to read the details of one provider.</summary>
    internal int ProviderTimeoutMilliseconds => IncludeEvents
        ? Math.Max(EventReadTimeoutMilliseconds, ConnectionTimeoutMilliseconds)
        : ConnectionTimeoutMilliseconds;

    /// <summary>Culture requested for provider display metadata.</summary>
    public CultureInfo? Culture { get; set; }

    /// <summary>
    /// Includes every event definition and template. This can be expensive for large providers.
    /// </summary>
    public bool IncludeEvents { get; set; }

    /// <summary>
    /// Returns each provider as soon as its name is known, and reads everything else about it when it is used for the
    /// first time. A provider that can't be read then has no details, and its Diagnostics say why.
    /// </summary>
    public bool ReadDetailsOnDemand { get; set; }
}

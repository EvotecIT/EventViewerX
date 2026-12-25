using System.ComponentModel;

namespace EventViewerX;

/// <summary>
/// A computer answers RPC requests, but the port of its event log service doesn't accept connections.
/// </summary>
public sealed class EventLogPortBlockedException : Win32Exception {
    private const int RpcServerUnavailable = 1722;

    internal EventLogPortBlockedException(string machineName, int port)
        : base(
            RpcServerUnavailable,
            $"'{machineName}' answers RPC on port 135, but its event log service on TCP {port} doesn't accept connections. " +
            "Enable the 'Remote Event Log Management' firewall rules on that computer, or allow its dynamic RPC ports from here.") {

        MachineName = machineName;
        Port = port;
    }

    /// <summary>The computer that can't be read.</summary>
    public string MachineName { get; }

    /// <summary>The TCP port its event log service listens on.</summary>
    public int Port { get; }
}

using System.Globalization;

namespace EventViewerX;

/// <summary>Reads the address of a syslog server, for the module and the command line.</summary>
internal static class SyslogServerName {
    /// <summary>Accepts HOST, HOST:PORT, [IPV6]:PORT and a bare IPv6 address. The port is 0 when there is none.</summary>
    internal static (string Server, int Port) Parse(string value, string option) {
        int separator = value.LastIndexOf(':');
        bool hasPort = separator > 0 && (value.IndexOf(':') == separator || value[separator - 1] == ']');
        if (!hasPort) {
            return (value.Trim('[', ']'), 0);
        }
        return int.TryParse(value.Substring(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int port) &&
               port is > 0 and <= 65535
            ? (value.Substring(0, separator).Trim('[', ']'), port)
            : throw new ArgumentException($"{option} must be HOST or HOST:PORT.");
    }
}

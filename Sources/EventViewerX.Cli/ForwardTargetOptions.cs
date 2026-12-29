using System.Globalization;
using EventViewerX.Forwarding;

namespace EventViewerX.Cli;

/// <summary>Command options that choose where events and findings are sent.</summary>
internal static class ForwardTargetOptions {
    private static readonly string[] SplunkNames = ["url", "index", "certificate-sha256", "allow-unencrypted", "secret-env", "secret-file"];
    private static readonly string[] SentinelNames = ["url", "rule-id", "stream", "tenant", "client-id", "cloud", "secret-env", "secret-file"];
    private static readonly string[] SyslogNames = ["server", "protocol", "facility", "framing", "maximum-message-bytes", "certificate-sha256"];

    /// <summary>The options, for the table of commands.</summary>
    internal static CliOption[] Options(string group) => new[] {
        CliOption.Choice("to", "TARGET", "The kind of target.", "splunk", "sentinel", "syslog"),
        CliOption.Text("url", "URL", "Address of Splunk or of the Sentinel endpoint."),
        CliOption.Text("secret-env", "NAME", "Environment variable with the secret."),
        CliOption.File("secret-file", "File with the secret."),
        CliOption.Text("index", "NAME", "Splunk index."),
        CliOption.Switch("allow-unencrypted", "Accept an http address for Splunk."),
        CliOption.Text("rule-id", "ID", "Sentinel data collection rule, dcr-..."),
        CliOption.Text("stream", "NAME", "Sentinel stream."),
        CliOption.Text("tenant", "ID", "Entra tenant for Sentinel."),
        CliOption.Text("client-id", "ID", "Entra application for Sentinel."),
        CliOption.Choice<SentinelCloud>("cloud", "CLOUD", "Azure cloud of Sentinel.") with { Default = nameof(SentinelCloud.Public) },
        CliOption.Text("server", "HOST[:PORT]", "Syslog server."),
        CliOption.Choice<SyslogProtocol>("protocol", "PROTOCOL", "Syslog protocol.") with { Default = nameof(SyslogProtocol.Tls) },
        CliOption.Choice<SyslogFraming>("framing", "FRAMING", "How syslog messages are separated.") with { Default = nameof(SyslogFraming.OctetCounting) },
        CliOption.Number("facility", "Syslog facility.", 0, 23) with { Default = "13" },
        CliOption.Number("maximum-message-bytes", "Largest syslog message."),
        CliOption.Text("certificate-sha256", "HEX", "Accept only this server certificate, for Splunk and syslog.")
    }.Select(option => option with { Group = group }).ToArray();

    /// <summary>Returns null when the command names no target.</summary>
    internal static EventForwardTarget? Create(CliArguments options) {
        string? kind = options.Get("to");
        string[] supported = kind switch {
            null => [],
            "splunk" => SplunkNames,
            "sentinel" => SentinelNames,
            _ => SyslogNames
        };
        string? misplaced = SplunkNames.Concat(SentinelNames).Concat(SyslogNames)
            .FirstOrDefault(name => options.Has(name) && !supported.Contains(name));
        if (misplaced != null) {
            throw new ArgumentException(kind == null
                ? $"--{misplaced} requires --to splunk, sentinel or syslog."
                : $"--{misplaced} does not apply to --to {kind}.");
        }
        return kind switch {
            "splunk" => new SplunkForwardTarget(ReadAddress(options), ReadSecret(options), options.Has("allow-unencrypted")) {
                Index = options.Get("index"),
                ServerCertificateSha256 = options.Get("certificate-sha256")
            },
            "sentinel" => new SentinelForwardTarget(
                ReadAddress(options),
                options.Require("rule-id"),
                options.Require("stream"),
                SentinelCredential.FromClientSecret(
                    options.Require("tenant"),
                    options.Require("client-id"),
                    ReadSecret(options),
                    options.GetEnum("cloud", SentinelCloud.Public))),
            "syslog" => CreateSyslog(options),
            _ => null
        };
    }

    private static SyslogForwardTarget CreateSyslog(CliArguments options) {
        (string server, int port) = SplitServer(options.Require("server"));
        var target = new SyslogForwardTarget(server, options.GetEnum("protocol", SyslogProtocol.Tls), port) {
            Framing = options.GetEnum("framing", SyslogFraming.OctetCounting),
            Facility = options.GetInt("facility", 13),
            ServerCertificateSha256 = options.Get("certificate-sha256")
        };
        if (options.Has("maximum-message-bytes")) {
            target.MaximumMessageBytes = options.GetInt("maximum-message-bytes");
        }
        return target;
    }

    /// <summary>Accepts HOST, HOST:PORT, [IPV6]:PORT and a bare IPv6 address.</summary>
    private static (string Server, int Port) SplitServer(string value) {
        int separator = value.LastIndexOf(':');
        bool hasPort = separator > 0 && (value.IndexOf(':') == separator || value[separator - 1] == ']');
        if (!hasPort) {
            return (value.Trim('[', ']'), 0);
        }
        return int.TryParse(value.AsSpan(separator + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int port) &&
               port is > 0 and <= 65535
            ? (value[..separator].Trim('[', ']'), port)
            : throw new ArgumentException("--server must be HOST or HOST:PORT.");
    }

    private static Uri ReadAddress(CliArguments options) =>
        Uri.TryCreate(options.Require("url"), UriKind.Absolute, out Uri? address)
            ? address
            : throw new ArgumentException("--url must be an absolute address.");

    // A secret on the command line is visible to other programs and stays in the shell history.
    private static string ReadSecret(CliArguments options) {
        string? variable = options.Get("secret-env");
        string? path = options.Get("secret-file");
        if (variable == null == (path == null)) {
            throw new ArgumentException("Name the secret with either --secret-env NAME or --secret-file FILE.");
        }
        string? secret = variable != null ? Environment.GetEnvironmentVariable(variable) : File.ReadAllText(path!);
        return string.IsNullOrWhiteSpace(secret)
            ? throw new ArgumentException(variable != null
                ? $"Environment variable '{variable}' is empty or not set."
                : $"Secret file '{path}' is empty.")
            : secret.Trim();
    }
}

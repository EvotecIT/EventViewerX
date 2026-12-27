using System.Globalization;
using EventViewerX.Forwarding;

namespace EventViewerX.Cli;

/// <summary>Command options that choose where events and findings are sent.</summary>
internal static class ForwardTargetOptions {
    private static readonly string[] SplunkNames = { "url", "index", "certificate-sha256", "allow-unencrypted", "secret-env", "secret-file" };
    private static readonly string[] SentinelNames = { "url", "rule-id", "stream", "tenant", "client-id", "cloud", "secret-env", "secret-file" };
    private static readonly string[] SyslogNames = { "server", "protocol", "facility", "framing", "maximum-message-bytes", "certificate-sha256" };

    internal static readonly string[] Names = SplunkNames.Concat(SentinelNames).Concat(SyslogNames)
        .Append("to").Distinct(StringComparer.Ordinal).ToArray();

    /// <summary>Returns null when the command names no target.</summary>
    internal static EventForwardTarget? Create(CliArguments options) {
        string? kind = options.Get("to")?.Trim().ToLowerInvariant();
        string[] supported = kind switch {
            null => Array.Empty<string>(),
            "splunk" => SplunkNames,
            "sentinel" => SentinelNames,
            "syslog" => SyslogNames,
            _ => throw new ArgumentException("--to must be splunk, sentinel or syslog.")
        };
        string? misplaced = Names.FirstOrDefault(name => name != "to" && options.Has(name) && !supported.Contains(name));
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
                    ReadEnum(options, "cloud", SentinelCloud.Public))),
            "syslog" => CreateSyslog(options),
            _ => null
        };
    }

    private static SyslogForwardTarget CreateSyslog(CliArguments options) {
        (string server, int port) = SplitServer(options.Require("server"));
        var target = new SyslogForwardTarget(server, ReadEnum(options, "protocol", SyslogProtocol.Tls), port) {
            Framing = ReadEnum(options, "framing", SyslogFraming.OctetCounting),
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

    private static T ReadEnum<T>(CliArguments options, string name, T fallback) where T : struct, Enum {
        string? value = options.Get(name);
        if (value == null) {
            return fallback;
        }
        return Enum.GetNames<T>().Contains(value, StringComparer.OrdinalIgnoreCase)
            ? Enum.Parse<T>(value, ignoreCase: true)
            : throw new ArgumentException($"--{name} must be {string.Join(", ", Enum.GetNames<T>())}.");
    }
}

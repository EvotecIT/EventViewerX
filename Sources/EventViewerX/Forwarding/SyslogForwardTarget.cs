using System.Globalization;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;

namespace EventViewerX.Forwarding;

/// <summary>Connection used to reach a syslog server.</summary>
public enum SyslogProtocol {
    /// <summary>Encrypted connection. The default port is 6514.</summary>
    Tls,
    /// <summary>Unencrypted connection. The default port is 514.</summary>
    Tcp,
    /// <summary>Unencrypted datagrams that can be lost without notice. The default port is 514.</summary>
    Udp
}

/// <summary>How messages are separated on a TCP or TLS connection.</summary>
public enum SyslogFraming {
    /// <summary>The length precedes each message, as RFC 5425 and RFC 6587 describe.</summary>
    OctetCounting,
    /// <summary>A line feed follows each message.</summary>
    LineFeed
}

/// <summary>Syslog server that accepts RFC 5424 messages. The message text is a JSON record.</summary>
public sealed class SyslogForwardTarget : EventForwardTarget {
    private const int LargestDatagram = 65507;
    private readonly string _server;
    private readonly int _port;
    private readonly SyslogProtocol _protocol;
    private string? _certificateSha256;

    /// <summary>Creates a syslog target.</summary>
    /// <param name="server">Server name or address.</param>
    /// <param name="protocol">Connection to use.</param>
    /// <param name="port">Server port. Zero selects the usual port of the protocol.</param>
    public SyslogForwardTarget(string server, SyslogProtocol protocol = SyslogProtocol.Tls, int port = 0) {
        if (string.IsNullOrWhiteSpace(server)) {
            throw new ArgumentException("A syslog server is required.", nameof(server));
        }
        if (port is < 0 or > 65535) {
            throw new ArgumentOutOfRangeException(nameof(port));
        }
        _server = server.Trim();
        _protocol = protocol;
        _port = port != 0 ? port : protocol == SyslogProtocol.Tls ? 6514 : 514;
        MaximumMessageBytes = protocol == SyslogProtocol.Udp ? 8192 : 65536;
    }

    /// <summary>Syslog facility from 0 through 23. The default, 13, is log audit.</summary>
    public int Facility { get; set; } = 13;

    /// <summary>Separation of messages on TCP and TLS connections.</summary>
    public SyslogFraming Framing { get; set; }

    /// <summary>Application name in each message.</summary>
    public string ApplicationName { get; set; } = "EventViewerX";

    /// <summary>
    /// Largest message. A larger event is sent without its XML and message text. The default is 65536, or 8192 for UDP.
    /// </summary>
    public int MaximumMessageBytes { get; set; }

    /// <summary>
    /// SHA-256 fingerprint of the only server certificate to accept on a TLS connection.
    /// When it is empty, the certificate must be trusted by this computer.
    /// </summary>
    public string? ServerCertificateSha256 {
        get => _certificateSha256;
        set => _certificateSha256 = EventForwardCertificate.Normalize(value);
    }

    /// <inheritdoc />
    public override string Description =>
        $"syslog server {_server}:{_port.ToString(CultureInfo.InvariantCulture)} ({_protocol.ToString().ToUpperInvariant()})";

    internal override IEventForwardTransport CreateTransport(EventForwarderOptions options) {
        if (Facility is < 0 or > 23) {
            throw new ArgumentOutOfRangeException(nameof(Facility), "A syslog facility is from 0 through 23.");
        }
        if (MaximumMessageBytes < 480 || _protocol == SyslogProtocol.Udp && MaximumMessageBytes > LargestDatagram) {
            throw new ArgumentOutOfRangeException(nameof(MaximumMessageBytes),
                $"A syslog message limit is at least 480 bytes, and at most {LargestDatagram} for UDP.");
        }
        return new Transport(this);
    }

    private sealed class Transport : IEventForwardTransport {
        private const long AuditFailureKeyword = 0x10000000000000;
        private readonly EventForwardJson _json = new();
        private readonly string _server;
        private readonly int _port;
        private readonly SyslogProtocol _protocol;
        private readonly SyslogFraming _framing;
        private readonly int _facility;
        private readonly string _applicationName;
        private readonly string? _certificateSha256;
        private readonly string _description;
        private readonly object _connectionLock = new();
        private bool _isDisposed;
        private TcpClient? _tcp;
        private Stream? _stream;
        private Task _closedByServer = Task.CompletedTask;
        private UdpClient? _udp;

        internal Transport(SyslogForwardTarget target) {
            _server = target._server;
            _port = target._port;
            _protocol = target._protocol;
            _framing = target.Framing;
            _facility = target.Facility;
            _applicationName = CleanName(target.ApplicationName, 48);
            _certificateSha256 = target.ServerCertificateSha256;
            _description = target.Description;
            MaximumRecordBytes = target.MaximumMessageBytes;
        }

        public int MaximumBatchBytes => int.MaxValue;

        public int MaximumRecordBytes { get; }

        public void WriteEvent(MemoryStream output, EventObject source, EventForwardDetail detail) {
            WriteHeader(output, GetSeverity(source), source.TimeCreated, source.MachineName,
                source.ProcessId?.ToString(CultureInfo.InvariantCulture),
                source.Id.ToString(CultureInfo.InvariantCulture));
            var writer = _json.Start(output);
            _json.WriteEvent(writer, source, detail);
            writer.Flush();
        }

        public void WriteFinding(MemoryStream output, EventDetectionFinding finding) {
            int severity = finding.Severity switch {
                EventDetectionSeverity.Critical => 2,
                EventDetectionSeverity.High => 3,
                EventDetectionSeverity.Medium => 4,
                EventDetectionSeverity.Low => 5,
                _ => 6
            };
            WriteHeader(output, severity, finding.EndTimeUtc, EventForwardJson.GetComputer(finding), null, "FINDING");
            var writer = _json.Start(output);
            EventForwardJson.WriteFinding(writer, finding);
            writer.Flush();
        }

        public void Append(EventForwardBatch batch, MemoryStream record) {
            if (_protocol != SyslogProtocol.Udp) {
                if (_framing == SyslogFraming.LineFeed) {
                    record.WriteByte((byte)'\n');
                } else {
                    byte[] length = Encoding.ASCII.GetBytes(record.Length.ToString(CultureInfo.InvariantCulture) + " ");
                    batch.Content.Write(length, 0, length.Length);
                }
            }
            batch.Add(record);
        }

        public async Task SendAsync(EventForwardBatch batch, CancellationToken cancellationToken) {
            // Closing the socket is the only way to stop these operations on every supported framework.
            using CancellationTokenRegistration stop = cancellationToken.Register(Close);
            try {
                if (_protocol == SyslogProtocol.Udp) {
                    await SendDatagramsAsync(batch, cancellationToken).ConfigureAwait(false);
                    return;
                }
                Stream stream = await ConnectAsync(cancellationToken).ConfigureAwait(false);
                await stream.WriteAsync(batch.Content.GetBuffer(), 0, checked((int)batch.Content.Length), cancellationToken)
                    .ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            } catch (AuthenticationException exception) {
                Close();
                throw new EventForwardException(
                    $"{_description} did not present a trusted certificate: {exception.Message}",
                    isTransient: false, innerException: exception);
            } catch (Exception exception) when (exception is SocketException or IOException or ObjectDisposedException) {
                Close();
                throw new EventForwardException(
                    $"{_description} could not be reached: {exception.Message}",
                    isTransient: true, innerException: exception);
            }
        }

        private async Task SendDatagramsAsync(EventForwardBatch batch, CancellationToken cancellationToken) {
            if (_udp == null) {
                IPAddress[] addresses = await Dns.GetHostAddressesAsync(_server).ConfigureAwait(false);
                IPAddress address = addresses.Length > 0
                    ? addresses[0]
                    : throw new SocketException((int)SocketError.HostNotFound);
                var udp = new UdpClient(address.AddressFamily);
                Keep(udp, () => _udp = udp);
                udp.Connect(address, _port);
            }
            byte[] datagram = Array.Empty<byte>();
            int start = 0;
            foreach (int end in batch.RecordEnds) {
                cancellationToken.ThrowIfCancellationRequested();
                int length = end - start;
                if (datagram.Length < length) {
                    datagram = new byte[Math.Max(length, 4096)];
                }
                Buffer.BlockCopy(batch.Content.GetBuffer(), start, datagram, 0, length);
                await _udp!.SendAsync(datagram, length).ConfigureAwait(false);
                start = end;
            }
        }

        private async Task<Stream> ConnectAsync(CancellationToken cancellationToken) {
            if (_stream != null && !_closedByServer.IsCompleted && !IsClosedByServer()) {
                return _stream;
            }
            Close();
            cancellationToken.ThrowIfCancellationRequested();
            var tcp = new TcpClient();
            Keep(tcp, () => _tcp = tcp);
            await tcp.ConnectAsync(_server, _port).ConfigureAwait(false);
            Stream stream = tcp.GetStream();
            if (_protocol == SyslogProtocol.Tls) {
                var tls = new SslStream(stream, leaveInnerStreamOpen: false, (_, certificate, _, errors) =>
                    EventForwardCertificate.IsTrusted(certificate, errors, _certificateSha256));
                stream = tls;
#if NET8_0_OR_GREATER
                const SslProtocols protocols = SslProtocols.None;
#else
                const SslProtocols protocols = SslProtocols.Tls12;
#endif
                await tls.AuthenticateAsClientAsync(_server, null, protocols, checkCertificateRevocation: false)
                    .ConfigureAwait(false);
            }
            _closedByServer = ReadUntilClosedAsync(stream);
            _stream = stream;
            return stream;
        }

        /// <summary>
        /// Completes when the server closes the connection. A write after that can still succeed, and its batch would be lost.
        /// Only a read finds the end of a TLS connection, because it arrives as data.
        /// </summary>
        private static async Task ReadUntilClosedAsync(Stream stream) {
            var answer = new byte[256];
            try {
                while (await stream.ReadAsync(answer, 0, answer.Length).ConfigureAwait(false) > 0) {
                }
            } catch (Exception) {
                // The connection was lost or closed from this side. The next batch opens a new one.
            }
        }

        /// <summary>The network can already know that a plain connection was closed before the reader is told.</summary>
        private bool IsClosedByServer() {
            if (_protocol == SyslogProtocol.Tls) {
                return false;
            }
            Socket socket = _tcp!.Client;
            return socket.Poll(0, SelectMode.SelectRead) && socket.Available == 0;
        }

        private void Keep(IDisposable connection, Action store) {
            lock (_connectionLock) {
                if (_isDisposed) {
                    connection.Dispose();
                    throw new ObjectDisposedException(nameof(SyslogForwardTarget));
                }
                store();
            }
        }

        private void Close() {
            lock (_connectionLock) {
                _stream = null;
                _tcp?.Dispose();
                _tcp = null;
                _udp?.Dispose();
                _udp = null;
            }
        }

        private void WriteHeader(
            MemoryStream output, int severity, DateTime time, string host, string? processId, string messageId) {

            var header = new StringBuilder(160);
            header.Append('<').Append((_facility * 8 + severity).ToString(CultureInfo.InvariantCulture)).Append(">1 ");
            header.Append(time == DateTime.MinValue
                ? "-"
                : time.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'", CultureInfo.InvariantCulture));
            header.Append(' ').Append(CleanName(host, 255));
            header.Append(' ').Append(_applicationName);
            header.Append(' ').Append(processId ?? "-");
            header.Append(' ').Append(messageId);
            // No structured data. The JSON is ASCII, so it needs no byte order mark.
            header.Append(" - ");
            byte[] bytes = Encoding.ASCII.GetBytes(header.ToString());
            output.Write(bytes, 0, bytes.Length);
        }

        private static int GetSeverity(EventObject source) => source.Level switch {
            1 => 2,
            2 => 3,
            3 => 4,
            5 => 7,
            _ => source.Keywords.HasValue && (source.Keywords.Value & AuditFailureKeyword) != 0 ? 4 : 6
        };

        /// <summary>Header fields hold visible ASCII characters without spaces.</summary>
        private static string CleanName(string? value, int maximumLength) {
            if (string.IsNullOrWhiteSpace(value)) {
                return "-";
            }
            char[] name = value!.Trim().Select(static character => character is > ' ' and < (char)127 ? character : '_').ToArray();
            return new string(name, 0, Math.Min(name.Length, maximumLength));
        }

        public void Dispose() {
            if (_stream is SslStream tls) {
                try {
                    // Tells the server that nothing is missing. A server that does not read must not block this.
                    tls.ShutdownAsync().Wait(TimeSpan.FromSeconds(1));
                } catch (Exception exception) when (exception is AggregateException or InvalidOperationException or IOException) {
                }
            }
            lock (_connectionLock) {
                _isDisposed = true;
            }
            Close();
            _json.Dispose();
        }
    }
}

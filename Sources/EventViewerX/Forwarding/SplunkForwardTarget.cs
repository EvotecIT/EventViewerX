using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace EventViewerX.Forwarding;

/// <summary>Splunk Enterprise or Splunk Cloud, through the HTTP Event Collector.</summary>
public sealed class SplunkForwardTarget : EventForwardTarget {
    private const string EventPath = "/services/collector/event";
    private readonly Uri _address;
    private readonly string _token;
    private string? _certificateSha256;

    /// <summary>Creates a Splunk target.</summary>
    /// <param name="address">Collector address, for example https://splunk.example.com:8088. The event path is added when the address has none.</param>
    /// <param name="token">HTTP Event Collector token.</param>
    /// <param name="allowUnencrypted">Accepts an http address, which sends the token and the events unencrypted.</param>
    public SplunkForwardTarget(Uri address, string token, bool allowUnencrypted = false) {
        EventForwardHttp.RequireAddress(address, allowUnencrypted, nameof(address));
        if (string.IsNullOrWhiteSpace(token)) {
            throw new ArgumentException("A Splunk HTTP Event Collector token is required.", nameof(token));
        }
        _address = address.AbsolutePath == "/" ? new Uri(address, EventPath) : address;
        _token = token.Trim();
    }

    /// <summary>Index for the records. The token's default index is used when this is empty.</summary>
    public string? Index { get; set; }

    /// <summary>Source type of events.</summary>
    public string EventSourceType { get; set; } = "eventviewerx:event";

    /// <summary>Source type of detection findings.</summary>
    public string FindingSourceType { get; set; } = "eventviewerx:finding";

    /// <summary>Whether requests are compressed with gzip.</summary>
    public bool Compress { get; set; } = true;

    /// <summary>
    /// SHA-256 fingerprint of the only server certificate to accept, for collectors with a self-signed certificate.
    /// When it is empty, the certificate must be trusted by this computer.
    /// </summary>
    public string? ServerCertificateSha256 {
        get => _certificateSha256;
        set => _certificateSha256 = EventForwardCertificate.Normalize(value);
    }

    /// <inheritdoc />
    public override string Description => $"Splunk at {_address.Authority}";

    internal override IEventForwardTransport CreateTransport(EventForwarderOptions options) => new Transport(this);

    private sealed class Transport : IEventForwardTransport {
        private static readonly DateTime Epoch = new(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        private readonly EventForwardJson _json = new();
        private readonly EventForwardHttp _http;
        private readonly Uri _address;
        private readonly AuthenticationHeaderValue _authorization;
        private readonly string? _index;
        private readonly string _eventSourceType;
        private readonly string _findingSourceType;
        private readonly bool _compress;
        // A token with indexer acknowledgement rejects requests that have no channel.
        private readonly string _channel = Guid.NewGuid().ToString();

        internal Transport(SplunkForwardTarget target) {
            _http = new EventForwardHttp(target.Description, target.ServerCertificateSha256);
            _address = target._address;
            _authorization = new AuthenticationHeaderValue("Splunk", target._token);
            _index = target.Index;
            _eventSourceType = target.EventSourceType;
            _findingSourceType = target.FindingSourceType;
            _compress = target.Compress;
        }

        public int MaximumBatchBytes => int.MaxValue;

        public int MaximumRecordBytes => int.MaxValue;

        public void WriteEvent(MemoryStream output, EventObject source, EventForwardDetail detail) {
            Utf8JsonWriter writer = StartRecord(
                output, source.TimeCreated, source.MachineName, source.LogName, _eventSourceType);
            _json.WriteEvent(writer, source, detail);
            writer.WriteEndObject();
            writer.Flush();
        }

        public void WriteFinding(MemoryStream output, EventDetectionFinding finding) {
            Utf8JsonWriter writer = StartRecord(
                output, finding.EndTimeUtc, EventForwardJson.GetComputer(finding), finding.PackId, _findingSourceType);
            EventForwardJson.WriteFinding(writer, finding);
            writer.WriteEndObject();
            writer.Flush();
        }

        public void Append(EventForwardBatch batch, MemoryStream record) {
            record.WriteByte((byte)'\n');
            batch.Add(record);
        }

        public async Task SendAsync(EventForwardBatch batch, CancellationToken cancellationToken) {
            using var request = new HttpRequestMessage(HttpMethod.Post, _address);
            request.Headers.Authorization = _authorization;
            request.Headers.Add("X-Splunk-Request-Channel", _channel);
            request.Content = EventForwardHttp.CreateJsonContent(batch.Content, _compress);
            await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        private Utf8JsonWriter StartRecord(
            MemoryStream output, DateTime time, string host, string source, string sourceType) {

            Utf8JsonWriter writer = _json.Start(output);
            writer.WriteStartObject();
            if (time != DateTime.MinValue) {
                long milliseconds = (time.ToUniversalTime() - Epoch).Ticks / TimeSpan.TicksPerMillisecond;
                writer.WriteNumber("time", milliseconds / 1000m);
            }
            EventForwardJson.WriteText(writer, "host", host);
            EventForwardJson.WriteText(writer, "source", source);
            EventForwardJson.WriteText(writer, "sourcetype", sourceType);
            EventForwardJson.WriteText(writer, "index", _index);
            writer.WritePropertyName("event");
            return writer;
        }

        public void Dispose() {
            _http.Dispose();
            _json.Dispose();
        }
    }
}

using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;

namespace EventViewerX.Forwarding;

/// <summary>
/// Microsoft Sentinel or any Log Analytics workspace, through the Azure Monitor Logs Ingestion API.
/// Events and findings use the same columns, so one custom table can hold both.
/// </summary>
public sealed class SentinelForwardTarget : EventForwardTarget {
    private const string ApiVersion = "2023-01-01";
    // The service accepts 1 MB for a call, before and after compression.
    private const int ServiceBatchBytes = 1_000_000;
    private readonly Uri _address;
    private readonly SentinelCredential _credential;

    /// <summary>Creates a Sentinel target.</summary>
    /// <param name="endpoint">Logs ingestion endpoint of the data collection rule or data collection endpoint.</param>
    /// <param name="ruleId">Immutable ID of the data collection rule, which starts with dcr-.</param>
    /// <param name="streamName">Stream declared in the rule, for example Custom-EventViewerX.</param>
    /// <param name="credential">Identity with the Monitoring Metrics Publisher role on the rule.</param>
    public SentinelForwardTarget(Uri endpoint, string ruleId, string streamName, SentinelCredential credential)
        : this(endpoint, ruleId, streamName, credential, allowUnencrypted: false) { }

    internal SentinelForwardTarget(
        Uri endpoint, string ruleId, string streamName, SentinelCredential credential, bool allowUnencrypted) {

        EventForwardHttp.RequireAddress(endpoint, allowUnencrypted, nameof(endpoint));
        if (string.IsNullOrWhiteSpace(ruleId)) throw new ArgumentException("A data collection rule ID is required.", nameof(ruleId));
        if (string.IsNullOrWhiteSpace(streamName)) throw new ArgumentException("A stream name is required.", nameof(streamName));
        _credential = credential ?? throw new ArgumentNullException(nameof(credential));
        _address = new Uri(endpoint,
            $"/dataCollectionRules/{Uri.EscapeDataString(ruleId.Trim())}/streams/{Uri.EscapeDataString(streamName.Trim())}?api-version={ApiVersion}");
    }

    /// <inheritdoc />
    public override string Description => $"Microsoft Sentinel at {_address.Authority}";

    internal override IEventForwardTransport CreateTransport(EventForwarderOptions options) => new Transport(this);

    private sealed class Transport : IEventForwardTransport {
        private static readonly TimeSpan RenewBefore = TimeSpan.FromMinutes(5);
        private readonly EventForwardJson _json = new();
        private readonly EventForwardHttp _http;
        private readonly SentinelCredential _credential;
        private readonly Uri _address;
        private string? _token;
        private DateTime _renewAfterUtc;

        internal Transport(SentinelForwardTarget target) {
            _http = new EventForwardHttp(target.Description);
            _credential = target._credential;
            _address = target._address;
        }

        public int MaximumBatchBytes => ServiceBatchBytes;

        public int MaximumRecordBytes => ServiceBatchBytes - 2;

        public void WriteEvent(MemoryStream output, EventObject source, EventForwardDetail detail) {
            Utf8JsonWriter writer = _json.Start(output);
            StartRow(writer, "Event", source.TimeCreated, source.MachineName);
            EventForwardJson.WriteText(writer, "LogName", source.LogName);
            EventForwardJson.WriteText(writer, "ProviderName", source.ProviderName);
            writer.WriteNumber("EventId", source.Id);
            if (source.RecordId.HasValue) writer.WriteNumber("RecordId", source.RecordId.Value);
            EventForwardJson.WriteText(writer, "Level", source.LevelDisplayName);
            EventForwardJson.WriteText(writer, "UserId", EventForwardJson.GetUserId(source));
            if (detail != EventForwardDetail.WithoutMessage) {
                EventForwardJson.WriteText(writer, "Message", source.Message);
            }
            writer.WritePropertyName("Details");
            _json.WriteData(writer, source);
            if (detail == EventForwardDetail.WithXml) {
                EventForwardJson.WriteText(writer, "EventXml", source.XMLData);
            }
            writer.WriteEndObject();
            writer.Flush();
        }

        public void WriteFinding(MemoryStream output, EventDetectionFinding finding) {
            Utf8JsonWriter writer = _json.Start(output);
            StartRow(writer, "Finding", finding.EndTimeUtc, EventForwardJson.GetComputer(finding));
            writer.WriteString("RuleId", finding.RuleId);
            writer.WriteString("Title", finding.Title);
            writer.WriteString("Severity", finding.Severity.ToString());
            writer.WriteNumber("Confidence", finding.Confidence);
            EventForwardJson.WriteText(writer, "Message", finding.Explanation);
            writer.WritePropertyName("Details");
            EventForwardJson.WriteFinding(writer, finding);
            writer.WriteEndObject();
            writer.Flush();
        }

        public void Append(EventForwardBatch batch, MemoryStream record) {
            // The closing bracket is added when the batch is sent.
            batch.Content.WriteByte(batch.Count == 0 ? (byte)'[' : (byte)',');
            batch.Add(record);
        }

        public async Task SendAsync(EventForwardBatch batch, CancellationToken cancellationToken) {
            long length = batch.Content.Length;
            batch.Content.WriteByte((byte)']');
            try {
                bool renewed = _token == null || DateTime.UtcNow >= _renewAfterUtc;
                if (renewed) {
                    await RenewTokenAsync(cancellationToken).ConfigureAwait(false);
                }
                try {
                    await PostAsync(batch, cancellationToken).ConfigureAwait(false);
                } catch (EventForwardException exception) when (exception.StatusCode == 401 && !renewed) {
                    // The token was revoked before its time.
                    await RenewTokenAsync(cancellationToken).ConfigureAwait(false);
                    await PostAsync(batch, cancellationToken).ConfigureAwait(false);
                }
            } finally {
                batch.Content.SetLength(length);
            }
        }

        private async Task PostAsync(EventForwardBatch batch, CancellationToken cancellationToken) {
            using var request = new HttpRequestMessage(HttpMethod.Post, _address);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
            request.Content = EventForwardHttp.CreateJsonContent(batch.Content, compress: true);
            await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }

        private async Task RenewTokenAsync(CancellationToken cancellationToken) {
            (string token, DateTime expiresUtc) = await _credential.AcquireAsync(_http, cancellationToken).ConfigureAwait(false);
            _token = token;
            _renewAfterUtc = expiresUtc == DateTime.MinValue ? expiresUtc : expiresUtc - RenewBefore;
        }

        private static void StartRow(Utf8JsonWriter writer, string recordType, DateTime time, string computer) {
            writer.WriteStartObject();
            DateTime utc = time == DateTime.MinValue ? DateTime.UtcNow : time.ToUniversalTime();
            writer.WriteString("TimeGenerated", utc);
            // Azure replaces TimeGenerated of older records with the time it received them. This keeps the original.
            writer.WriteString("EventTime", utc);
            writer.WriteString("RecordType", recordType);
            EventForwardJson.WriteText(writer, "Computer", computer);
        }

        public void Dispose() {
            _http.Dispose();
            _json.Dispose();
        }
    }
}

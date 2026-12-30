using System.Security;
using EventViewerX.Forwarding;

namespace PSEventViewer;

/// <summary>Sends events and detection findings to Splunk, Microsoft Sentinel or a syslog server.</summary>
/// <para>Accepts events from Get-EVXEvent and findings from Invoke-EVXDetection, sends them in batches and repeats a batch after a failure that can pass, such as throttling or a lost connection. A batch whose answer was lost is sent again, so a target can receive a record twice.</para>
/// <para>Splunk is reached through its HTTP Event Collector, Microsoft Sentinel through the Azure Monitor Logs Ingestion API, and syslog servers with RFC 5424 messages that contain JSON. To forward a log continuously, use the evx forward command.</para>
/// <example>
///   <summary>Send failed sign-ins of the last hour to Splunk</summary>
///   <code>Get-EVXEvent -LogName Security -EventId 4625 -TimePeriod Last1Hour | Send-EVXEvent -SplunkUri https://splunk.example.com:8088 -SplunkToken (Read-Host -AsSecureString)</code>
///   <para>Returns the number of delivered events when Splunk has accepted all batches.</para>
/// </example>
/// <example>
///   <summary>Send detection findings to Microsoft Sentinel</summary>
///   <code>Get-EVXEvent -Path C:\Logs\Security.evtx | Invoke-EVXDetection | Send-EVXEvent -SentinelUri https://siem-abcd.westeurope-1.ingest.monitor.azure.com -RuleId dcr-00000000000000000000000000000000 -StreamName Custom-EventViewerX -TenantId contoso.com -Credential (Get-Credential)</code>
///   <para>The credential holds the client ID as the user name and the client secret as the password.</para>
/// </example>
/// <example>
///   <summary>Send events to a syslog server over TLS</summary>
///   <code>Get-EVXEvent -LogName System -MaxEvents 100 | Send-EVXEvent -SyslogServer syslog.example.com</code>
///   <para>Uses port 6514 and checks the server certificate.</para>
/// </example>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Send-EVXEvent.md">Online version</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md">Get-EVXEvent</seealso>
/// <seealso href="https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md">PowerShell guide</seealso>
[Cmdlet(VerbsCommunications.Send, "EVXEvent", DefaultParameterSetName = "Splunk", SupportsShouldProcess = true)]
[OutputType(typeof(EventForwardStatistics))]
public sealed class CmdletSendEVXEvent : AsyncPSCmdlet {
    private EventForwarder? _forwarder;

    /// <summary>Event, typed event record or detection finding.</summary>
    [Parameter(Mandatory = true, ValueFromPipeline = true)]
    public PSObject[] InputObject { get; set; } = Array.Empty<PSObject>();

    /// <summary>Address of the Splunk HTTP Event Collector, for example https://splunk.example.com:8088.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Splunk")]
    public Uri SplunkUri { get; set; } = null!;

    /// <summary>Splunk HTTP Event Collector token.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Splunk")]
    public SecureString SplunkToken { get; set; } = null!;

    /// <summary>Splunk index. The default index of the token is used when omitted.</summary>
    [Parameter(ParameterSetName = "Splunk")]
    public string? Index { get; set; }

    /// <summary>Accepts an http address for Splunk, which sends the token and the events unencrypted.</summary>
    [Parameter(ParameterSetName = "Splunk")]
    public SwitchParameter AllowUnencrypted { get; set; }

    /// <summary>Logs ingestion endpoint of the data collection rule or data collection endpoint.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "SentinelSecret")]
    [Parameter(Mandatory = true, ParameterSetName = "SentinelToken")]
    public Uri SentinelUri { get; set; } = null!;

    /// <summary>Immutable ID of the data collection rule, which starts with dcr-.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "SentinelSecret")]
    [Parameter(Mandatory = true, ParameterSetName = "SentinelToken")]
    public string RuleId { get; set; } = null!;

    /// <summary>Stream declared in the data collection rule.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "SentinelSecret")]
    [Parameter(Mandatory = true, ParameterSetName = "SentinelToken")]
    public string StreamName { get; set; } = null!;

    /// <summary>Microsoft Entra tenant ID or domain name.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "SentinelSecret")]
    public string TenantId { get; set; } = null!;

    /// <summary>Client ID and client secret of the app registration.</summary>
    [Credential]
    [Parameter(Mandatory = true, ParameterSetName = "SentinelSecret")]
    public PSCredential Credential { get; set; } = null!;

    /// <summary>Azure cloud that holds the workspace.</summary>
    [Parameter(ParameterSetName = "SentinelSecret")]
    public SentinelCloud Cloud { get; set; }

    /// <summary>Access token for Azure Monitor from another source, such as a managed identity.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "SentinelToken")]
    public SecureString AccessToken { get; set; } = null!;

    /// <summary>Syslog server name or address, also with a port as in SRV01:6514.</summary>
    [Parameter(Mandatory = true, ParameterSetName = "Syslog")]
    public string SyslogServer { get; set; } = null!;

    /// <summary>Syslog server port. The default is 6514 for TLS and 514 otherwise.</summary>
    [ValidateRange(1, 65535)]
    [Parameter(ParameterSetName = "Syslog")]
    public int Port { get; set; }

    /// <summary>Connection to the syslog server. TCP and UDP are not encrypted, and UDP can lose messages.</summary>
    [Parameter(ParameterSetName = "Syslog")]
    public SyslogProtocol Protocol { get; set; } = SyslogProtocol.Tls;

    /// <summary>How messages are separated on TCP and TLS connections.</summary>
    [Parameter(ParameterSetName = "Syslog")]
    public SyslogFraming Framing { get; set; } = SyslogFraming.OctetCounting;

    /// <summary>Syslog facility. The default, 13, is log audit.</summary>
    [ValidateRange(0, 23)]
    [Parameter(ParameterSetName = "Syslog")]
    public int Facility { get; set; } = 13;

    /// <summary>
    /// SHA-256 fingerprint of the only server certificate to accept, for servers with a self-signed certificate.
    /// </summary>
    [Parameter(ParameterSetName = "Splunk")]
    [Parameter(ParameterSetName = "Syslog")]
    public string? CertificateSha256 { get; set; }

    /// <summary>Also sends the raw event XML, when the events were read with it.</summary>
    [Parameter]
    public SwitchParameter IncludeXml { get; set; }

    /// <summary>Maximum records in one delivery.</summary>
    [ValidateRange(1, 100000)]
    [Parameter]
    public int BatchSize { get; set; } = 1000;

    /// <inheritdoc />
    protected override Task BeginProcessingAsync() {
        EventForwardTarget target = CreateTarget();
        if (ShouldProcess(target.Description, "Send events")) {
            _forwarder = new EventForwarder(target, new EventForwarderOptions {
                IncludeXml = IncludeXml,
                MaximumBatchRecords = BatchSize
            });
        }
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    protected override async Task ProcessRecordAsync() {
        foreach (PSObject item in InputObject) {
            object? value = item?.BaseObject;
            if (value is not (EventObject or EventTypeRecord or CustomEventRecord or EventDetectionFinding)) {
                WriteError(new ErrorRecord(
                    new ArgumentException($"'{value?.GetType().FullName ?? "null"}' is not an event or a detection finding."),
                    "UnsupportedInput", ErrorCategory.InvalidArgument, item));
                continue;
            }
            if (_forwarder == null) {
                continue;
            }
            await WaitAsync(() => value switch {
                EventObject source => _forwarder.SendAsync(source, CancelToken),
                EventTypeRecord record => _forwarder.SendAsync(record.SourceEvent, CancelToken),
                CustomEventRecord record => _forwarder.SendAsync(record.SourceEvent, CancelToken),
                _ => _forwarder.SendAsync((EventDetectionFinding)value, CancelToken)
            }).ConfigureAwait(false);
        }
    }

    /// <inheritdoc />
    protected override async Task EndProcessingAsync() {
        if (_forwarder == null) {
            return;
        }
        await WaitAsync(() => _forwarder.FlushAsync(CancelToken)).ConfigureAwait(false);
        EventForwardStatistics statistics = _forwarder.GetStatistics();
        if (statistics.Rejected > 0) {
            WriteWarning($"{statistics.Rejected} record(s) were not sent because they are too large for {statistics.Target}.");
        }
        if (statistics.Reduced > 0) {
            WriteWarning($"{statistics.Reduced} event(s) were sent without their message or XML because they are too large for {statistics.Target}.");
        }
        WriteObject(statistics);
    }

    /// <summary>Reports a failure with the counts. An earlier batch can fail before the next one is started.</summary>
    private async Task WaitAsync(Func<Task> deliver) {
        try {
            await deliver().ConfigureAwait(false);
        } catch (EventForwardException exception) {
            EventForwardStatistics statistics = _forwarder!.GetStatistics();
            ThrowTerminatingError(new ErrorRecord(
                new InvalidOperationException(
                    $"{exception.Message} {statistics.Delivered} of {statistics.Accepted} record(s) had been delivered.", exception),
                "DeliveryFailed",
                exception.IsTransient ? ErrorCategory.ConnectionError : ErrorCategory.InvalidOperation,
                statistics.Target));
        }
    }

    private EventForwardTarget CreateTarget() {
        switch (ParameterSetName) {
            case "Splunk":
                return new SplunkForwardTarget(SplunkUri, Reveal(SplunkToken), AllowUnencrypted) {
                    Index = Index,
                    ServerCertificateSha256 = CertificateSha256
                };
            case "Syslog":
                (string server, int port) = SyslogServerName.Parse(SyslogServer, "-SyslogServer");
                if (port > 0 && Port > 0 && port != Port) { throw new PSArgumentException("Name the port either in SyslogServer or in Port.", nameof(Port)); }
                return new SyslogForwardTarget(server, Protocol, port > 0 ? port : Port) {
                    Framing = Framing,
                    Facility = Facility,
                    ServerCertificateSha256 = CertificateSha256
                };
            case "SentinelToken":
                string token = Reveal(AccessToken);
                return new SentinelForwardTarget(SentinelUri, RuleId, StreamName,
                    SentinelCredential.FromTokenProvider(_ => Task.FromResult(token)));
            default:
                NetworkCredential credential = Credential.GetNetworkCredential();
                return new SentinelForwardTarget(SentinelUri, RuleId, StreamName,
                    SentinelCredential.FromClientSecret(TenantId, credential.UserName, credential.Password, Cloud));
        }
    }

    private static string Reveal(SecureString value) => new NetworkCredential(string.Empty, value).Password;

    /// <inheritdoc />
    public override void Dispose() {
        _forwarder?.Dispose();
        base.Dispose();
    }
}

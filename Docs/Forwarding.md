# Send events to Splunk, Microsoft Sentinel or syslog

EventViewerX sends Windows events and detection findings to a SIEM in three ways:

| Command | Use it to |
| --- | --- |
| `Send-EVXEvent` | Send the events or findings of a PowerShell pipeline |
| `evx forward` | Send a log or saved files once, or follow logs continuously |
| `evx detect ... --to` | Send the findings of a detection run |

C# programs use `EventForwarder` with a `SplunkForwardTarget`, `SentinelForwardTarget` or `SyslogForwardTarget`.

## Delivery

Records are sent in order and in batches of up to 1,000 records or 1 MB. A batch is tried up to five times when the
failure can pass on its own, such as throttling, a server error or a lost connection. A wait of up to one hour that the
server asks for is respected. When it asks for more, the command stops, or tries again after that time with `--follow`.
Other failures, such as a rejected token, stop the command at once.

When the answer to a batch is lost, the batch is sent again. A SIEM can therefore hold a record twice. The computer, log
name and record ID together identify an event.

Splunk and Sentinel confirm each batch. Syslog has no confirmation: records in the last batch before a TCP or TLS
connection breaks can be lost, and UDP can lose any message. Use TLS where you can.

An event that is too large for the target is sent without its XML and, if needed, without its message, and is counted as
reduced. A record that is still too large is counted as rejected, and `evx` returns exit code 2 when it ends. The command
names each rejected event or finding and continues, so that one event does not hold back all later ones.

## Follow logs continuously

```powershell
$env:HEC_TOKEN = '...'
evx forward --log Security,System --follow --checkpoint-store C:\ProgramData\evx\forward.db --to splunk --url https://splunk.example.com:8088 --secret-env HEC_TOKEN
```

- The first run starts with new events. Add `--since 24h` or `--start` to begin earlier. `--since` counts back from
  each start of the command until a position is saved, so use `--start` when the first run must not move its beginning.
- `--checkpoint-store` keeps the position of each log. It moves only after the target accepted the events, so a restart
  continues where delivery stopped. `--since` and `--start` no longer matter once a position is saved.
- With `--end` and `--checkpoint-store`, a run stops at the first event after that time, the first run included. A log of
  forwarded events is not in time order, so earlier events can be behind that one. A later run with a later `--end`, or
  without it, sends them.
- While the target is unavailable, nothing is queued on this computer. The events stay in the Windows log and are sent
  when the target is back. Make the log large enough for the longest outage you expect.
- If the log was cleared or has already overwritten events that were not sent, the command stops and says so. With
  `--ignore-stale-bookmark` it prints the same message and continues with the oldest event that is left. A log that was
  deleted and created again starts its record numbers at 1. This is noticed while they are below the saved position.
- A lost connection to the target or to another computer is tried again. A missing log or denied access stops the command.
- `--event-id`, `--provider` and `--level` select events. A different selection has its own position. Use a different
  `--checkpoint-consumer` for each target that shares a store.
- `evx store checkpoints --path forward.db` lists the saved positions, and `evx store reset-checkpoint` forgets one.
- Logs are read every five seconds. Change this with `--interval`.

Without `--follow`, the command sends what the log holds and ends. With a checkpoint store it can run as a scheduled task.

## Splunk

Create an HTTP Event Collector token, then use the address of the collector:

```powershell
Get-EVXEvent -LogName Security -EventId 4625 -TimePeriod Last1Hour |
    Send-EVXEvent -SplunkUri https://splunk.example.com:8088 -SplunkToken (Read-Host -AsSecureString)
```

Events have the source type `eventviewerx:event` and findings `eventviewerx:finding`. The host is the computer that wrote
the event, and the source is its log. With indexer acknowledgment, Splunk confirms that it received a batch; EventViewerX
does not ask later whether the batch was indexed.

For a self-signed certificate, name its SHA-256 fingerprint with `-CertificateSha256` or `--certificate-sha256`. Only that
certificate is then accepted. There is no option to skip the check.

## Microsoft Sentinel

Delivery uses the Azure Monitor Logs Ingestion API. You need:

1. A custom table in the Log Analytics workspace, for example `EventViewerX_CL`.
2. A data collection rule with a stream that has the columns below, and its immutable ID and logs ingestion endpoint.
3. An app registration with the **Monitoring Metrics Publisher** role on that rule.

```json
"streamDeclarations": {
  "Custom-EventViewerX": {
    "columns": [
      { "name": "TimeGenerated", "type": "datetime" },
      { "name": "EventTime", "type": "datetime" },
      { "name": "RecordType", "type": "string" },
      { "name": "Computer", "type": "string" },
      { "name": "LogName", "type": "string" },
      { "name": "ProviderName", "type": "string" },
      { "name": "EventId", "type": "int" },
      { "name": "RecordId", "type": "long" },
      { "name": "Level", "type": "string" },
      { "name": "UserId", "type": "string" },
      { "name": "RuleId", "type": "string" },
      { "name": "Title", "type": "string" },
      { "name": "Severity", "type": "string" },
      { "name": "Confidence", "type": "int" },
      { "name": "Message", "type": "string" },
      { "name": "Details", "type": "dynamic" },
      { "name": "EventXml", "type": "string" }
    ]
  }
}
```

`RecordType` is `Event` or `Finding`, so one table holds both. `Details` holds the named values of an event or the complete
finding. Azure can replace `TimeGenerated` of old events with the time it received them; `EventTime` keeps the original.
Azure also shortens values above 64 KB.

```powershell
evx detect --log Security --since 1h --to sentinel --url https://NAME.REGION.ingest.monitor.azure.com --rule-id dcr-ID --stream Custom-EventViewerX --tenant TENANT --client-id CLIENT --secret-env SENTINEL_SECRET
```

`-AccessToken` and `SentinelCredential.FromTokenProvider` accept a token from another source, such as a managed identity.

## Syslog

```powershell
evx forward --log Security --follow --checkpoint-store C:\ProgramData\evx\forward.db --to syslog --server syslog.example.com
```

Messages follow RFC 5424. The message ID is the event ID, or `FINDING`, and the text is JSON on one line. The severity
comes from the event level, and a failed audit is a warning. The default is TLS on port 6514 with the length before each
message. Use `--framing LineFeed` for servers that expect one message per line, and `--protocol Tcp` or `Udp` for
unencrypted connections on port 514.

A message can be up to 64 KB, or 8 KB over UDP. Some servers accept less by default, for example 8 KB in rsyslog. Raise
the limit there or lower it with `--maximum-message-bytes`.

## Secrets

`evx` reads the Splunk token or client secret from an environment variable (`--secret-env`) or a file (`--secret-file`),
because other programs can read a command line. Limit access to that file to the account that runs the command.
EventViewerX refuses an `http` address for Splunk unless you add `-AllowUnencrypted` or `--allow-unencrypted`.

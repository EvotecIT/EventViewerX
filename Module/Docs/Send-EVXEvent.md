---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Send-EVXEvent
## SYNOPSIS
Sends events and detection findings to Splunk, Microsoft Sentinel or a syslog server.

Accepts events from Get-EVXEvent and findings from Invoke-EVXDetection, sends them in batches and repeats a batch after a failure that can pass, such as throttling or a lost connection. A batch whose answer was lost is sent again, so a target can receive a record twice.

Splunk is reached through its HTTP Event Collector, Microsoft Sentinel through the Azure Monitor Logs Ingestion API, and syslog servers with RFC 5424 messages that contain JSON. To forward a log continuously, use the evx forward command.

## SYNTAX
### Splunk (Default)
```powershell
Send-EVXEvent -InputObject <psobject[]> -SplunkUri <uri> -SplunkToken <securestring> [-Index <string>] [-AllowUnencrypted] [-CertificateSha256 <string>] [-IncludeXml] [-BatchSize <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### SentinelSecret
```powershell
Send-EVXEvent -InputObject <psobject[]> -SentinelUri <uri> -RuleId <string> -StreamName <string> -TenantId <string> -Credential <pscredential> [-Cloud <SentinelCloud>] [-IncludeXml] [-BatchSize <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### SentinelToken
```powershell
Send-EVXEvent -InputObject <psobject[]> -SentinelUri <uri> -RuleId <string> -StreamName <string> -AccessToken <securestring> [-IncludeXml] [-BatchSize <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### Syslog
```powershell
Send-EVXEvent -InputObject <psobject[]> -SyslogServer <string> [-Port <int>] [-Protocol <SyslogProtocol>] [-Framing <SyslogFraming>] [-Facility <int>] [-CertificateSha256 <string>] [-IncludeXml] [-BatchSize <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Sends events and detection findings to Splunk, Microsoft Sentinel or a syslog server.

Accepts events from Get-EVXEvent and findings from Invoke-EVXDetection, sends them in batches and repeats a batch after a failure that can pass, such as throttling or a lost connection. A batch whose answer was lost is sent again, so a target can receive a record twice.

Splunk is reached through its HTTP Event Collector, Microsoft Sentinel through the Azure Monitor Logs Ingestion API, and syslog servers with RFC 5424 messages that contain JSON. To forward a log continuously, use the evx forward command.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXEvent -LogName Security -EventId 4625 -TimePeriod Last1Hour | Send-EVXEvent -SplunkUri https://splunk.example.com:8088 -SplunkToken (Read-Host -AsSecureString)
```

Returns the number of delivered events when Splunk has accepted all batches.

### EXAMPLE 2
```powershell
Get-EVXEvent -Path C:\Logs\Security.evtx | Invoke-EVXDetection | Send-EVXEvent -SentinelUri https://siem-abcd.westeurope-1.ingest.monitor.azure.com -RuleId dcr-00000000000000000000000000000000 -StreamName Custom-EventViewerX -TenantId contoso.com -Credential (Get-Credential)
```

The credential holds the client ID as the user name and the client secret as the password.

### EXAMPLE 3
```powershell
Get-EVXEvent -LogName System -MaxEvents 100 | Send-EVXEvent -SyslogServer syslog.example.com
```

Uses port 6514 and checks the server certificate.

## PARAMETERS

### -AccessToken
Access token for Azure Monitor from another source, such as a managed identity.

```yaml
Type: SecureString
Parameter Sets: SentinelToken
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -AllowUnencrypted
Accepts an http address for Splunk, which sends the token and the events unencrypted.

```yaml
Type: SwitchParameter
Parameter Sets: Splunk
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -BatchSize
Maximum records in one delivery.

```yaml
Type: Int32
Parameter Sets: Splunk, SentinelSecret, SentinelToken, Syslog
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -CertificateSha256
SHA-256 fingerprint of the only server certificate to accept, for servers with a self-signed certificate.

```yaml
Type: String
Parameter Sets: Splunk, Syslog
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Cloud
Azure cloud that holds the workspace.

```yaml
Type: SentinelCloud
Parameter Sets: SentinelSecret
Aliases: None
Possible values: Public, USGovernment, China

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Credential
Client ID and client secret of the app registration.

```yaml
Type: PSCredential
Parameter Sets: SentinelSecret
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Facility
Syslog facility. The default, 13, is log audit.

```yaml
Type: Int32
Parameter Sets: Syslog
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Framing
How messages are separated on TCP and TLS connections.

```yaml
Type: SyslogFraming
Parameter Sets: Syslog
Aliases: None
Possible values: OctetCounting, LineFeed

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -IncludeXml
Also sends the raw event XML, when the events were read with it.

```yaml
Type: SwitchParameter
Parameter Sets: Splunk, SentinelSecret, SentinelToken, Syslog
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Index
Splunk index. The default index of the token is used when omitted.

```yaml
Type: String
Parameter Sets: Splunk
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -InputObject
Event, typed event record or detection finding.

```yaml
Type: PSObject[]
Parameter Sets: Splunk, SentinelSecret, SentinelToken, Syslog
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### -Port
Syslog server port. The default is 6514 for TLS and 514 otherwise.

```yaml
Type: Int32
Parameter Sets: Syslog
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Protocol
Connection to the syslog server. TCP and UDP are not encrypted, and UDP can lose messages.

```yaml
Type: SyslogProtocol
Parameter Sets: Syslog
Aliases: None
Possible values: Tls, Tcp, Udp

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -RuleId
Immutable ID of the data collection rule, which starts with dcr-.

```yaml
Type: String
Parameter Sets: SentinelSecret, SentinelToken
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SentinelUri
Logs ingestion endpoint of the data collection rule or data collection endpoint.

```yaml
Type: Uri
Parameter Sets: SentinelSecret, SentinelToken
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SplunkToken
Splunk HTTP Event Collector token.

```yaml
Type: SecureString
Parameter Sets: Splunk
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SplunkUri
Address of the Splunk HTTP Event Collector, for example https://splunk.example.com:8088.

```yaml
Type: Uri
Parameter Sets: Splunk
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -StreamName
Stream declared in the data collection rule.

```yaml
Type: String
Parameter Sets: SentinelSecret, SentinelToken
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SyslogServer
Syslog server name or address, also with a port as in SRV01:6514.

```yaml
Type: String
Parameter Sets: Syslog
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TenantId
Microsoft Entra tenant ID or domain name.

```yaml
Type: String
Parameter Sets: SentinelSecret
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.Management.Automation.PSObject[]`

## OUTPUTS

- `EventViewerX.Forwarding.EventForwardStatistics`

## RELATED LINKS

- None

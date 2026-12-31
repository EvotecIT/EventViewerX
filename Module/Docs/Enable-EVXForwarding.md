---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Enable-EVXForwarding
## SYNOPSIS
Sets computers up to send their events to a collector.

## SYNTAX
### __AllParameterSets
```powershell
Enable-EVXForwarding [-Collector] <string> [[-ComputerName] <string[]>] [-LogName <string[]>] [-TransportName <string>] [-TransportPort <int>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Adds the collector to the event forwarding settings, starts Windows Remote Management, and lets the forwarding service read the given logs. On other computers, a new or changed collector setting restarts Windows Remote Management, which closes open remote sessions. Works on this computer and, through the Remote Registry service, on others. A group policy that sets the same list replaces it at the next refresh.

## EXAMPLES

### EXAMPLE 1
```powershell
Enable-EVXForwarding -Collector wec01.contoso.com
```

The collector also has to accept this computer; Add-EVXCollectorSource on the collector does both.

### EXAMPLE 2
```powershell
Enable-EVXForwarding -ComputerName DC01,DC02 -Collector wec01.contoso.com -LogName Security
```

The Security log usually needs a permission for the forwarding service, which -LogName sets.

## PARAMETERS

### -Collector
Full name of the collector.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ComputerName
Computers to set up. Without them, this one.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: MachineName, ServerName
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -LogName
Logs that the forwarding service must be able to read. The Security log usually needs this.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TransportName
How events are sent: HTTP, which Windows encrypts inside a domain, or HTTPS, which needs a certificate on the collector.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values: HTTP, HTTPS

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -TransportPort
Port of the collector. 0 is the usual one.

```yaml
Type: Int32
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventForwardingChange`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXForwarding.md)
- [Install-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md)
- [Uninstall-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md)
- [Test-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md)
- [Add-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

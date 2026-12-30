---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXForwarding
## SYNOPSIS
Shows where computers send their events, and whether that works.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXForwarding [[-ComputerName] <string[]>] [<CommonParameters>]
```

## DESCRIPTION
Returns a row for each collector of a computer, with the subscriptions that the computer received, the problem and what to do about it. A computer that sends to no collector has the state NotSetUp. The computers themselves are asked, so this works without access to the collector. Windows notes only failures, so Working means that a subscription arrived and no failure followed. Use Test-EVXCollector on the collector to see what has arrived there. Nothing is changed.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXForwarding
```

Returns a row for each collector, or one with the state NotSetUp.

### EXAMPLE 2
```powershell
Get-ADDomainController -Filter * | ForEach-Object HostName | Get-EVXForwarding | Where-Object State -ne Working
```

The computers are read side by side. Problem says what is wrong, and Fix what to do about it.

## PARAMETERS

### -ComputerName
Computers to look at. Without them, this one. They are read side by side.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: MachineName, ServerName
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventForwardingOverviewResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXForwarding.md)
- [Install-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md)
- [Uninstall-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md)
- [Test-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md)
- [Add-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

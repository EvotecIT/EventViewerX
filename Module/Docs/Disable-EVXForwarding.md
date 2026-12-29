---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Disable-EVXForwarding
## SYNOPSIS
Stops computers from sending their events to a collector.

Removes the collector from the event forwarding settings. When no collector is left, the changes that Enable-EVXForwarding made to the service and to log permissions are undone too.

## SYNTAX
### __AllParameterSets
```powershell
Disable-EVXForwarding [[-Collector] <string>] [[-ComputerName] <string[]>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Stops computers from sending their events to a collector.

Removes the collector from the event forwarding settings. When no collector is left, the changes that Enable-EVXForwarding made to the service and to log permissions are undone too.

## EXAMPLES

### EXAMPLE 1
```powershell
Disable-EVXForwarding -ComputerName DC01,DC02 -Collector wec01.contoso.com
```


## PARAMETERS

### -Collector
The collector. Without it, the computer stops sending to all collectors.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -ComputerName
Computers to change. Without them, this one.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `EventViewerX.EventForwardingChange`

## RELATED LINKS

- None

---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Uninstall-EVXCollector
## SYNOPSIS
Removes a subscription and everything that was set up for it.

The computers stop sending events to this collector, the subscription is deleted, and with the last subscription this computer stops being a collector. Only changes that EventViewerX made are undone. Events that were already collected stay in the log.

## SYNTAX
### __AllParameterSets
```powershell
Uninstall-EVXCollector [-Name] <string[]> [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Removes a subscription and everything that was set up for it.

The computers stop sending events to this collector, the subscription is deleted, and with the last subscription this computer stops being a collector. Only changes that EventViewerX made are undone. Events that were already collected stay in the log.

## EXAMPLES

### EXAMPLE 1
```powershell
Uninstall-EVXCollector -Name DomainControllers -WhatIf
```


### EXAMPLE 2
```powershell
Uninstall-EVXCollector -Name DomainControllers
```


## PARAMETERS

### -Name
Name of the subscription.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: SubscriptionName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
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

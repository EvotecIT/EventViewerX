---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Enable-EVXCollectorSubscription
## SYNOPSIS
Turns subscriptions of this collector on.

## SYNTAX
### __AllParameterSets
```powershell
Enable-EVXCollectorSubscription [-Name] <string[]> [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
The computers of the subscription send their events again, with the settings that the subscription had before.

## EXAMPLES

### EXAMPLE 1
```powershell
Enable-EVXCollectorSubscription -Name DomainControllers
```

The computers of the subscription send events again.

## PARAMETERS

### -Name
Names of the subscriptions.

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

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md)
- [Get-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md)
- [New-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md)
- [Set-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md)
- [Disable-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

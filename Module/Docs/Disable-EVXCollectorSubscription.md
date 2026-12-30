---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Disable-EVXCollectorSubscription
## SYNOPSIS
Turns subscriptions of this collector off without deleting them.

## SYNTAX
### __AllParameterSets
```powershell
Disable-EVXCollectorSubscription [-Name] <string[]> [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
The subscription and its computers stay configured. Enable-EVXCollectorSubscription turns it on again.

## EXAMPLES

### EXAMPLE 1
```powershell
Disable-EVXCollectorSubscription -Name DomainControllers
```

Keeps the subscription, so it can be turned on again.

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

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Disable-EVXCollectorSubscription.md)
- [Get-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXCollectorSubscription.md)
- [New-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/New-EVXCollectorSubscription.md)
- [Set-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Set-EVXCollectorSubscription.md)
- [Enable-EVXCollectorSubscription](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Enable-EVXCollectorSubscription.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

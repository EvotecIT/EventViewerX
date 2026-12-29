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
Turns subscriptions of this collector off without deleting them.

## EXAMPLES

### EXAMPLE 1
```powershell
Disable-EVXCollectorSubscription -Name DomainControllers
```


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

- None

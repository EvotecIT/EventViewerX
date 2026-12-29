---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Remove-EVXCollectorSubscription
## SYNOPSIS
Deletes subscriptions of this collector.

Changes only the collector. Uninstall-EVXCollector also undoes the settings of the computers that send events.

## SYNTAX
### __AllParameterSets
```powershell
Remove-EVXCollectorSubscription [-Name] <string[]> [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Deletes subscriptions of this collector.

Changes only the collector. Uninstall-EVXCollector also undoes the settings of the computers that send events.

## EXAMPLES

### EXAMPLE 1
```powershell
Remove-EVXCollectorSubscription -Name DomainControllers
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

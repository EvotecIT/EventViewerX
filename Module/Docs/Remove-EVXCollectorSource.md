---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Remove-EVXCollectorSource
## SYNOPSIS
Removes computers from a subscription of this collector.

## SYNTAX
### __AllParameterSets
```powershell
Remove-EVXCollectorSource [-Name] <string> [-SourceComputer] <string[]> [-SubscriptionOnly] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
The computers may no longer send events for it, and their settings are undone unless another subscription of this collector needs them. A computer whose settings have to be undone, but that can not be reached, stays in the subscription, so that the command can be repeated.

## EXAMPLES

### EXAMPLE 1
```powershell
Remove-EVXCollectorSource -Name DomainControllers -SourceComputer DC01
```

DC01 no longer sends events for this subscription. It keeps sending those that another subscription needs. The other computers are not touched.

## PARAMETERS

### -Name
Name of the subscription.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: SubscriptionName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -SourceComputer
Computers to remove.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: ComputerName, MachineName
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### -SubscriptionOnly
Changes only the subscription. Use it for computers that are gone, or that a group policy sets up. When the account of a computer was deleted too, use the name that Test-EVXCollector shows. That is its security identifier when the computer was not set up from here.

```yaml
Type: SwitchParameter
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

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md)
- [Install-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md)
- [Uninstall-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md)
- [Test-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md)
- [Add-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

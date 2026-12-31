---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Add-EVXCollectorSource
## SYNOPSIS
Adds computers to a subscription of this collector.

## SYNTAX
### __AllParameterSets
```powershell
Add-EVXCollectorSource [-Name] <string> [-SourceComputer] <string[]> [-CollectorHostName <string>] [-SubscriptionOnly] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Allows the computers to send events and sets them up. Windows Remote Management restarts on them, which closes open remote sessions. The other computers of the subscription stay as they are.

## EXAMPLES

### EXAMPLE 1
```powershell
Add-EVXCollectorSource -Name DomainControllers -SourceComputer DC03
```

Sets DC03 up and lets it send events. The subscription must exist already.

## PARAMETERS

### -CollectorHostName
Name under which the computers reach this collector. Without it, the one that the subscription was set up with.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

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
Computers to add.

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
Changes only the subscription. Use it when a group policy sets the computers up.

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

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md)
- [Install-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md)
- [Uninstall-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md)
- [Test-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md)
- [Remove-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

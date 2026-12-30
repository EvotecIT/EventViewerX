---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Uninstall-EVXCollector
## SYNOPSIS
Removes a subscription and everything that was set up for it.

## SYNTAX
### __AllParameterSets
```powershell
Uninstall-EVXCollector [-Name] <string[]> [-Force] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
The computers stop sending events to this collector, the subscription is deleted, and with the last subscription this computer stops being a collector. Only changes that Install-EVXCollector and Add-EVXCollectorSource made are undone. A subscription that existed before stays, unless Install-EVXCollector -Force replaced it, and a computer that was set up with Enable-EVXForwarding needs Disable-EVXForwarding. Events that were already collected stay in the log, and Windows Remote Management keeps accepting connections on the collector.

When the settings of a computer have to be undone and it can not be reached, the subscription stays, so that the command can be repeated.

## EXAMPLES

### EXAMPLE 1
```powershell
Uninstall-EVXCollector -Name DomainControllers -WhatIf
```

Lists what would be undone. Nothing is changed.

### EXAMPLE 2
```powershell
Uninstall-EVXCollector -Name DomainControllers
```

Undoes only what EventViewerX set up.

## PARAMETERS

### -Force
Removes the subscription even when a computer can not be reached, or when Install-EVXCollector did not create it or its query was changed. The collector remembers such a computer, and the next uninstall tries again.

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

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Uninstall-EVXCollector.md)
- [Install-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Install-EVXCollector.md)
- [Test-EVXCollector](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXCollector.md)
- [Add-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Add-EVXCollectorSource.md)
- [Remove-EVXCollectorSource](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Remove-EVXCollectorSource.md)
- [Event forwarding guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Forwarding.md)

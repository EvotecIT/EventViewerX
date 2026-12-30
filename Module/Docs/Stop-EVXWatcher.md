---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Stop-EVXWatcher
## SYNOPSIS
Stops event watchers.

## SYNTAX
### ById (Default)
```powershell
Stop-EVXWatcher [-Id] <guid[]> [-PassThru] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### ByName
```powershell
Stop-EVXWatcher -Name <string> [-PassThru] [-WhatIf] [-Confirm] [<CommonParameters>]
```

### All
```powershell
Stop-EVXWatcher -All [-PassThru] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Choose them by ID or name, or stop all. An ID or name that does not exist is reported. Use PassThru to get the watchers that were stopped.

## EXAMPLES

### EXAMPLE 1
```powershell
Stop-EVXWatcher -Id 7b4b6d2c-6c2e-47e1-9c3a-1b5a0a4b9d11
```

Stops the watcher with the specified identifier.

### EXAMPLE 2
```powershell
Stop-EVXWatcher -Name SecurityWatcher -PassThru
```

Stops and returns all watchers whose name matches SecurityWatcher.

### EXAMPLE 3
```powershell
Stop-EVXWatcher -All -Confirm:$false
```

Stops every running watcher after ShouldProcess confirmation.

## PARAMETERS

### -All
Stops all running watchers.

```yaml
Type: SwitchParameter
Parameter Sets: All
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Id
Identifiers of watchers to stop.

```yaml
Type: Guid[]
Parameter Sets: ById
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Name
Name of the watchers to stop.

```yaml
Type: String
Parameter Sets: ByName
Aliases: None
Possible values:

Required: True
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -PassThru
Returns each watcher that was stopped.

```yaml
Type: SwitchParameter
Parameter Sets: ById, ByName, All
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

- `System.Guid[]`

## OUTPUTS

- `EventViewerX.WatcherInfo`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Stop-EVXWatcher.md)
- [Start-EVXWatcher](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Start-EVXWatcher.md)
- [Get-EVXWatcher](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXWatcher.md)
- [Watch-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

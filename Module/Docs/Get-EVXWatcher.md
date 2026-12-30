---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Get-EVXWatcher
## SYNOPSIS
Lists the running event watchers.

## SYNTAX
### __AllParameterSets
```powershell
Get-EVXWatcher [[-Id] <guid[]>] [-Name <string>] [<CommonParameters>]
```

## DESCRIPTION
Shows the log, computer, filters and state of each watcher of this PowerShell session, by ID or name.

## EXAMPLES

### EXAMPLE 1
```powershell
Get-EVXWatcher
```

Shows every currently running watcher.

### EXAMPLE 2
```powershell
Get-EVXWatcher -Name SecurityWatcher
```

Returns only watchers whose name matches SecurityWatcher.

### EXAMPLE 3
```powershell
Get-EVXWatcher -Id 'd9b0e4d1-2d0e-4fa2-9b8f-5b6d2a0ad111'
```

Retrieves a specific watcher instance using its identifier.

## PARAMETERS

### -Id
Identifiers of watchers to retrieve.

```yaml
Type: Guid[]
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: 0
Default value: None
Accept pipeline input: True (ByPropertyName)
Accept wildcard characters: False
```

### -Name
Name of the watcher to return.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.Guid[]`

## OUTPUTS

- `EventViewerX.WatcherInfo`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXWatcher.md)
- [Start-EVXWatcher](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Start-EVXWatcher.md)
- [Stop-EVXWatcher](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Stop-EVXWatcher.md)
- [Watch-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Watch-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

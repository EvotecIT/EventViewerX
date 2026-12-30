---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Invoke-EVXStoreRetention
## SYNOPSIS
Deletes old events and findings from an event store.

## SYNTAX
### __AllParameterSets
```powershell
Invoke-EVXStoreRetention [-Path] <string> [-EventRetention <TimeSpan>] [-FindingRetention <TimeSpan>] [-Vacuum] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Events and findings have their own retention in days. With -Vacuum the file is made smaller afterwards.

## EXAMPLES

### EXAMPLE 1
```powershell
Invoke-EVXStoreRetention -Path C:\Data\events.db -EventRetention 30 -FindingRetention 90 -Vacuum
```

Returns deleted row counts and database sizes before and after maintenance.

## PARAMETERS

### -EventRetention
Maximum age of events. A number means days. A shorter time can be given as hh:mm:ss.

```yaml
Type: TimeSpan
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -FindingRetention
Maximum age of findings. A number means days. A shorter time can be given as hh:mm:ss.

```yaml
Type: TimeSpan
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: False
Position: named
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
EventStore SQLite path.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Vacuum
Compacts free SQLite pages after rows are removed.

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

- `None`

## OUTPUTS

- `EventViewerX.Storage.EventStoreRetentionResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md)
- [Get-EVXStoredEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md)
- [Test-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md)
- [Backup-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md)
- [Restore-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

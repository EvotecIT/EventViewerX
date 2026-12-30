---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Restore-EVXStore
## SYNOPSIS
Restores an event store from a backup.

## SYNTAX
### __AllParameterSets
```powershell
Restore-EVXStore [-Path] <string> [-BackupPath] <string> [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Checks the backup first, and puts the previous store back when the restored one does not work. A damaged store is renamed and kept. Stop everything that reads or writes the store before.

## EXAMPLES

### EXAMPLE 1
```powershell
Restore-EVXStore -Path C:\Data\events.db -BackupPath C:\Backups\events.db
```

Prompts because the live history database is replaced.

## PARAMETERS

### -BackupPath
Validated backup database path.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -Path
Live EventStore SQLite path to replace.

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.Storage.EventStoreIntegrityResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md)
- [Get-EVXStoredEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md)
- [Test-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md)
- [Backup-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md)
- [Invoke-EVXStoreRetention](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

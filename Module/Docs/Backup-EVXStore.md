---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Backup-EVXStore
## SYNOPSIS
Backs up an event store while it is in use.

## SYNTAX
### __AllParameterSets
```powershell
Backup-EVXStore [-Path] <string> [-Destination] <string> [-Force] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Takes a consistent snapshot of the SQLite database, checks the copy, and returns its size and SHA-256 checksum. Collecting and reading can go on meanwhile.

## EXAMPLES

### EXAMPLE 1
```powershell
Backup-EVXStore -Path C:\Data\events.db -Destination C:\Backups\events.db
```

Fails if the destination exists unless Force is supplied.

## PARAMETERS

### -Destination
Destination backup database path.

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

### -Force
Replaces an existing backup. The old one stays until the new one is complete.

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

### -Path
Live EventStore SQLite path.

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

- `EventViewerX.Storage.EventStoreBackupResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md)
- [Get-EVXStoredEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md)
- [Test-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md)
- [Restore-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md)
- [Invoke-EVXStoreRetention](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

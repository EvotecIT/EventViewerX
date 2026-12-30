---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Test-EVXStore
## SYNOPSIS
Checks whether an event store is healthy.

## SYNTAX
### __AllParameterSets
```powershell
Test-EVXStore [-Path] <string> [<CommonParameters>]
```

## DESCRIPTION
Runs the integrity check of SQLite and compares the structure of the store with what this version expects.

## EXAMPLES

### EXAMPLE 1
```powershell
Test-EVXStore -Path C:\Data\events.db
```

Returns health, schema versions, row counts, database size, and any diagnostics.

## PARAMETERS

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

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `None`

## OUTPUTS

- `EventViewerX.Storage.EventStoreIntegrityResult`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Test-EVXStore.md)
- [Get-EVXStoredEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXStoredEvent.md)
- [Backup-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Backup-EVXStore.md)
- [Restore-EVXStore](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Restore-EVXStore.md)
- [Invoke-EVXStoreRetention](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXStoreRetention.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

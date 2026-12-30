---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Reset-EVXEventCheckpoint
## SYNOPSIS
Makes the next Get-EVXEvent run with a record ID file start from the beginning.

## SYNTAX
### __AllParameterSets
```powershell
Reset-EVXEventCheckpoint [-Path] <string> [[-Key] <string>] [-PassThru] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Use it instead of deleting the file: the position is also kept in a .state.json file beside it, and a query that is still running could write its old position back.

## EXAMPLES

### EXAMPLE 1
```powershell
Reset-EVXEventCheckpoint -Path C:\State\security.json
```

Starts a new generation for every checkpoint key stored in the file.

### EXAMPLE 2
```powershell
Reset-EVXEventCheckpoint -Path C:\State\security.json -Key security-failures -PassThru
```

Resets only this key, and returns the paths of the files.

## PARAMETERS

### -Key
Optional checkpoint key. The exact key and its existing per-source derived keys start new generations. When omitted, every existing key starts a new generation.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: RecordIdKey
Possible values:

Required: False
Position: 1
Default value: None
Accept pipeline input: False
Accept wildcard characters: False
```

### -PassThru
Returns the positions that are left, and the paths of the files.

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
Compatibility checkpoint path supplied to Get-EVXEvent as RecordIdFile.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: RecordIdFile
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

- `EventViewerX.EventCheckpointSnapshot`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Reset-EVXEventCheckpoint.md)
- [Get-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

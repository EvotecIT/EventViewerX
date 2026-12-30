---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Open-EVXInvestigation
## SYNOPSIS
Opens a saved investigation after checking every file in it.

## SYNTAX
### __AllParameterSets
```powershell
Open-EVXInvestigation [-Path] <string> [<CommonParameters>]
```

## DESCRIPTION
Compares each file that the manifest lists with its checksum. The manifest itself is not signed, so a change to it is not noticed.

## EXAMPLES

### EXAMPLE 1
```powershell
Open-EVXInvestigation -Path .\Case-001
```

Fails when a file that the manifest lists is missing or was changed.

## PARAMETERS

### -Path
Folder of the investigation, with its manifest.json.

```yaml
Type: String
Parameter Sets: __AllParameterSets
Aliases: None
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String`

## OUTPUTS

- `EventViewerX.EventInvestigationSession`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Open-EVXInvestigation.md)
- [Export-EVXInvestigation](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXInvestigation.md)
- [Invoke-EVXInvestigation](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Invoke-EVXInvestigation.md)
- [Investigations guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Investigations.md)

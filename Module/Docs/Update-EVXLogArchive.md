---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Update-EVXLogArchive
## SYNOPSIS
Saves the message texts beside an exported EVTX file, so it can be read on other computers.

## SYNTAX
### __AllParameterSets
```powershell
Update-EVXLogArchive [-Path] <string[]> [-Culture <cultureinfo>] [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Creates a LocaleMetaData folder beside the file. Copy that folder together with the file to computers that do not have the program that wrote the events.

## EXAMPLES

### EXAMPLE 1
```powershell
Update-EVXLogArchive -Path C:\Exports\Security.evtx -Culture en-US
```

Archives message resources through EvtArchiveExportedLog while preserving the exported log.

## PARAMETERS

### -Culture
Provider resource culture. Windows chooses a locale when omitted.

```yaml
Type: CultureInfo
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
Exported EVTX files to update.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: FullName
Possible values:

Required: True
Position: 0
Default value: None
Accept pipeline input: True (ByValue, ByPropertyName)
Accept wildcard characters: False
```

### CommonParameters
This cmdlet supports the common parameters: -Debug, -ErrorAction, -ErrorVariable, -InformationAction, -InformationVariable, -OutVariable, -OutBuffer, -PipelineVariable, -Verbose, -WarningAction, and -WarningVariable. For more information, see [about_CommonParameters](http://go.microsoft.com/fwlink/?LinkID=113216).

## INPUTS

- `System.String[]`

## OUTPUTS

- `System.IO.FileInfo`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Update-EVXLogArchive.md)
- [Export-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Export-EVXEvent.md)
- [Get-EVXEvent](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Get-EVXEvent.md)
- [PowerShell guide](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/PowerShell-Guide.md)

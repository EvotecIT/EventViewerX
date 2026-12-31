---
external help file: PSEventViewer-help.xml
Module Name: PSEventViewer
online version: https://testimox.com/eventviewerx/
schema: 2.0.0
---
# Unregister-EVXReport
## SYNOPSIS
Removes a scheduled report.

## SYNTAX
### __AllParameterSets
```powershell
Unregister-EVXReport [-Name] <string[]> [-WhatIf] [-Confirm] [<CommonParameters>]
```

## DESCRIPTION
Removes the schedule, the setup, the saved mail password and the memory of what was already reported. The reports that were saved stay where they are.

## EXAMPLES

### EXAMPLE 1
```powershell
Unregister-EVXReport -Name 'AD changes'
```

Registering a report with the same name later starts again with the events of the last period.

## PARAMETERS

### -Name
Names of the reports.

```yaml
Type: String[]
Parameter Sets: __AllParameterSets
Aliases: None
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

- `None`

## RELATED LINKS

- [Online version](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Unregister-EVXReport.md)
- [Register-EVXReport](https://github.com/EvotecIT/EventViewerX/blob/master/Module/Docs/Register-EVXReport.md)
- [Scheduled reports](https://github.com/EvotecIT/EventViewerX/blob/master/Docs/Scheduled-Reports.md)
